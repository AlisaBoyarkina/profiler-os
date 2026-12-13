using System.Diagnostics;
using ProfilerOs.Cpu;
using ProfilerOs.Host;
using ProfilerOs.Platform;

namespace ProfilerOs.Tests;

public sealed class CpuAndHostTests
{
    [Fact]
    public void ProcessCpuSampler_FirstPercentIsNull_ThenHasValue()
    {
        using var process = Process.GetCurrentProcess();
        var sampler = new ProcessCpuSampler(process, Environment.ProcessorCount);

        var first = sampler.Capture();
        Thread.Sleep(60);
        var second = sampler.Capture();

        Assert.Null(first.CpuPercent);
        Assert.NotNull(second.CpuPercent);
        Assert.True(second.TotalCpuSeconds >= first.TotalCpuSeconds);
        Assert.True(second.ThreadCount > 0);
    }

    [Fact]
    public async Task TargetProcessRunner_CapturesStdoutAndExitCode()
    {
        var (fileName, args) = OperatingSystem.IsWindows()
            ? ("cmd.exe", new[] { "/c", "echo hello" })
            : ("/bin/echo", new[] { "hello" });

        using var target = TargetProcessRunner.Start(fileName, args);
        await target.WaitForExitAsync();

        Assert.Equal(0, target.ExitCode);
        Assert.Contains("hello", target.StdOut);
    }

    [Fact]
    public void MacCpuInfoSource_OnMac_ReturnsBasicInfo()
    {
        if (!OperatingSystem.IsMacOS())
            return;

        var info = new MacCpuInfoSource().Capture();

        Assert.False(string.IsNullOrWhiteSpace(info.Name));
        Assert.True(info.PhysicalCores > 0);
        Assert.True(info.LogicalProcessors > 0);
        Assert.Equal("sysctl", info.Source);
    }
}
