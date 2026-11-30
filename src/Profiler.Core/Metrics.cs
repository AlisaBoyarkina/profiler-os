namespace ProfilerOs.Core;

/// <summary>
/// Снимок метрик процесса на уровне операционной системы.
/// Это «единица измерения» профайлера: всё остальное (вывод, графики)
/// работает только с этим типом.
///
/// Все значения — накопленные с момента старта процесса, кроме
/// <see cref="ElapsedSeconds"/> (монотонное время с момента создания источника).
/// Инварианты проверяются в конструкторе: отрицательные счётчики, NaN/∞ и
/// пустая метка почти всегда означают ошибку сбора, а не реальные данные.
/// </summary>
public sealed record MetricsSnapshot
{
    public MetricsSnapshot(
        DateTimeOffset Timestamp,
        double ElapsedSeconds,
        long WorkingSetBytes,
        long ManagedHeapBytes,
        double CpuSeconds,
        int ThreadCount,
        long MinorPageFaults,
        long MajorPageFaults,
        long BlockInputOps,
        long BlockOutputOps,
        string Label)
    {
        if (Timestamp == default)
            throw new ArgumentOutOfRangeException(nameof(Timestamp), "Метка времени должна быть задана.");

        if (!double.IsFinite(ElapsedSeconds) || ElapsedSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(ElapsedSeconds), ElapsedSeconds,
                "Прошедшее время должно быть конечным неотрицательным числом.");

        if (WorkingSetBytes < 0)
            throw new ArgumentOutOfRangeException(nameof(WorkingSetBytes), WorkingSetBytes,
                "Размер рабочего множества не может быть отрицательным.");

        if (ManagedHeapBytes < 0)
            throw new ArgumentOutOfRangeException(nameof(ManagedHeapBytes), ManagedHeapBytes,
                "Размер управляемой кучи не может быть отрицательным.");

        if (!double.IsFinite(CpuSeconds) || CpuSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(CpuSeconds), CpuSeconds,
                "Процессорное время должно быть конечным неотрицательным числом.");

        if (ThreadCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(ThreadCount), ThreadCount,
                "В процессе должен быть хотя бы один поток.");

        if (MinorPageFaults < 0)
            throw new ArgumentOutOfRangeException(nameof(MinorPageFaults), MinorPageFaults,
                "Число minor page faults не может быть отрицательным.");

        if (MajorPageFaults < 0)
            throw new ArgumentOutOfRangeException(nameof(MajorPageFaults), MajorPageFaults,
                "Число major page faults не может быть отрицательным.");

        if (BlockInputOps < 0)
            throw new ArgumentOutOfRangeException(nameof(BlockInputOps), BlockInputOps,
                "Число операций блочного ввода не может быть отрицательным.");

        if (BlockOutputOps < 0)
            throw new ArgumentOutOfRangeException(nameof(BlockOutputOps), BlockOutputOps,
                "Число операций блочного вывода не может быть отрицательным.");

        if (string.IsNullOrWhiteSpace(Label))
            throw new ArgumentException("Метка снимка не может быть пустой.", nameof(Label));

        this.Timestamp = Timestamp;
        this.ElapsedSeconds = ElapsedSeconds;
        this.WorkingSetBytes = WorkingSetBytes;
        this.ManagedHeapBytes = ManagedHeapBytes;
        this.CpuSeconds = CpuSeconds;
        this.ThreadCount = ThreadCount;
        this.MinorPageFaults = MinorPageFaults;
        this.MajorPageFaults = MajorPageFaults;
        this.BlockInputOps = BlockInputOps;
        this.BlockOutputOps = BlockOutputOps;
        this.Label = Label;
    }

    public DateTimeOffset Timestamp { get; init; }
    public double ElapsedSeconds { get; init; }
    public long WorkingSetBytes { get; init; }
    public long ManagedHeapBytes { get; init; }
    public double CpuSeconds { get; init; }
    public int ThreadCount { get; init; }
    public long MinorPageFaults { get; init; }
    public long MajorPageFaults { get; init; }
    public long BlockInputOps { get; init; }
    public long BlockOutputOps { get; init; }
    public string Label { get; init; }
}

/// <summary>
/// Источник метрик. Отдельный интерфейс нужен, чтобы можно было
/// подменить реализацию (macOS, Windows) и чтобы вывод не знал,
/// откуда взялись числа.
/// </summary>
public interface IMetricsSource
{
    MetricsSnapshot Capture(string label);
}

/// <summary>
/// Приёмник метрик. Консоль, CSV, график — всё это разные реализации.
/// </summary>
public interface IMetricsSink : IDisposable
{
    void Write(MetricsSnapshot snapshot);
}
