using ProfilerOs.Core;
using ProfilerOs.Output;

namespace ProfilerOs.Core.Tests;

public sealed class CsvSinkTests
{
    private const string Header =
        "timestamp,elapsed_s,label,working_set_mb,managed_mb,cpu_s,threads," +
        "minor_faults,major_faults,block_in,block_out";

    [Fact]
    public void Header_IsStableAndHasElevenColumns()
    {
        Assert.Equal(Header, CsvSink.Header);
        Assert.Equal(11, CsvSink.Header.Split(',').Length);
    }

    [Fact]
    public void BuildLine_UsesInvariantDecimalPointEvenInCommaCulture()
    {
        var snapshot = Snapshot(
            elapsedSeconds: 1.5,
            workingSetBytes: 1L * 1024 * 1024,
            managedHeapBytes: 2L * 1024 * 1024,
            cpuSeconds: 2.25,
            label: "sequential");

        using var _ = TestCulture.UseCommaCulture();

        Assert.Equal(
            "2024-01-02T03:04:05.0000000+00:00,1.500,sequential,1.00,2.00,2.250,8,100,2,3,4",
            CsvSink.BuildLine(snapshot));
    }

    [Fact]
    public void BuildLine_NeverUsesSemicolonOrCultureSeparator()
    {
        using var _ = TestCulture.UseCommaCulture();
        var line = CsvSink.BuildLine(TestSnapshots.Create(elapsedSeconds: 1.5));

        Assert.DoesNotContain(';', line);
        Assert.Equal(11, line.Split(',').Length);
    }

    [Fact]
    public void EscapeField_PlainValue_IsUnchanged()
    {
        Assert.Equal("sequential", CsvSink.EscapeField("sequential"));
        Assert.Equal("метка", CsvSink.EscapeField("метка"));
    }

    [Fact]
    public void EscapeField_Comma_IsQuoted()
    {
        Assert.Equal("\"a,b\"", CsvSink.EscapeField("a,b"));
    }

    [Fact]
    public void EscapeField_Quotes_AreDoubledAndWrapped()
    {
        Assert.Equal("\"a\"\"b\"", CsvSink.EscapeField("a\"b"));
    }

    [Fact]
    public void EscapeField_Newline_IsQuoted()
    {
        Assert.Equal("\"a\nb\"", CsvSink.EscapeField("a\nb"));
        Assert.Equal("\"a\r\nb\"", CsvSink.EscapeField("a\r\nb"));
    }

    [Fact]
    public void EscapeField_NullOrEmpty_BecomesEmpty()
    {
        Assert.Equal(string.Empty, CsvSink.EscapeField(null));
        Assert.Equal(string.Empty, CsvSink.EscapeField(string.Empty));
    }

    [Fact]
    public void BuildLine_EscapesLabelInsteadOfSplittingColumns()
    {
        var line = CsvSink.BuildLine(TestSnapshots.Create(label: "a,b\"c"));

        Assert.Contains(",\"a,b\"\"c\",", line);
    }

    [Fact]
    public void BuildLine_NullSnapshot_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => CsvSink.BuildLine(null!));
    }

    [Fact]
    public void CsvSink_WritesHeaderAndEscapedRowsToFile()
    {
        var path = TempPath();

        try
        {
            using (var sink = new CsvSink(path))
            {
                sink.Write(TestSnapshots.Create(label: "a,b"));
                sink.Write(TestSnapshots.Create(elapsedSeconds: 2, label: "a\"b"));
            }

            var lines = File.ReadAllLines(path);

            Assert.Equal(3, lines.Length);
            Assert.Equal(CsvSink.Header, lines[0]);
            Assert.Contains(",\"a,b\",", lines[1]);
            Assert.Contains(",\"a\"\"b\",", lines[2]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void CsvSink_OverwritesExistingFile()
    {
        var path = TempPath();

        try
        {
            File.WriteAllText(path, "старое содержимое\n");

            using (var sink = new CsvSink(path))
            {
                sink.Write(TestSnapshots.Create());
            }

            var text = File.ReadAllText(path);
            Assert.StartsWith(CsvSink.Header, text);
            Assert.DoesNotContain("старое содержимое", text);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void CsvSink_EmptyPath_Throws()
    {
        Assert.ThrowsAny<ArgumentException>(() => new CsvSink(""));
        Assert.ThrowsAny<ArgumentException>(() => new CsvSink("   "));
    }

    private static MetricsSnapshot Snapshot(
        double elapsedSeconds,
        long workingSetBytes,
        long managedHeapBytes,
        double cpuSeconds,
        string label) =>
        new(
            Timestamp: new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero),
            ElapsedSeconds: elapsedSeconds,
            WorkingSetBytes: workingSetBytes,
            ManagedHeapBytes: managedHeapBytes,
            CpuSeconds: cpuSeconds,
            ThreadCount: 8,
            MinorPageFaults: 100,
            MajorPageFaults: 2,
            BlockInputOps: 3,
            BlockOutputOps: 4,
            Label: label);

    private static string TempPath() =>
        Path.Combine(Path.GetTempPath(), $"profiler-os-tests-{Guid.NewGuid():N}.csv");
}
