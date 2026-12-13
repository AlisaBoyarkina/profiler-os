using ProfilerOs.Core;

namespace ProfilerOs.Tests;

public sealed class JsonReportTests
{
    [Fact]
    public void Serialize_And_Read_RoundTrips()
    {
        var report = BuildReport();
        var json = JsonReport.Serialize(report);

        Assert.Contains("\"schemaVersion\": 1", json);
        Assert.Contains("\"osDescription\"", json);
        Assert.Contains("\"staticCpu\"", json);
        Assert.Contains("\"samples\"", json);

        var path = Path.Combine(Path.GetTempPath(), $"report-{Guid.NewGuid():N}.json");
        try
        {
            JsonReport.Write(report, path);
            var read = JsonReport.Read(path);

            Assert.NotNull(read);
            Assert.Equal(report.RunId, read!.RunId);
            Assert.Equal(report.Environment.OsDescription, read.Environment.OsDescription);
            Assert.Equal(report.StaticCpu.Name, read.StaticCpu.Name);
            Assert.Equal(report.Target.Pid, read.Target.Pid);
            Assert.Single(read.Samples);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static RunReport BuildReport() => new(
        SchemaVersion: 1,
        RunId: "test-run",
        Environment: new EnvironmentInfo(
            "Test OS", "1.0", ".NET 9", "Arm64", "Arm64", 10, true, 16384, "test", "user"),
        StaticCpu: new CpuStaticInfo(
            "Test CPU", "Test", "Arm64", 8, 10, 3200, null, 131072, 4194304, null,
            new List<string> { "NEON" }, "test"),
        Target: new TargetInfo(
            "/tmp/target", new List<string> { "--size", "10" }, 123, 0, 1.5, 1.4, 1.3, 0.1, 8,
            "stdout", "stderr", DateTimeOffset.Now, DateTimeOffset.Now),
        Samples: new List<CpuSample>
        {
            new(DateTimeOffset.Now, 0.1, 0.1, 0.09, 0.01, 10, 8, 1024, 512,
                new List<ThreadCpuSample> { new(1, 0.1, "Running") }),
        });
}
