using ProfilerOs.Core;

namespace ProfilerOs.Tests;

public sealed class CpuMathTests
{
    [Fact]
    public void CpuPercent_ZeroDelta_ReturnsNull()
    {
        Assert.Null(CpuMath.CpuPercent(1, 2, 0, 4));
    }

    [Fact]
    public void CpuPercent_NegativeDelta_ReturnsNull()
    {
        Assert.Null(CpuMath.CpuPercent(1, 2, -1, 4));
    }

    [Fact]
    public void CpuPercent_CounterWentBackwards_ReturnsNull()
    {
        Assert.Null(CpuMath.CpuPercent(2, 1, 1, 4));
    }

    [Fact]
    public void CpuPercent_OneCoreOnTen_IsTenPercent()
    {
        // Δcpu = 1 c, Δwall = 1 c, 10 логических процессоров.
        Assert.Equal(10.0, CpuMath.CpuPercent(0, 1, 1, 10));
    }

    [Fact]
    public void CpuPercent_AllCores_IsHundredPercent()
    {
        // Δcpu = 10 c, Δwall = 1 c, 10 ядер.
        Assert.Equal(100.0, CpuMath.CpuPercent(0, 10, 1, 10));
    }

    [Fact]
    public void AverageCpuPercent_IgnoresNulls()
    {
        var samples = new List<CpuSample>
        {
            Sample(null),
            Sample(10),
            Sample(30),
        };

        Assert.Equal(20.0, CpuMath.AverageCpuPercent(samples));
    }

    [Fact]
    public void PeakThreadCount_ReturnsMaximum()
    {
        var samples = new List<CpuSample>
        {
            Sample(1, threads: 4),
            Sample(1, threads: 9),
            Sample(1, threads: 6),
        };

        Assert.Equal(9, CpuMath.PeakThreadCount(samples));
    }

    private static CpuSample Sample(double? cpuPercent, int threads = 1) =>
        new(DateTimeOffset.Now, 1, 1, 1, 0, cpuPercent, threads, 0, 0, new List<ThreadCpuSample>());
}
