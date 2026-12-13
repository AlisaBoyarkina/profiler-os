using ProfilerOs.Cli;

namespace ProfilerOs.Tests;

public sealed class RunOptionsTests
{
    [Fact]
    public void TryParse_MinimalRun_Works()
    {
        var ok = RunOptions.TryParse(new[] { "run", "/bin/echo" }, out var options, out var error);

        Assert.True(ok, error);
        Assert.NotNull(options);
        Assert.Equal("/bin/echo", options!.TargetPath);
        Assert.Empty(options.TargetArguments);
        Assert.Equal(RunOptions.DefaultIntervalMs, options.IntervalMs);
        Assert.Equal(RunOptions.DefaultOutputPath, options.OutputPath);
        Assert.Null(options.TimeoutSeconds);
    }

    [Fact]
    public void TryParse_AllOptionsAndTargetArgs_Works()
    {
        var ok = RunOptions.TryParse(new[]
        {
            "run", "/bin/echo", "--interval", "50", "--output", "out.json",
            "--timeout", "5", "--", "--size", "10"
        }, out var options, out var error);

        Assert.True(ok, error);
        Assert.NotNull(options);
        Assert.Equal(50, options!.IntervalMs);
        Assert.Equal("out.json", options.OutputPath);
        Assert.Equal(5, options.TimeoutSeconds);
        Assert.Equal(new[] { "--size", "10" }, options.TargetArguments);
    }

    [Fact]
    public void TryParse_BadInterval_Fails()
    {
        var ok = RunOptions.TryParse(new[] { "run", "/bin/echo", "--interval", "0" }, out _, out var error);

        Assert.False(ok);
        Assert.Contains("интервал", error);
    }

    [Fact]
    public void TryParse_MissingTarget_Fails()
    {
        var ok = RunOptions.TryParse(new[] { "run" }, out _, out var error);

        Assert.False(ok);
        Assert.Contains("путь", error);
    }
}
