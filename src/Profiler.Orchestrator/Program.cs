using ProfilerOs.Orchestrator;
using System.Globalization;
using System.Net;
using System.Text;
using ProfilerOs.Core;

if (args.Length < 1)
{
    Console.Error.WriteLine("Использование: profiler-orchestrator <report.json> [папка_вывода]");
    return 2;
}

var reportPath = args[0];
var outputDir = args.Length > 1 ? args[1] : "charts";
var report = JsonReport.Read(reportPath);

if (report is null)
{
    Console.Error.WriteLine($"Не удалось прочитать отчёт: {reportPath}");
    return 1;
}

Directory.CreateDirectory(outputDir);

var cpuPoints = report.Samples
    .Select(s => (s.ElapsedSeconds, s.CpuPercent))
    .ToList();
var threadPoints = report.Samples
    .Select(s => (s.ElapsedSeconds, (double?)s.ThreadCount))
    .ToList();
var memoryPoints = report.Samples
    .Select(s => (s.ElapsedSeconds, (double?)(s.WorkingSetBytes / 1024.0 / 1024.0)))
    .ToList();

SvgChart.Line(Path.Combine(outputDir, "cpu.svg"),
    "Загрузка CPU целевой программы (100 % = все ядра)", "CPU, %", cpuPoints, "#1f4e79");
SvgChart.Line(Path.Combine(outputDir, "threads.svg"),
    "Число потоков", "Потоки, шт", threadPoints, "#548235");
SvgChart.Line(Path.Combine(outputDir, "memory.svg"),
    "Рабочий набор", "Память, МБ", memoryPoints, "#c00000");

var last = report.Samples.LastOrDefault();
var threadBars = last?.Threads
    .OrderByDescending(t => t.CpuSeconds)
    .Take(12)
    .Select(t => ($"Поток {t.Id}", t.CpuSeconds))
    .ToList() ?? new List<(string, double)>();

SvgChart.Bars(Path.Combine(outputDir, "threads_cpu.svg"),
    "CPU-время по потокам (последний снимок)", "Секунды", threadBars, "#7030a0");

WriteSummaryCsv(Path.Combine(outputDir, "summary.csv"), report);
WriteHtml(Path.Combine(outputDir, "report.html"), report);

Console.WriteLine($"Отчёт: {reportPath}");
Console.WriteLine($"Графики: {Path.GetFullPath(outputDir)}");
Console.WriteLine("  cpu.svg, threads.svg, memory.svg, threads_cpu.svg, summary.csv, report.html");
return 0;

static void WriteSummaryCsv(string path, RunReport report)
{
    var c = CultureInfo.InvariantCulture;
    var avg = CpuMath.AverageCpuPercent(report.Samples);
    var lines = new List<string>
    {
        "key,value",
        Row("run_id", report.RunId),
        Row("os", report.Environment.OsDescription),
        Row("os_version", report.Environment.OsVersion),
        Row("framework", report.Environment.FrameworkDescription),
        Row("process_architecture", report.Environment.ProcessArchitecture),
        Row("os_architecture", report.Environment.OsArchitecture),
        Row("logical_processors", report.Environment.ProcessorCount.ToString(c)),
        Row("cpu_name", report.StaticCpu.Name),
        Row("cpu_vendor", report.StaticCpu.Vendor),
        Row("cpu_physical_cores", report.StaticCpu.PhysicalCores.ToString(c)),
        Row("cpu_logical_processors", report.StaticCpu.LogicalProcessors.ToString(c)),
        Row("cpu_base_mhz", report.StaticCpu.BaseFrequencyMHz?.ToString(c) ?? ""),
        Row("cpu_l1_bytes", report.StaticCpu.L1CacheBytes?.ToString(c) ?? ""),
        Row("cpu_l2_bytes", report.StaticCpu.L2CacheBytes?.ToString(c) ?? ""),
        Row("cpu_l3_bytes", report.StaticCpu.L3CacheBytes?.ToString(c) ?? ""),
        Row("target_path", report.Target.Path),
        Row("target_pid", report.Target.Pid.ToString(c)),
        Row("target_exit_code", report.Target.ExitCode?.ToString(c) ?? ""),
        Row("wall_clock_s", report.Target.WallClockSeconds.ToString("F3", c)),
        Row("cpu_s", report.Target.CpuSeconds.ToString("F3", c)),
        Row("user_cpu_s", report.Target.UserCpuSeconds.ToString("F3", c)),
        Row("privileged_cpu_s", report.Target.PrivilegedCpuSeconds.ToString("F3", c)),
        Row("peak_threads", report.Target.PeakThreadCount.ToString(c)),
        Row("samples", report.Samples.Count.ToString(c)),
        Row("avg_cpu_percent", avg?.ToString("F2", c) ?? ""),
    };

    File.WriteAllLines(path, lines);

    string Row(string key, string value) => $"{Escape(key)},{Escape(value)}";
}

static void WriteHtml(string path, RunReport report)
{
    var avg = CpuMath.AverageCpuPercent(report.Samples);
    var sb = new StringBuilder();
    sb.AppendLine("<!doctype html><html lang=\"ru\"><head><meta charset=\"utf-8\">");
    sb.AppendLine("<title>Отчёт профайлера</title>");
    sb.AppendLine("<style>body{font-family:Arial,sans-serif;margin:32px;color:#222}table{border-collapse:collapse;margin:12px 0 24px}td,th{border:1px solid #ccc;padding:6px 10px;text-align:left}th{background:#f3f3f3}img{max-width:100%;border:1px solid #eee;margin:12px 0}</style>");
    sb.AppendLine("</head><body>");
    sb.AppendLine("<h1>Отчёт профайлера</h1>");
    sb.AppendLine($"<p>Run ID: <code>{H(report.RunId)}</code></p>");

    sb.AppendLine("<h2>Среда</h2><table>");
    AddRow(sb, "ОС", report.Environment.OsDescription);
    AddRow(sb, "Версия ОС", report.Environment.OsVersion);
    AddRow(sb, ".NET", report.Environment.FrameworkDescription);
    AddRow(sb, "Архитектура процесса", report.Environment.ProcessArchitecture);
    AddRow(sb, "Логических процессоров", report.Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture));
    sb.AppendLine("</table>");

    sb.AppendLine("<h2>Процессор</h2><table>");
    AddRow(sb, "Модель", report.StaticCpu.Name);
    AddRow(sb, "Производитель", report.StaticCpu.Vendor);
    AddRow(sb, "Физических ядер", report.StaticCpu.PhysicalCores.ToString(CultureInfo.InvariantCulture));
    AddRow(sb, "Логических процессоров", report.StaticCpu.LogicalProcessors.ToString(CultureInfo.InvariantCulture));
    AddRow(sb, "Базовая частота", report.StaticCpu.BaseFrequencyMHz is { } mhz ? $"{mhz} МГц" : "н/д");
    AddRow(sb, "L1 / L2 / L3", $"{FormatBytes(report.StaticCpu.L1CacheBytes)} / {FormatBytes(report.StaticCpu.L2CacheBytes)} / {FormatBytes(report.StaticCpu.L3CacheBytes)}");
    sb.AppendLine("</table>");

    sb.AppendLine("<h2>Целевая программа</h2><table>");
    AddRow(sb, "Путь", report.Target.Path);
    AddRow(sb, "PID", report.Target.Pid.ToString(CultureInfo.InvariantCulture));
    AddRow(sb, "Код возврата", report.Target.ExitCode?.ToString(CultureInfo.InvariantCulture) ?? "н/д");
    AddRow(sb, "Wall-clock", $"{report.Target.WallClockSeconds:F3} с");
    AddRow(sb, "CPU-время", $"{report.Target.CpuSeconds:F3} с");
    AddRow(sb, "User / System", $"{report.Target.UserCpuSeconds:F3} / {report.Target.PrivilegedCpuSeconds:F3} с");
    AddRow(sb, "Пик потоков", report.Target.PeakThreadCount.ToString(CultureInfo.InvariantCulture));
    AddRow(sb, "Средняя загрузка CPU", avg is null ? "н/д" : $"{avg:F1} %");
    sb.AppendLine("</table>");

    sb.AppendLine("<h2>Графики</h2>");
    sb.AppendLine("<img src=\"cpu.svg\" alt=\"CPU\">");
    sb.AppendLine("<img src=\"threads.svg\" alt=\"Потоки\">");
    sb.AppendLine("<img src=\"memory.svg\" alt=\"Память\">");
    sb.AppendLine("<img src=\"threads_cpu.svg\" alt=\"CPU по потокам\">");

    if (!string.IsNullOrWhiteSpace(report.Target.StdOut))
        sb.AppendLine($"<h2>stdout</h2><pre>{H(report.Target.StdOut)}</pre>");
    if (!string.IsNullOrWhiteSpace(report.Target.StdErr))
        sb.AppendLine($"<h2>stderr</h2><pre>{H(report.Target.StdErr)}</pre>");

    sb.AppendLine("</body></html>");
    File.WriteAllText(path, sb.ToString());
}

static void AddRow(StringBuilder sb, string key, string value) =>
    sb.AppendLine($"<tr><th>{H(key)}</th><td>{H(value)}</td></tr>");

static string H(string value) => WebUtility.HtmlEncode(value);

static string FormatBytes(long? bytes) => bytes is null
    ? "н/д"
    : bytes >= 1024 * 1024
        ? $"{bytes / 1024.0 / 1024.0:F1} МБ"
        : $"{bytes / 1024.0:F1} КБ";

static string Escape(string value)
{
    if (value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r'))
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    return value;
}
