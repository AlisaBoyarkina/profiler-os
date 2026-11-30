using ProfilerOs.Core;

namespace ProfilerOs.Core.Tests;

public sealed class MetricsSnapshotTests
{
    [Fact]
    public void Constructor_StoresAllValues()
    {
        var timestamp = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(3));

        var snapshot = new MetricsSnapshot(
            Timestamp: timestamp,
            ElapsedSeconds: 1.25,
            WorkingSetBytes: 123_456,
            ManagedHeapBytes: 7_890,
            CpuSeconds: 0.75,
            ThreadCount: 12,
            MinorPageFaults: 34,
            MajorPageFaults: 5,
            BlockInputOps: 6,
            BlockOutputOps: 7,
            Label: "parallel");

        Assert.Equal(timestamp, snapshot.Timestamp);
        Assert.Equal(1.25, snapshot.ElapsedSeconds);
        Assert.Equal(123_456, snapshot.WorkingSetBytes);
        Assert.Equal(7_890, snapshot.ManagedHeapBytes);
        Assert.Equal(0.75, snapshot.CpuSeconds);
        Assert.Equal(12, snapshot.ThreadCount);
        Assert.Equal(34, snapshot.MinorPageFaults);
        Assert.Equal(5, snapshot.MajorPageFaults);
        Assert.Equal(6, snapshot.BlockInputOps);
        Assert.Equal(7, snapshot.BlockOutputOps);
        Assert.Equal("parallel", snapshot.Label);
    }

    [Fact]
    public void NegativeWorkingSet_Throws()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => TestSnapshots.Create(workingSetBytes: -1));
        Assert.Equal("WorkingSetBytes", ex.ParamName);
    }

    [Fact]
    public void NegativeManagedHeap_Throws()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => TestSnapshots.Create(managedHeapBytes: -1));
        Assert.Equal("ManagedHeapBytes", ex.ParamName);
    }

    [Fact]
    public void NegativeElapsedSeconds_Throws()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => TestSnapshots.Create(elapsedSeconds: -0.001));
        Assert.Equal("ElapsedSeconds", ex.ParamName);
    }

    [Fact]
    public void NegativeCpuSeconds_Throws()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(
            () => TestSnapshots.Create(cpuSeconds: -0.001));
        Assert.Equal("CpuSeconds", ex.ParamName);
    }

    [Fact]
    public void NegativePageFaults_Throw()
    {
        Assert.Equal("MinorPageFaults",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => TestSnapshots.Create(minorPageFaults: -1)).ParamName);
        Assert.Equal("MajorPageFaults",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => TestSnapshots.Create(majorPageFaults: -1)).ParamName);
    }

    [Fact]
    public void NegativeBlockOps_Throw()
    {
        Assert.Equal("BlockInputOps",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => TestSnapshots.Create(blockInputOps: -1)).ParamName);
        Assert.Equal("BlockOutputOps",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => TestSnapshots.Create(blockOutputOps: -1)).ParamName);
    }

    [Fact]
    public void NonPositiveThreadCount_Throws()
    {
        Assert.Equal("ThreadCount",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => TestSnapshots.Create(threadCount: 0)).ParamName);
        Assert.Equal("ThreadCount",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => TestSnapshots.Create(threadCount: -2)).ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t\r\n")]
    public void EmptyOrWhitespaceLabel_Throws(string label)
    {
        var ex = Assert.Throws<ArgumentException>(() => TestSnapshots.Create(label: label));
        Assert.Equal("Label", ex.ParamName);
    }

    [Fact]
    public void NullLabel_Throws()
    {
        Assert.Throws<ArgumentException>(() => TestSnapshots.Create(label: null!));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteElapsedSeconds_Throws(double elapsed)
    {
        Assert.Equal("ElapsedSeconds",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => TestSnapshots.Create(elapsedSeconds: elapsed)).ParamName);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NonFiniteCpuSeconds_Throws(double cpu)
    {
        Assert.Equal("CpuSeconds",
            Assert.Throws<ArgumentOutOfRangeException>(
                () => TestSnapshots.Create(cpuSeconds: cpu)).ParamName);
    }

    [Fact]
    public void DefaultTimestamp_Throws()
    {
        // default здесь — именно default(DateTimeOffset), а не null:
        // фабрика с DateTimeOffset? превратила бы его в UnixEpoch.
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new MetricsSnapshot(
            Timestamp: default,
            ElapsedSeconds: 1,
            WorkingSetBytes: 100,
            ManagedHeapBytes: 10,
            CpuSeconds: 0.5,
            ThreadCount: 8,
            MinorPageFaults: 0,
            MajorPageFaults: 0,
            BlockInputOps: 0,
            BlockOutputOps: 0,
            Label: "sequential"));

        Assert.Equal("Timestamp", ex.ParamName);
    }

    [Fact]
    public void ZeroValuesForCounters_AreAllowed()
    {
        var snapshot = TestSnapshots.Create(
            elapsedSeconds: 0,
            workingSetBytes: 0,
            managedHeapBytes: 0,
            cpuSeconds: 0,
            minorPageFaults: 0,
            majorPageFaults: 0,
            blockInputOps: 0,
            blockOutputOps: 0);

        Assert.Equal(0, snapshot.WorkingSetBytes);
        Assert.Equal(0, snapshot.CpuSeconds);
    }

    [Fact]
    public void RecordEquality_IsValueBased()
    {
        var a = TestSnapshots.Create();
        var b = TestSnapshots.Create();

        Assert.Equal(a, b);
        Assert.NotSame(a, b);
    }

    [Fact]
    public void WithExpression_ProducesModifiedCopy()
    {
        var original = TestSnapshots.Create(label: "sequential");

        var copy = original with { Label = "parallel" };

        Assert.Equal("parallel", copy.Label);
        Assert.Equal("sequential", original.Label);
        Assert.Equal(original.ElapsedSeconds, copy.ElapsedSeconds);
    }
}
