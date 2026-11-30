namespace ProfilerOs.Core;

/// <summary>
/// Производные метрики, которые считаются по двум соседним снимкам.
///
/// Счётчики ОС накопительные, поэтому «скорость» — это разность двух снимков,
/// делённая на прошедшее время. Все граничные случаи (первый замер, нулевой или
/// отрицательный интервал, сброс/переполнение счётчика) возвращают
/// <c>null</c> или 0, а не NaN/∞: такие точки нельзя строить на графике.
/// </summary>
public static class MetricsMath
{
    /// <summary>
    /// Разность накопительного счётчика. Если счётчик уменьшился (переполнение
    /// или сброс процесса/счётчика), возвращается 0, а не отрицательное число.
    /// </summary>
    public static long CounterDelta(long previous, long current)
    {
        if (current < previous)
            return 0;

        // Значения счётчиков неотрицательны, но вычитание в long может
        // переполниться, если пришёл мусор (например, long.MinValue).
        var delta = (ulong)current - (ulong)previous;
        return delta > long.MaxValue ? long.MaxValue : (long)delta;
    }

    /// <summary>
    /// Скорость роста накопительного счётчика в единицах в секунду.
    /// Возвращает <c>null</c>, если интервал не положительный или не конечный.
    /// </summary>
    public static double? CounterRate(long previous, long current, double deltaSeconds)
    {
        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0)
            return null;

        return CounterDelta(previous, current) / deltaSeconds;
    }

    /// <summary>
    /// Загрузка процессора в процентах по формуле
    /// <c>Δcpu / Δwall / ProcessorCount * 100</c>.
    ///
    /// 100 % означают «занято одно ядро», поэтому при N ядрах максимум — N * 100 %.
    /// Возвращает <c>null</c> для первого замера (нет предыдущего), при
    /// <c>Δt &lt;= 0</c> и если процессорное время уменьшилось.
    /// </summary>
    public static double? CpuPercent(MetricsSnapshot? previous, MetricsSnapshot current, int processorCount)
    {
        ArgumentNullException.ThrowIfNull(current);

        if (processorCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(processorCount), processorCount,
                "Число процессоров должно быть положительным.");

        if (previous is null)
            return null;

        var deltaSeconds = current.ElapsedSeconds - previous.ElapsedSeconds;
        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0)
            return null;

        var deltaCpuSeconds = current.CpuSeconds - previous.CpuSeconds;
        if (deltaCpuSeconds < 0)
            return null;

        return deltaCpuSeconds / deltaSeconds / processorCount * 100.0;
    }

    /// <summary>
    /// Скорость прироста управляемой кучи в байтах в секунду. Это оценка
    /// интенсивности аллокаций: GC может уменьшить кучу, поэтому отрицательный
    /// прирост трактуется как 0 (память освободили, а не «выделили минус»).
    ///
    /// Возвращает <c>null</c> для первого замера и при <c>Δt &lt;= 0</c>.
    /// </summary>
    public static double? AllocationRateBytesPerSecond(MetricsSnapshot? previous, MetricsSnapshot current)
    {
        ArgumentNullException.ThrowIfNull(current);

        if (previous is null)
            return null;

        var deltaSeconds = current.ElapsedSeconds - previous.ElapsedSeconds;
        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0)
            return null;

        // Вычитаем в double: разность двух long может переполниться.
        var heapDelta = current.ManagedHeapBytes - (double)previous.ManagedHeapBytes;
        return heapDelta <= 0 ? 0 : heapDelta / deltaSeconds;
    }
}
