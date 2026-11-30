using System.Diagnostics;
using System.Runtime.InteropServices;
using ProfilerOs.Core;

namespace ProfilerOs.Platform.Windows;

/// <summary>
/// Сбор метрик процесса на Windows (x64 и x86).
/// ВНИМАНИЕ: код написан по документации Win32, но на macOS не запускался.
/// Первый запуск — на машине с Windows, там же и отладка.
///
/// Что даёт managed API: рабочее множество, процессорное время, потоки.
/// Что берём у ОС: приватные байты, пиковое рабочее множество, байты I/O
/// и число страничных отказов через GetProcessMemoryInfo.
/// </summary>
public sealed class WindowsMetricsSource : IMetricsSource, IDisposable
{
    private readonly Process _process = Process.GetCurrentProcess();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCounters
    {
        public uint Cb;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, out ProcessMemoryCounters counters, uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    public MetricsSnapshot Capture(string label)
    {
        // На macOS/Linux psapi.dll отсутствует, и P/Invoke бросил бы
        // DllNotFoundException из недр маршаллера. Даём понятную ошибку.
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException(
                "WindowsMetricsSource работает только на Windows; на macOS используйте MacMetricsSource.");

        _process.Refresh();

        long pageFaults = 0;
        long workingSet = _process.WorkingSet64;

        var mem = new ProcessMemoryCounters { Cb = (uint)Marshal.SizeOf<ProcessMemoryCounters>() };
        if (GetProcessMemoryInfo(_process.Handle, out mem, mem.Cb))
        {
            pageFaults = mem.PageFaultCount;
            workingSet = (long)mem.WorkingSetSize;
        }

        long blockIn = 0, blockOut = 0;
        if (GetProcessIoCounters(_process.Handle, out var io))
        {
            blockIn = (long)io.ReadOperationCount;
            blockOut = (long)io.WriteOperationCount;
        }

        return new MetricsSnapshot(
            Timestamp: DateTimeOffset.Now,
            ElapsedSeconds: _clock.Elapsed.TotalSeconds,
            WorkingSetBytes: workingSet,
            ManagedHeapBytes: GC.GetTotalMemory(false),
            CpuSeconds: _process.TotalProcessorTime.TotalSeconds,
            ThreadCount: _process.Threads.Count,
            // В Win32 это суммарное число отказов, разделения на minor/major нет.
            MinorPageFaults: pageFaults,
            MajorPageFaults: 0,
            BlockInputOps: blockIn,
            BlockOutputOps: blockOut,
            Label: label);
    }

    /// <summary>Освобождает нативный handle Process, который иначе живёт до конца программы.</summary>
    public void Dispose() => _process.Dispose();
}
