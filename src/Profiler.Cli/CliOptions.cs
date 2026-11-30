using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ProfilerOs.Cli;

/// <summary>
/// Разбор аргументов командной строки, отделённый от запуска.
///
/// Числа разбираются строго в <see cref="CultureInfo.InvariantCulture"/>:
/// на русской локали <c>double.Parse("5.5")</c> либо падает, либо (с
/// AllowThousands) молча превращает 5.5 в 55. Ошибки возвращаются текстом,
/// а не исключением — CLI должен печатать подсказку, а не стектрейс.
/// </summary>
public sealed record CliOptions(
    string WorkloadName,
    int Size,
    int IntervalMs,
    string CsvPath,
    double DurationSeconds)
{
    public const int DefaultSize = 4_000_000;
    public const int DefaultIntervalMs = 100;
    public const double DefaultDurationSeconds = 5.0;
    public const int MaxArguments = 5;
    public const int MaxIntervalMs = 60_000;

    public const string Usage =
        "Использование: profiler-os [нагрузка] [размер] [интервал,мс] [csv] [секунды]\n" +
        "  нагрузка  sequential | parallel | alloc   (по умолчанию sequential)\n" +
        "  размер    число элементов, > 0            (по умолчанию 4000000)\n" +
        "  интервал  период снятия метрик, мс, > 0   (по умолчанию 100)\n" +
        "  csv       путь к файлу метрик             (по умолчанию metrics_<нагрузка>.csv)\n" +
        "  секунды   длительность нагрузки, > 0       (по умолчанию 5)\n" +
        "Пример: profiler-os sequential 3000000 200 metrics_sequential.csv 5";

    public static bool IsKnownWorkload(string? name) =>
        string.Equals(name, "sequential", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "parallel", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "alloc", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Разбирает аргументы. При ошибке возвращает <c>false</c> и текст в
    /// <paramref name="error"/>; <paramref name="options"/> тогда <c>null</c>.
    /// </summary>
    public static bool TryParse(
        IReadOnlyList<string>? args,
        [NotNullWhen(true)] out CliOptions? options,
        out string error)
    {
        options = null;
        error = string.Empty;
        args ??= Array.Empty<string>();

        if (args.Count > MaxArguments)
        {
            error = $"лишние аргументы: ожидается не больше {MaxArguments}, получено {args.Count}.";
            return false;
        }

        var workload = "sequential";
        if (args.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(args[0]))
            {
                error = "имя нагрузки не может быть пустым (sequential, parallel или alloc).";
                return false;
            }

            workload = args[0].Trim().ToLowerInvariant();
            if (!IsKnownWorkload(workload))
            {
                error = $"неизвестная нагрузка: «{args[0]}» (ожидается sequential, parallel или alloc).";
                return false;
            }
        }

        var size = DefaultSize;
        if (args.Count > 1 && !TryParseInt(args[1], "размер", out size, out error))
            return false;

        if (size <= 0)
        {
            error = $"размер должен быть положительным, получено {size}.";
            return false;
        }

        var intervalMs = DefaultIntervalMs;
        if (args.Count > 2 && !TryParseInt(args[2], "интервал", out intervalMs, out error))
            return false;

        if (intervalMs <= 0 || intervalMs > MaxIntervalMs)
        {
            error = $"интервал должен быть в диапазоне 1..{MaxIntervalMs} мс, получено {intervalMs}.";
            return false;
        }

        var csvPath = args.Count > 3 ? args[3] : $"metrics_{workload}.csv";
        if (string.IsNullOrWhiteSpace(csvPath))
        {
            error = "путь к CSV не может быть пустым.";
            return false;
        }

        var durationSeconds = DefaultDurationSeconds;
        if (args.Count > 4 && !TryParseDouble(args[4], "длительность", out durationSeconds, out error))
            return false;

        if (!double.IsFinite(durationSeconds) || durationSeconds <= 0)
        {
            error = "длительность должна быть конечным положительным числом секунд.";
            return false;
        }

        options = new CliOptions(workload, size, intervalMs, csvPath, durationSeconds);
        return true;
    }

    private static bool TryParseInt(string text, string field, out int value, out string error)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            error = $"не удалось разобрать {field}: «{text}» (ожидается целое число).";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryParseDouble(string text, string field, out double value, out string error)
    {
        // NumberStyles.Float не разрешает разделитель тысяч, поэтому «5,5» и
        // «5.5» не могут неожиданно превратиться в 55.
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            error = $"не удалось разобрать {field}: «{text}» (ожидается число, например 5 или 5.5).";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
