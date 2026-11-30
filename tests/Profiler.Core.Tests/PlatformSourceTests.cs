using ProfilerOs.Platform;
using ProfilerOs.Platform.Windows;

namespace ProfilerOs.Core.Tests;

public sealed class PlatformSourceTests
{
    [Fact]
    public void MacSource_CapturesValidSnapshot()
    {
        if (!OperatingSystem.IsMacOS())
            return;

        using var source = new MacMetricsSource();

        var first = source.Capture("sequential");
        var second = source.Capture("parallel");

        Assert.Equal("parallel", second.Label);
        Assert.True(second.ElapsedSeconds >= first.ElapsedSeconds);
        Assert.True(second.WorkingSetBytes > 0);
        Assert.True(second.ThreadCount > 0);
        Assert.True(second.CpuSeconds >= 0);
        Assert.True(second.MinorPageFaults >= 0);
        Assert.True(second.MajorPageFaults >= 0);
        Assert.True(second.BlockInputOps >= 0);
        Assert.True(second.BlockOutputOps >= 0);
    }

    [Fact]
    public void MacSource_OnNonMacOS_ThrowsPlatformNotSupported()
    {
        if (OperatingSystem.IsMacOS())
            return;

        Assert.Throws<PlatformNotSupportedException>(() => new MacMetricsSource());
    }

    [Fact]
    public void WindowsSource_OnNonWindows_ThrowsPlatformNotSupportedInsteadOfDllNotFound()
    {
        if (OperatingSystem.IsWindows())
            return;

        using var source = new WindowsMetricsSource();

        // До исправления здесь был бы DllNotFoundException из psapi.dll:
        // проект собирается на macOS, но Win32 P/Invoke в рантайме недоступен.
        var ex = Assert.Throws<PlatformNotSupportedException>(() => source.Capture("sequential"));
        Assert.Contains("Windows", ex.Message);
    }

    [Fact]
    public void PlatformSources_AreDisposable()
    {
        using (var windows = new WindowsMetricsSource())
        {
            Assert.IsAssignableFrom<IDisposable>(windows);
        }

        if (OperatingSystem.IsMacOS())
        {
            using var mac = new MacMetricsSource();
            Assert.IsAssignableFrom<IDisposable>(mac);
        }
    }
}
