using System.Diagnostics;
using System.Runtime.InteropServices;
using ProfilerOs.Cli;
using ProfilerOs.Core;
using ProfilerOs.Cpu;
using ProfilerOs.Host;
using ProfilerOs.Output;
using ProfilerOs.Platform;
using ProfilerOs.Platform.Windows;
using ProfilerOs.Workloads;

// Режим запуска внешней программы: profiler-os run <path> ...
if (args.Length > 0 && string.Equals(args[0], "run", StringComparison.OrdinalIgnoreCase))
    return await RunTargetAsync(args);

// Разбор аргументов — до любых действий: при ошибке печатаем подсказку и
// выходим с ненулевым кодом, а не падаем со стектрейсом FormatException.
if (!CliOptions.TryParse(args, out var options, out var argumentError))
{
    Console.Error.WriteLine(argumentError);
    Console.Error.WriteLine();
    Console.Error.WriteLine(CliOptions.Usage);
    return 2;
}

IWorkload workload = options.WorkloadName switch
{
    "sequential" => new SequentialWorkload(),
    "parallel" => new ParallelWorkload(),
    "alloc" => new AllocHeavyWorkload(),
    // CliOptions уже проверил имя; сюда можно попасть только при рассинхроне.
    _ => throw new ArgumentException($"неизвестная нагрузка: {options.WorkloadName}")
};

// Сбор и вывод разделены: источник знает только о метриках,
// приёмники — только о том, как их записать.
IMetricsSource source = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
    ? new WindowsMetricsSource()
    : new MacMetricsSource();

// Process внутри источника держит нативный handle. Интерфейс IMetricsSource
// его не требует, поэтому освобождаем через IDisposable, не ломая API.
using var sourceOwner = source as IDisposable;
using var csv = new CsvSink(options.CsvPath);
using var console = new ConsoleSink();
var sinks = new List<IMetricsSink> { csv, console };

Console.WriteLine($"Нагрузка: {workload.Name}, размер: {options.Size:N0}, интервал: {options.IntervalMs} мс");
Console.WriteLine($"Файл метрик: {options.CsvPath}");
Console.WriteLine();

using var stop = new CancellationTokenSource();
var sampler = Task.Run(async () =>
{
    while (!stop.IsCancellationRequested)
    {
        var snapshot = source.Capture(workload.Name);
        foreach (var sink in sinks) sink.Write(snapshot);
        try { await Task.Delay(options.IntervalMs, stop.Token); } catch (TaskCanceledException) { break; }
    }
});

// Дать сэмплеру снять базовую точку до начала работы.
await Task.Delay(options.IntervalMs * 2);

var sw = Stopwatch.StartNew();
int passes = 0;
double workSeconds = 0;
while (sw.Elapsed.TotalSeconds < options.DurationSeconds)
{
    workSeconds += workload.Run(options.Size);
    passes++;
}
sw.Stop();

await Task.Delay(options.IntervalMs * 2);
stop.Cancel();
await sampler;

Console.WriteLine();
Console.WriteLine($"Проходов: {passes}, суммарно в нагрузке: {workSeconds:F3} с");
Console.WriteLine($"Всего с профилированием: {sw.Elapsed.TotalSeconds:F3} с");
Console.WriteLine("Готово. CSV можно открыть в Numbers/Excel и построить график.");
return 0;

// ----- Режим внешней цели -----

static async Task<int> RunTargetAsync(string[] args)
{
    if (!RunOptions.TryParse(args, out var run, out var error) || run is null)
    {
        Console.Error.WriteLine(error);
        Console.Error.WriteLine();
        Console.Error.WriteLine(RunOptions.Usage);
        return 2;
    }

    try
    {
        using var target = TargetProcessRunner.Start(run.TargetPath, run.TargetArguments);
        var environment = EnvironmentInfo.Capture();
        ICpuInfoSource cpuInfo = OperatingSystem.IsWindows()
            ? new WindowsCpuInfoSource()
            : new MacCpuInfoSource();
        var staticCpu = cpuInfo.Capture();

        var sampler = new ProcessCpuSampler(target.Process, environment.ProcessorCount);
        var samples = new List<CpuSample>();
        var wall = Stopwatch.StartNew();

        using var cts = new CancellationTokenSource();
        if (run.TimeoutSeconds is { } timeout)
            cts.CancelAfter(TimeSpan.FromSeconds(timeout));

        var waitTask = target.WaitForExitAsync(cts.Token);

        while (!target.HasExited && !cts.IsCancellationRequested)
        {
            try
            {
                samples.Add(sampler.Capture());
            }
            catch (InvalidOperationException)
            {
                // Процесс завершился между проверкой и замером.
                break;
            }

            try
            {
                await Task.Delay(run.IntervalMs, cts.Token);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }

        if (cts.IsCancellationRequested && !target.HasExited)
            target.Kill();

        try
        {
            await waitTask;
        }
        catch (OperationCanceledException)
        {
            target.Kill();
            await target.WaitForExitAsync();
        }

        wall.Stop();

        var last = samples.LastOrDefault();
        var targetInfo = new TargetInfo(
            Path: run.TargetPath,
            Arguments: run.TargetArguments,
            Pid: target.Pid,
            ExitCode: target.ExitCode,
            WallClockSeconds: wall.Elapsed.TotalSeconds,
            CpuSeconds: last?.TotalCpuSeconds ?? 0,
            UserCpuSeconds: last?.UserCpuSeconds ?? 0,
            PrivilegedCpuSeconds: last?.PrivilegedCpuSeconds ?? 0,
            PeakThreadCount: CpuMath.PeakThreadCount(samples),
            StdOut: target.StdOut,
            StdErr: target.StdErr,
            StartedAt: target.StartedAt,
            FinishedAt: DateTimeOffset.Now);

        var report = new RunReport(
            SchemaVersion: 1,
            RunId: Guid.NewGuid().ToString("N"),
            Environment: environment,
            StaticCpu: staticCpu,
            Target: targetInfo,
            Samples: samples);

        JsonReport.Write(report, run.OutputPath);

        var avg = CpuMath.AverageCpuPercent(samples);
        Console.WriteLine($"Цель: {run.TargetPath} (PID {target.Pid})");
        Console.WriteLine($"ОС: {environment.OsDescription}");
        Console.WriteLine($"CPU: {staticCpu.Name} ({staticCpu.PhysicalCores} физ. / {staticCpu.LogicalProcessors} лог.)");
        Console.WriteLine($"Wall-clock: {targetInfo.WallClockSeconds:F3} с");
        Console.WriteLine($"CPU-время: {targetInfo.CpuSeconds:F3} с " +
                          $"(user {targetInfo.UserCpuSeconds:F3}, sys {targetInfo.PrivilegedCpuSeconds:F3})");
        Console.WriteLine(avg is null
            ? "Средняя загрузка: н/д (мало сэмплов)"
            : $"Средняя загрузка: {avg:F1} % (100 % = все ядра)");
        Console.WriteLine($"Сэмплов: {samples.Count}; JSON: {run.OutputPath}");
        return 0;
    }
    catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException
                                   or System.ComponentModel.Win32Exception or PlatformNotSupportedException)
    {
        Console.Error.WriteLine($"Ошибка запуска/профилирования: {ex.Message}");
        return 1;
    }
}
