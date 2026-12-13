using System.Diagnostics;
using System.Text;

namespace ProfilerOs.Host;

/// <summary>
/// Запущенная целевая программа. Хранит PID, handle (на Windows), потоки
/// вывода и время старта. Именно этот объект передаётся в CPU-сэмплер.
/// </summary>
public sealed class TargetProcess : IDisposable
{
    private readonly StringBuilder _stdout = new();
    private readonly StringBuilder _stderr = new();
    private readonly object _outputLock = new();

    internal TargetProcess(Process process, string path, List<string> arguments, IntPtr? handle)
    {
        Process = process;
        Path = path;
        Arguments = arguments;
        Handle = handle;
        StartedAt = DateTimeOffset.Now;
    }

    public Process Process { get; }
    public int Pid => Process.Id;

    /// <summary>
    /// Windows-handle процесса. На macOS его нет: там работаем по PID.
    /// </summary>
    public IntPtr? Handle { get; internal set; }

    public string Path { get; }
    public List<string> Arguments { get; }
    public DateTimeOffset StartedAt { get; }
    public bool HasExited => Process.HasExited;

    public int? ExitCode
    {
        get
        {
            try { return Process.HasExited ? Process.ExitCode : null; }
            catch (InvalidOperationException) { return null; }
        }
    }

    public string StdOut
    {
        get { lock (_outputLock) return _stdout.ToString(); }
    }

    public string StdErr
    {
        get { lock (_outputLock) return _stderr.ToString(); }
    }

    internal void AppendStdOut(string? line)
    {
        if (line is null) return;
        lock (_outputLock) _stdout.AppendLine(line);
    }

    internal void AppendStdErr(string? line)
    {
        if (line is null) return;
        lock (_outputLock) _stderr.AppendLine(line);
    }

    /// <summary>Дождаться выхода и дозабрать асинхронный вывод.</summary>
    public async Task WaitForExitAsync(CancellationToken cancellationToken = default)
    {
        await Process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        // WaitForExit() без таймаута нужен, чтобы async-события вывода
        // успели дочитать буферы до конца.
        Process.WaitForExit();
    }

    public void Kill()
    {
        try
        {
            if (!Process.HasExited)
                Process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }

    public void Dispose()
    {
        try { Process.CancelOutputRead(); } catch (InvalidOperationException) { }
        try { Process.CancelErrorRead(); } catch (InvalidOperationException) { }
        Process.Dispose();
    }
}

/// <summary>
/// Запуск внешней программы по пути. Поддерживает как apphost-исполняемый
/// файл, так и .NET-сборку (.dll) — во втором случае запускает `dotnet`.
/// </summary>
public static class TargetProcessRunner
{
    public static TargetProcess Start(
        string path,
        IReadOnlyList<string>? arguments = null,
        string? workingDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var targetArgs = arguments?.ToList() ?? new List<string>();
        var fileName = path;
        var launchArgs = new List<string>(targetArgs);

        if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(path))
                throw new FileNotFoundException($"Не найден файл целевой программы: {path}", path);
            fileName = "dotnet";
            launchArgs.Insert(0, path);
        }
        else if (!File.Exists(path) && !IsCommandOnPath(path))
        {
            throw new FileNotFoundException($"Не найден файл целевой программы: {path}", path);
        }

        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory ?? Directory.GetCurrentDirectory(),
        };

        foreach (var arg in launchArgs)
            psi.ArgumentList.Add(arg);

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var target = new TargetProcess(process, path, targetArgs, handle: null);
        process.OutputDataReceived += (_, e) => target.AppendStdOut(e.Data);
        process.ErrorDataReceived += (_, e) => target.AppendStdErr(e.Data);

        if (!process.Start())
            throw new InvalidOperationException($"Не удалось запустить процесс: {path}");

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        if (OperatingSystem.IsWindows())
        {
            try { target.Handle = process.Handle; }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        return target;
    }

    private static bool IsCommandOnPath(string command)
    {
        if (command.Contains(Path.DirectorySeparatorChar) || command.Contains(Path.AltDirectorySeparatorChar))
            return false;

        var pathVar = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVar))
            return false;

        var extensions = OperatingSystem.IsWindows()
            ? new[] { ".exe", ".cmd", ".bat", "" }
            : new[] { "" };

        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var ext in extensions)
            {
                var candidate = Path.Combine(dir, command + ext);
                if (File.Exists(candidate))
                    return true;
            }
        }

        return false;
    }
}
