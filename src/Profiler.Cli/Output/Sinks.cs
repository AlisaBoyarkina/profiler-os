using System.Globalization;
using ProfilerOs.Core;

namespace ProfilerOs.Output;

/// <summary>
/// Вывод в CSV. Отдельный класс: сбор метрик ничего не знает о том,
/// куда они уходят — это требование из постановки проекта.
///
/// Формат фиксирован: разделитель — запятая, десятичный разделитель — точка,
/// независимо от текущей культуры. Поля с запятой/кавычкой/переводом строки
/// экранируются по RFC 4180, иначе одна метка ломает всю таблицу.
/// </summary>
public sealed class CsvSink : IMetricsSink
{
    public const string Header =
        "timestamp,elapsed_s,label,working_set_mb,managed_mb,cpu_s,threads," +
        "minor_faults,major_faults,block_in,block_out";

    private readonly StreamWriter _writer;

    public CsvSink(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _writer = new StreamWriter(path, append: false);
        _writer.WriteLine(Header);
        _writer.Flush();
    }

    public void Write(MetricsSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);
        _writer.WriteLine(BuildLine(s));
        _writer.Flush();
    }

    /// <summary>
    /// Формирует одну строку CSV без завершающего перевода строки.
    /// Чистая функция — её можно проверять без файлов и диска.
    /// </summary>
    public static string BuildLine(MetricsSnapshot s)
    {
        ArgumentNullException.ThrowIfNull(s);

        var c = CultureInfo.InvariantCulture;
        return string.Join(",",
            s.Timestamp.ToString("O", c),
            s.ElapsedSeconds.ToString("F3", c),
            EscapeField(s.Label),
            (s.WorkingSetBytes / 1024.0 / 1024.0).ToString("F2", c),
            (s.ManagedHeapBytes / 1024.0 / 1024.0).ToString("F2", c),
            s.CpuSeconds.ToString("F3", c),
            s.ThreadCount.ToString(c),
            s.MinorPageFaults.ToString(c),
            s.MajorPageFaults.ToString(c),
            s.BlockInputOps.ToString(c),
            s.BlockOutputOps.ToString(c));
    }

    /// <summary>
    /// Экранирует поле по RFC 4180: если внутри есть запятая, кавычка или
    /// перевод строки — поле заключается в кавычки, а внутренние кавычки
    /// удваиваются.
    /// </summary>
    public static string EscapeField(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var needsQuotes = value.AsSpan().IndexOfAny(",\"\r\n") >= 0;
        return needsQuotes ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    public void Dispose() => _writer.Dispose();
}

/// <summary>Печать в консоль — для отладки, не для отчёта.</summary>
public sealed class ConsoleSink : IMetricsSink
{
    public void Write(MetricsSnapshot s) =>
        Console.WriteLine(
            $"[{s.ElapsedSeconds,6:F2}s] {s.Label,-10} " +
            $"WS={s.WorkingSetBytes / 1024.0 / 1024.0,7:F1} МБ  " +
            $"CPU={s.CpuSeconds,6:F2}s  потоков={s.ThreadCount,4}  " +
            $"MF={s.MinorPageFaults,7}  MJ={s.MajorPageFaults,5}");

    public void Dispose() { }
}
