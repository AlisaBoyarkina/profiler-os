using System.Globalization;

namespace ProfilerOs.Cli;

/// <summary>
/// Аргументы режима <c>run</c>: профайлер запускает внешнюю программу,
/// снимает CPU-метрики и пишет JSON для оркестратора.
///
/// Синтаксис:
/// <code>
/// profiler-os run &lt;путь&gt; [--interval 100] [--output report.json]
///                [--timeout 60] [-- аргументы целевой программы...]
/// </code>
/// </summary>
public sealed record RunOptions(
    string TargetPath,
    List<string> TargetArguments,
    int IntervalMs,
    string OutputPath,
    double? TimeoutSeconds)
{
    public const int DefaultIntervalMs = 100;
    public const string DefaultOutputPath = "report.json";
    public const int MaxIntervalMs = 60_000;

    public const string Usage =
        "Использование: profiler-os run <путь> [--interval 100] [--output report.json] [--timeout 60] [-- аргументы...]\n" +
        "  путь       исполняемый файл или .dll целевой программы\n" +
        "  --interval период снятия метрик, мс (по умолчанию 100)\n" +
        "  --output   путь к JSON-отчёту (по умолчанию report.json)\n" +
        "  --timeout  максимальное время работы, секунды (по умолчанию без ограничения)\n" +
        "  --         всё после этого передаётся целевой программе\n" +
        "Пример: profiler-os run ./Handlers.SingleThread --interval 100 --output single.json -- --size 5000000";

    public static bool TryParse(
        IReadOnlyList<string> args,
        out RunOptions? options,
        out string error)
    {
        options = null;
        error = string.Empty;

        if (args.Count < 2)
        {
            error = "не указан путь к целевой программе.";
            return false;
        }

        var targetPath = args[1];
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            error = "путь к целевой программе не может быть пустым.";
            return false;
        }

        var interval = DefaultIntervalMs;
        var output = DefaultOutputPath;
        double? timeout = null;
        var targetArgs = new List<string>();
        var afterSeparator = false;

        for (var i = 2; i < args.Count; i++)
        {
            var arg = args[i];

            if (afterSeparator)
            {
                targetArgs.Add(arg);
                continue;
            }

            if (arg == "--")
            {
                afterSeparator = true;
                continue;
            }

            if (arg is "--interval" or "--output" or "--timeout")
            {
                if (i + 1 >= args.Count)
                {
                    error = $"после {arg} ожидается значение.";
                    return false;
                }

                var value = args[++i];
                switch (arg)
                {
                    case "--interval":
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out interval) ||
                            interval <= 0 || interval > MaxIntervalMs)
                        {
                            error = $"интервал должен быть целым в диапазоне 1..{MaxIntervalMs} мс, получено «{value}».";
                            return false;
                        }
                        break;

                    case "--output":
                        if (string.IsNullOrWhiteSpace(value))
                        {
                            error = "путь к JSON-отчёту не может быть пустым.";
                            return false;
                        }
                        output = value;
                        break;

                    case "--timeout":
                        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var t) ||
                            !double.IsFinite(t) || t <= 0)
                        {
                            error = $"таймаут должен быть положительным числом секунд, получено «{value}».";
                            return false;
                        }
                        timeout = t;
                        break;
                }

                continue;
            }

            // Аргумент без флага до `--` считаем аргументом цели.
            targetArgs.Add(arg);
        }

        options = new RunOptions(targetPath, targetArgs, interval, output, timeout);
        return true;
    }
}
