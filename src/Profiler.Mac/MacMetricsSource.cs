using System.Diagnostics;
using System.Runtime.InteropServices;
using ProfilerOs.Core;

namespace ProfilerOs.Platform;

/// <summary>
/// Сбор метрик процесса на macOS.
/// Что даёт управляемый .NET: рабочее множество, приватные байты,
/// процессорное время, число потоков.
/// Что приходится брать у ОС через P/Invoke: страничные отказы и
/// операции блочного ввода-вывода — их managed API не отдаёт.
/// </summary>
public sealed class MacMetricsSource : IMetricsSource, IDisposable
{
    private readonly Process _process;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public MacMetricsSource()
    {
        // Структура rusage в P/Invoke описана под macOS (arm64/x64). На другой
        // ОС libc может вернуть другие поля — лучше явная ошибка, чем мусор.
        if (!OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException(
                "MacMetricsSource работает только на macOS; на Windows используйте WindowsMetricsSource.");

        _process = Process.GetCurrentProcess();
    }

    public MetricsSnapshot Capture(string label)
    {
        _process.Refresh();

        // getrusage даёт накопленные счётчики страничных отказов и I/O.
        var usage = GetUsage();

        return new MetricsSnapshot(
            Timestamp: DateTimeOffset.Now,
            ElapsedSeconds: _clock.Elapsed.TotalSeconds,
            WorkingSetBytes: _process.WorkingSet64,
            ManagedHeapBytes: GC.GetTotalMemory(forceFullCollection: false),
            CpuSeconds: _process.TotalProcessorTime.TotalSeconds,
            ThreadCount: _process.Threads.Count,
            MinorPageFaults: usage.MinorFaults,
            MajorPageFaults: usage.MajorFaults,
            BlockInputOps: usage.BlockInputs,
            BlockOutputOps: usage.BlockOutputs,
            Label: label);
    }

    // ----- P/Invoke: getrusage(2) -----

    private const int RUSAGE_SELF = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct TimeVal
    {
        public long Seconds;      // time_t (64 бита)
        public int Microseconds;  // suseconds_t (32 бита) + выравнивание до 16 байт
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rusage
    {
        public TimeVal UserTime;
        public TimeVal SystemTime;
        public long MaxRss;
        public long IntegratedRss;
        public long SharedTextRss;
        public long UnsharedDataRss;
        public long MinorFaults;
        public long MajorFaults;
        public long Swaps;
        public long BlockInputs;
        public long BlockOutputs;
        public long MessagesSent;
        public long MessagesReceived;
        public long SignalsReceived;
        public long VoluntaryContextSwitches;
        public long InvoluntaryContextSwitches;
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int getrusage(int who, out Rusage usage);

    private static (long MinorFaults, long MajorFaults, long BlockInputs, long BlockOutputs) GetUsage()
    {
        if (getrusage(RUSAGE_SELF, out var r) != 0)
            return (0, 0, 0, 0);
        return (r.MinorFaults, r.MajorFaults, r.BlockInputs, r.BlockOutputs);
    }

    /// <summary>Освобождает нативный handle Process, который иначе живёт до конца программы.</summary>
    public void Dispose() => _process.Dispose();
}
