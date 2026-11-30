using ProfilerOs.Cli;

namespace ProfilerOs.Core.Tests;

public sealed class CliOptionsTests
{
    [Fact]
    public void NoArguments_UsesDefaults()
    {
        Assert.True(CliOptions.TryParse(Array.Empty<string>(), out var options, out var error), error);

        Assert.NotNull(options);
        Assert.Equal("sequential", options.WorkloadName);
        Assert.Equal(CliOptions.DefaultSize, options.Size);
        Assert.Equal(CliOptions.DefaultIntervalMs, options.IntervalMs);
        Assert.Equal("metrics_sequential.csv", options.CsvPath);
        Assert.Equal(CliOptions.DefaultDurationSeconds, options.DurationSeconds);
    }

    [Fact]
    public void NullArguments_UseDefaults()
    {
        Assert.True(CliOptions.TryParse(null, out var options, out _));
        Assert.Equal("sequential", options!.WorkloadName);
    }

    [Fact]
    public void AllArguments_AreParsed()
    {
        var args = new[] { "parallel", "3000000", "200", "out.csv", "7.5" };

        Assert.True(CliOptions.TryParse(args, out var options, out var error), error);

        Assert.Equal("parallel", options!.WorkloadName);
        Assert.Equal(3_000_000, options.Size);
        Assert.Equal(200, options.IntervalMs);
        Assert.Equal("out.csv", options.CsvPath);
        Assert.Equal(7.5, options.DurationSeconds);
    }

    [Theory]
    [InlineData("sequential")]
    [InlineData("parallel")]
    [InlineData("alloc")]
    [InlineData("PARALLEL")]
    [InlineData("Alloc")]
    public void KnownWorkloads_AreAcceptedCaseInsensitively(string name)
    {
        Assert.True(CliOptions.TryParse(new[] { name }, out var options, out var error), error);
        Assert.Equal(name.ToLowerInvariant(), options!.WorkloadName);
    }

    [Theory]
    [InlineData("bogus")]
    [InlineData("seq")]
    [InlineData(" ")]
    public void UnknownWorkload_IsRejected(string name)
    {
        Assert.False(CliOptions.TryParse(new[] { name }, out var options, out var error));
        Assert.Null(options);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("1,5")]
    [InlineData("4 000 000")]
    [InlineData("99999999999999999999")]
    public void InvalidSize_IsRejected(string size)
    {
        Assert.False(CliOptions.TryParse(new[] { "sequential", size }, out _, out var error));
        Assert.Contains("размер", error);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    public void NonPositiveSize_IsRejected(string size)
    {
        Assert.False(CliOptions.TryParse(new[] { "sequential", size }, out _, out var error));
        Assert.Contains("размер", error);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("60001")]
    public void InvalidInterval_IsRejected(string interval)
    {
        Assert.False(CliOptions.TryParse(new[] { "sequential", "100", interval }, out _, out var error));
        Assert.Contains("интервал", error);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    public void InvalidDuration_IsRejected(string duration)
    {
        Assert.False(CliOptions.TryParse(new[] { "sequential", "100", "100", "out.csv", duration },
            out _, out var error));
        Assert.Contains("длительность", error);
    }

    [Fact]
    public void Duration_WithDot_IsParsedAsFivePointFive_EvenInCommaCulture()
    {
        using var _ = TestCulture.UseCommaCulture();

        Assert.True(CliOptions.TryParse(
            new[] { "sequential", "100", "100", "out.csv", "5.5" },
            out var options, out var error), error);

        Assert.Equal(5.5, options!.DurationSeconds);
    }

    [Fact]
    public void Duration_WithComma_IsRejected_EvenInCommaCulture()
    {
        // double.Parse("5,5") на ru-RU вернул бы 55 — молчаливая ошибка в 10 раз.
        using var _ = TestCulture.UseCommaCulture();

        Assert.False(CliOptions.TryParse(
            new[] { "sequential", "100", "100", "out.csv", "5,5" },
            out var options, out var error));

        Assert.Null(options);
        Assert.Contains("длительность", error);
    }

    [Fact]
    public void EmptyCsvPath_IsRejected()
    {
        Assert.False(CliOptions.TryParse(
            new[] { "sequential", "100", "100", "   ", "5" }, out _, out var error));
        Assert.Contains("CSV", error);
    }

    [Fact]
    public void ExtraArguments_AreRejected()
    {
        var args = new[] { "sequential", "100", "100", "out.csv", "5", "sixth" };

        Assert.False(CliOptions.TryParse(args, out var options, out var error));

        Assert.Null(options);
        Assert.Contains("лишние", error);
    }

    [Fact]
    public void DefaultCsvPath_UsesNormalizedWorkloadName()
    {
        Assert.True(CliOptions.TryParse(new[] { "Alloc" }, out var options, out _));
        Assert.Equal("metrics_alloc.csv", options!.CsvPath);
    }

    [Fact]
    public void NegativeSize_DoesNotThrowButReturnsError()
    {
        // Раньше new double[-1] давал OverflowException уже внутри нагрузки.
        var ex = Record.Exception(() =>
            CliOptions.TryParse(new[] { "sequential", "-10" }, out _, out _));

        Assert.Null(ex);
    }

    [Fact]
    public void Usage_MentionsAllWorkloadsAndExecutable()
    {
        Assert.Contains("profiler-os", CliOptions.Usage);
        Assert.Contains("sequential", CliOptions.Usage);
        Assert.Contains("parallel", CliOptions.Usage);
        Assert.Contains("alloc", CliOptions.Usage);
    }
}
