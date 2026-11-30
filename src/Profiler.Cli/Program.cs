using System.Diagnostics;
using System.Runtime.InteropServices;
using ProfilerOs.Cli;
using ProfilerOs.Core;
using ProfilerOs.Output;
using ProfilerOs.Platform;
using ProfilerOs.Platform.Windows;
using ProfilerOs.Workloads;

// Разбор аргументов — до любых действий: при ошибке печатаем подсказку и
// выходим с ненулевым кодом, а не падаем со стектрейсом FormatException.
if (!CliOptions.TryParse(args, out var options, out var argumentError))
{
    Console.Error.WriteLine(argumentError);
    Console.Error.WriteLine();
    Console.Error.WriteLine(CliOptions.Usage);
    return 2;
}

IWorkload workload = options.WorkloadName switch
{
    "sequential" => new SequentialWorkload(),
    "parallel" => new ParallelWorkload(),
    "alloc" => new AllocHeavyWorkload(),
    // CliOptions уже проверил имя; сюда можно попасть только при рассинхроне.
    _ => throw new ArgumentException($"неизвестная нагрузка: {options.WorkloadName}")
};

// Сбор и вывод разделены: источник знает только о метриках,
// приёмники — только о том, как их записать.
IMetricsSource source = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
    ? new WindowsMetricsSource()
    : new MacMetricsSource();

// Process внутри источника держит нативный handle. Интерфейс IMetricsSource
// его не требует, поэтому освобождаем через IDisposable, не ломая API.
using var sourceOwner = source as IDisposable;
using var csv = new CsvSink(options.CsvPath);
using var console = new ConsoleSink();
var sinks = new List<IMetricsSink> { csv, console };

Console.WriteLine($"Нагрузка: {workload.Name}, размер: {options.Size:N0}, интервал: {options.IntervalMs} мс");
Console.WriteLine($"Файл метрик: {options.CsvPath}");
Console.WriteLine();

using var stop = new CancellationTokenSource();
var sampler = Task.Run(async () =>
{
    while (!stop.IsCancellationRequested)
    {
        var snapshot = source.Capture(workload.Name);
        foreach (var sink in sinks) sink.Write(snapshot);
        try { await Task.Delay(options.IntervalMs, stop.Token); } catch (TaskCanceledException) { break; }
    }
});

// Дать сэмплеру снять базовую точку до начала работы.
await Task.Delay(options.IntervalMs * 2);

var sw = Stopwatch.StartNew();
int passes = 0;
double workSeconds = 0;
while (sw.Elapsed.TotalSeconds < options.DurationSeconds)
{
    workSeconds += workload.Run(options.Size);
    passes++;
}
sw.Stop();

await Task.Delay(options.IntervalMs * 2);
stop.Cancel();
await sampler;

Console.WriteLine();
Console.WriteLine($"Проходов: {passes}, суммарно в нагрузке: {workSeconds:F3} с");
Console.WriteLine($"Всего с профилированием: {sw.Elapsed.TotalSeconds:F3} с");
Console.WriteLine("Готово. CSV можно открыть в Numbers/Excel и построить график.");
return 0;
