using System.Diagnostics;
using ProfilerOs.Core;

namespace ProfilerOs.Cpu;

/// <summary>
/// Снимает динамику CPU целевого процесса.
///
/// Одна публичная функция — одна характеристика: <see cref="GetTotalCpuSeconds"/>,
/// <see cref="GetUserCpuSeconds"/>, <see cref="GetThreads"/> и т. д. Функции
/// только возвращают значения и ничего не печатают. <see cref="Capture"/>
/// собирает из них один снимок — это композиция, а не отдельный сборщик.
///
/// Один экземпляр — один прогон: внутри хранится предыдущий снимок, чтобы
/// считать <c>Δcpu / Δt</c>.
/// </summary>
public sealed class ProcessCpuSampler
{
    private readonly Process _process;
    private readonly int _processorCount;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private CpuSample? _previous;

    public ProcessCpuSampler(Process process, int processorCount)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (processorCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(processorCount), processorCount,
                "Число процессоров должно быть положительным.");

        _process = process;
        _processorCount = processorCount;
    }

    /// <summary>Обновить кэш процесса перед серией чтений.</summary>
    public void Refresh() => _process.Refresh();

    /// <summary>Суммарное CPU-время всех потоков процесса, секунды.</summary>
    public double GetTotalCpuSeconds() => _process.TotalProcessorTime.TotalSeconds;

    /// <summary>CPU-время в user mode, секунды.</summary>
    public double GetUserCpuSeconds() => _process.UserProcessorTime.TotalSeconds;

    /// <summary>CPU-время в privileged (kernel) mode, секунды.</summary>
    public double GetPrivilegedCpuSeconds() => _process.PrivilegedProcessorTime.TotalSeconds;

    /// <summary>Рабочий набор процесса, байты.</summary>
    public long GetWorkingSetBytes() => _process.WorkingSet64;

    /// <summary>Приватные байты процесса; на macOS может быть 0.</summary>
    public long GetPrivateBytes() => _process.PrivateMemorySize64;

    /// <summary>Список потоков с CPU-временем и состоянием.</summary>
    public List<ThreadCpuSample> GetThreads()
    {
        var result = new List<ThreadCpuSample>();
        try
        {
            foreach (ProcessThread thread in _process.Threads)
            {
                try
                {
                    result.Add(new ThreadCpuSample(
                        Id: thread.Id,
                        CpuSeconds: thread.TotalProcessorTime.TotalSeconds,
                        State: thread.ThreadState.ToString()));
                }
                catch (InvalidOperationException)
                {
                    // Поток завершился между перечислением и чтением — это нормально.
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    // Нет прав/поток уже мёртв — пропускаем, а не роняем весь замер.
                }
            }
        }
        catch (InvalidOperationException)
        {
            // Процесс завершился — вернём то, что успели.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // То же самое на уровне доступа к списку потоков.
        }

        return result;
    }

    /// <summary>Число потоков процесса.</summary>
    public int GetThreadCount() => GetThreads().Count;

    /// <summary>
    /// Загрузка CPU по двум точкам: <c>Δcpu / Δwall / N * 100</c>.
    /// 100 % — все логические процессоры; одно ядро на 10-ядерной машине — 10 %.
    /// </summary>
    public double? GetCpuPercent(
        double previousCpuSeconds,
        double previousElapsedSeconds,
        double currentCpuSeconds,
        double currentElapsedSeconds)
        => CpuMath.CpuPercent(
            previousCpuSeconds,
            currentCpuSeconds,
            currentElapsedSeconds - previousElapsedSeconds,
            _processorCount);

    /// <summary>
    /// Один снимок: вызывает отдельные функции и собирает из них
    /// <see cref="CpuSample"/>. Если процесс уже завершился, бросает
    /// <see cref="InvalidOperationException"/> — вызывающий код должен
    /// прекратить цикл и сохранить последний снимок.
    /// </summary>
    public CpuSample Capture()
    {
        Refresh();

        var totalCpu = GetTotalCpuSeconds();
        var userCpu = GetUserCpuSeconds();
        var privilegedCpu = GetPrivilegedCpuSeconds();
        var elapsed = _clock.Elapsed.TotalSeconds;

        var cpuPercent = _previous is null
            ? null
            : GetCpuPercent(
                _previous.TotalCpuSeconds,
                _previous.ElapsedSeconds,
                totalCpu,
                elapsed);

        var threads = GetThreads();
        var workingSet = SafeRead(GetWorkingSetBytes);
        var privateBytes = SafeRead(GetPrivateBytes);

        var sample = new CpuSample(
            Timestamp: DateTimeOffset.Now,
            ElapsedSeconds: elapsed,
            TotalCpuSeconds: totalCpu,
            UserCpuSeconds: userCpu,
            PrivilegedCpuSeconds: privilegedCpu,
            CpuPercent: cpuPercent,
            ThreadCount: threads.Count,
            WorkingSetBytes: workingSet,
            PrivateBytes: privateBytes,
            Threads: threads);

        _previous = sample;
        return sample;
    }

    private static long SafeRead(Func<long> read)
    {
        try { return read(); }
        catch (InvalidOperationException) { return 0; }
        catch (System.ComponentModel.Win32Exception) { return 0; }
    }
}
