using ProfilerOs.Core;

namespace ProfilerOs.Core.Tests;

/// <summary>
/// Фабрика валидных снимков: в тестах меняется только то поле, которое
/// относится к проверяемому инварианту. Значения по умолчанию заведомо
/// допустимы, чтобы падение было именно из-за подменённого поля.
/// </summary>
internal static class TestSnapshots
{
    public static MetricsSnapshot Create(
        DateTimeOffset? timestamp = null,
        double elapsedSeconds = 1.0,
        long workingSetBytes = 100L * 1024 * 1024,
        long managedHeapBytes = 10L * 1024 * 1024,
        double cpuSeconds = 0.5,
        int threadCount = 8,
        long minorPageFaults = 100,
        long majorPageFaults = 2,
        long blockInputOps = 3,
        long blockOutputOps = 4,
        string label = "sequential") =>
        new(
            // Фиксированная метка времени: не зависим от elapsedSeconds,
            // иначе AddSeconds(∞/NaN) упадёт раньше самой валидации.
            Timestamp: timestamp ?? DateTimeOffset.UnixEpoch,
            ElapsedSeconds: elapsedSeconds,
            WorkingSetBytes: workingSetBytes,
            ManagedHeapBytes: managedHeapBytes,
            CpuSeconds: cpuSeconds,
            ThreadCount: threadCount,
            MinorPageFaults: minorPageFaults,
            MajorPageFaults: majorPageFaults,
            BlockInputOps: blockInputOps,
            BlockOutputOps: blockOutputOps,
            Label: label);
}
