using ProfilerOs.Core;

namespace ProfilerOs.Core.Tests;

public sealed class MetricsMathTests
{
    // ----- CPU % -----

    [Fact]
    public void CpuPercent_FirstSample_ReturnsNull()
    {
        var current = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 0.5);

        Assert.Null(MetricsMath.CpuPercent(previous: null, current, processorCount: 4));
    }

    [Fact]
    public void CpuPercent_ZeroDelta_ReturnsNull()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 0.5);
        var current = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 0.7);

        Assert.Null(MetricsMath.CpuPercent(previous, current, processorCount: 4));
    }

    [Fact]
    public void CpuPercent_NegativeDelta_ReturnsNull()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 2, cpuSeconds: 0.5);
        var current = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 0.7);

        Assert.Null(MetricsMath.CpuPercent(previous, current, processorCount: 4));
    }

    [Fact]
    public void CpuPercent_CpuCounterWentBackwards_ReturnsNull()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 2);
        var current = TestSnapshots.Create(elapsedSeconds: 2, cpuSeconds: 1);

        Assert.Null(MetricsMath.CpuPercent(previous, current, processorCount: 4));
    }

    [Fact]
    public void CpuPercent_QuarterOfFourCores_Is25Percent()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 2);
        var current = TestSnapshots.Create(elapsedSeconds: 3, cpuSeconds: 4);

        // Δcpu = 2 c, Δwall = 2 c, 2 / 2 / 4 * 100 = 25 %.
        Assert.Equal(25.0, MetricsMath.CpuPercent(previous, current, processorCount: 4));
    }

    [Fact]
    public void CpuPercent_OneFullCore_Is100PercentOnSingleCore()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 1);
        var current = TestSnapshots.Create(elapsedSeconds: 2, cpuSeconds: 2);

        Assert.Equal(100.0, MetricsMath.CpuPercent(previous, current, processorCount: 1));
    }

    [Fact]
    public void CpuPercent_AllCoresBusy_Is100Percent()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 1);
        var current = TestSnapshots.Create(elapsedSeconds: 2, cpuSeconds: 9);

        Assert.Equal(100.0, MetricsMath.CpuPercent(previous, current, processorCount: 8));
    }

    [Fact]
    public void CpuPercent_MoreCpuTimeThanWallTime_CanExceed100Percent()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, cpuSeconds: 1);
        var current = TestSnapshots.Create(elapsedSeconds: 2, cpuSeconds: 5);

        // 4 c CPU за 1 c настенных на 4 ядрах — это 100 %, но 200 % не
        // маскируем: значение показывает реальную перегрузку/шум замера.
        Assert.Equal(100.0, MetricsMath.CpuPercent(previous, current, processorCount: 4));

        var overloaded = TestSnapshots.Create(elapsedSeconds: 3, cpuSeconds: 13);
        Assert.Equal(200.0, MetricsMath.CpuPercent(current, overloaded, processorCount: 4));
    }

    [Fact]
    public void CpuPercent_NonPositiveProcessorCount_Throws()
    {
        var current = TestSnapshots.Create();

        Assert.Equal("processorCount",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => MetricsMath.CpuPercent(null, current, processorCount: 0)).ParamName);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => MetricsMath.CpuPercent(null, current, processorCount: -1));
    }

    [Fact]
    public void CpuPercent_NullCurrent_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => MetricsMath.CpuPercent(null, null!, processorCount: 4));
    }

    // ----- Скорость аллокаций (рост управляемой кучи) -----

    [Fact]
    public void AllocationRate_FirstSample_ReturnsNull()
    {
        var current = TestSnapshots.Create(elapsedSeconds: 1, managedHeapBytes: 10 * 1024 * 1024);

        Assert.Null(MetricsMath.AllocationRateBytesPerSecond(previous: null, current));
    }

    [Fact]
    public void AllocationRate_ZeroDelta_ReturnsNull()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, managedHeapBytes: 1);
        var current = TestSnapshots.Create(elapsedSeconds: 1, managedHeapBytes: 2);

        Assert.Null(MetricsMath.AllocationRateBytesPerSecond(previous, current));
    }

    [Fact]
    public void AllocationRate_NegativeDelta_ReturnsNull()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 2, managedHeapBytes: 1);
        var current = TestSnapshots.Create(elapsedSeconds: 1, managedHeapBytes: 2);

        Assert.Null(MetricsMath.AllocationRateBytesPerSecond(previous, current));
    }

    [Fact]
    public void AllocationRate_NormalGrowth_IsBytesPerSecond()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, managedHeapBytes: 10L * 1024 * 1024);
        var current = TestSnapshots.Create(elapsedSeconds: 3, managedHeapBytes: 30L * 1024 * 1024);

        Assert.Equal(10.0 * 1024 * 1024, MetricsMath.AllocationRateBytesPerSecond(previous, current));
    }

    [Fact]
    public void AllocationRate_HeapShrank_IsZeroNotNegative()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, managedHeapBytes: 30L * 1024 * 1024);
        var current = TestSnapshots.Create(elapsedSeconds: 2, managedHeapBytes: 10L * 1024 * 1024);

        // Кучу уменьшил GC — это не отрицательная аллокация.
        Assert.Equal(0.0, MetricsMath.AllocationRateBytesPerSecond(previous, current));
    }

    [Fact]
    public void AllocationRate_NoGrowth_IsZero()
    {
        var previous = TestSnapshots.Create(elapsedSeconds: 1, managedHeapBytes: 42);
        var current = TestSnapshots.Create(elapsedSeconds: 2, managedHeapBytes: 42);

        Assert.Equal(0.0, MetricsMath.AllocationRateBytesPerSecond(previous, current));
    }

    [Fact]
    public void AllocationRate_NullCurrent_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => MetricsMath.AllocationRateBytesPerSecond(null, null!));
    }

    // ----- Накопительные счётчики -----

    [Theory]
    [InlineData(0L, 0L, 0L)]
    [InlineData(10L, 20L, 10L)]
    [InlineData(20L, 20L, 0L)]
    [InlineData(20L, 10L, 0L)]                    // счётчик уменьшился
    [InlineData(long.MaxValue, long.MinValue, 0L)] // сброс/переполнение
    [InlineData(long.MinValue, long.MaxValue, long.MaxValue)] // мусор не переполняет
    public void CounterDelta_HandlesBoundaries(long previous, long current, long expected)
    {
        Assert.Equal(expected, MetricsMath.CounterDelta(previous, current));
    }

    [Fact]
    public void CounterRate_Normal_IsPerSecond()
    {
        Assert.Equal(5.0, MetricsMath.CounterRate(10, 20, deltaSeconds: 2));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void CounterRate_NonPositiveOrNonFiniteDelta_ReturnsNull(double deltaSeconds)
    {
        Assert.Null(MetricsMath.CounterRate(10, 20, deltaSeconds));
    }

    [Fact]
    public void CounterRate_CounterWentBackwards_IsZero()
    {
        Assert.Equal(0.0, MetricsMath.CounterRate(20, 10, deltaSeconds: 1));
    }
}
