using ProfilerOs.Workloads;

namespace ProfilerOs.Core.Tests;

public sealed class WorkloadTests
{
    [Fact]
    public void Names_MatchCliContract()
    {
        Assert.Equal("sequential", new SequentialWorkload().Name);
        Assert.Equal("parallel", new ParallelWorkload().Name);
        Assert.Equal("alloc", new AllocHeavyWorkload().Name);
    }

    [Fact]
    public void Sequential_IsDeterministic()
    {
        var workload = new SequentialWorkload();

        var elapsed = workload.Run(2_000);
        var first = workload.LastResult;
        workload.Run(2_000);

        Assert.Equal(first, workload.LastResult);
        Assert.True(elapsed >= 0);
        Assert.True(double.IsFinite(first));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(1_024)]
    [InlineData(10_777)]
    [InlineData(20_000)]
    public void Parallel_SumsTheSameValuesAsSequential(int size)
    {
        var sequential = new SequentialWorkload();
        var parallel = new ParallelWorkload();

        sequential.Run(size);
        parallel.Run(size);

        // Порядок сложения в Parallel.For другой, поэтому сравниваем с
        // относительной погрешностью, а не побитово.
        AssertClose(sequential.LastResult, parallel.LastResult);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    [InlineData(1_024)]
    [InlineData(1_025)]
    [InlineData(10_777)]
    public void Alloc_ProcessesExactlySizeElements(int size)
    {
        // До исправления последний неполный блок обрабатывался целиком
        // (chunk = 1024), и сумма не совпадала с sequential.
        var sequential = new SequentialWorkload();
        var alloc = new AllocHeavyWorkload();

        sequential.Run(size);
        alloc.Run(size);

        AssertClose(sequential.LastResult, alloc.LastResult);
    }

    [Fact]
    public void ZeroSize_ProducesZeroSum()
    {
        var sequential = new SequentialWorkload();
        var parallel = new ParallelWorkload();
        var alloc = new AllocHeavyWorkload();

        sequential.Run(0);
        parallel.Run(0);
        alloc.Run(0);

        Assert.Equal(0.0, sequential.LastResult);
        Assert.Equal(0.0, parallel.LastResult);
        Assert.Equal(0.0, alloc.LastResult);
    }

    private static void AssertClose(double expected, double actual)
    {
        var scale = Math.Max(1.0, Math.Abs(expected));
        var relativeError = Math.Abs(actual - expected) / scale;

        Assert.True(relativeError <= 1e-9,
            $"ожидалось {expected:R}, получено {actual:R} (относительная ошибка {relativeError:R})");
    }
}
