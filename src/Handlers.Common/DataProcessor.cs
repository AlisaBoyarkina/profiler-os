using System.Diagnostics;
using System.Text.Json;

namespace ProfilerOs.Handlers;

/// <summary>
/// Одинаковая вычислительная работа для двух обработчиков.
/// Задача CPU-bound, чтобы многопоточная версия могла масштабироваться;
/// checksum не зависит от порядка обхода (XOR), поэтому результаты
/// одноточной и многопоточной версий можно сравнивать.
/// </summary>
public static class DataProcessor
{
    public const int WorkIterations = 8;

    public static double[] CreateData(int size)
    {
        var data = new double[size];
        for (var i = 0; i < size; i++)
            data[i] = 1.0 + (i % 100_000) * 0.0001;
        return data;
    }

    public static long ProcessSingle(double[] data)
    {
        long checksum = 0;
        foreach (var value in data)
            checksum += ProcessElement(value);
        return checksum;
    }

    public static long ProcessParallel(double[] data, int degreeOfParallelism)
    {
        long checksum = 0;
        var options = new ParallelOptions { MaxDegreeOfParallelism = degreeOfParallelism };

        Parallel.For(0, data.Length, options, i =>
        {
            var hash = ProcessElement(data[i]);
            Interlocked.Add(ref checksum, hash);
        });

        return checksum;
    }

    private static long ProcessElement(double value)
    {
        var x = value;
        for (var k = 0; k < WorkIterations; k++)
            x = Math.Sqrt(x * x + 1.0) + Math.Sin(x);
        return BitConverter.DoubleToInt64Bits(x);
    }
}

/// <summary>Общий запуск: разбор аргументов, прогрев, замер, JSON в stdout.</summary>
public static class HandlerRunner
{
    public const int DefaultSize = 5_000_000;
    public const int DefaultRepeat = 1;

    public static int Run(string mode, string[] args)
    {
        if (!TryParse(args, out var size, out var repeat, out var error))
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine("Использование: handler [--size 5000000] [--repeat 1]");
            return 2;
        }

        var data = DataProcessor.CreateData(size);

        // Прогрев: JIT и первые страницы не должны попадать в измерение.
        _ = mode == "single"
            ? DataProcessor.ProcessSingle(data)
            : DataProcessor.ProcessParallel(data, Environment.ProcessorCount);

        var process = Process.GetCurrentProcess();
        process.Refresh();
        var cpuBefore = process.TotalProcessorTime;

        var sw = Stopwatch.StartNew();
        long checksum = 0;
        for (var r = 0; r < repeat; r++)
        {
            checksum = mode == "single"
                ? DataProcessor.ProcessSingle(data)
                : DataProcessor.ProcessParallel(data, Environment.ProcessorCount);
        }
        sw.Stop();

        process.Refresh();
        var cpuAfter = process.TotalProcessorTime;

        var result = new
        {
            mode,
            size,
            repeat,
            elapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 3),
            cpuMs = Math.Round((cpuAfter - cpuBefore).TotalMilliseconds, 3),
            checksum,
            logicalProcessors = Environment.ProcessorCount,
            processId = Environment.ProcessId,
        };

        Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static bool TryParse(string[] args, out int size, out int repeat, out string error)
    {
        size = DefaultSize;
        repeat = DefaultRepeat;
        error = string.Empty;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg is not ("--size" or "--repeat"))
            {
                error = $"неизвестный аргумент: «{arg}»";
                return false;
            }

            if (i + 1 >= args.Length)
            {
                error = $"после {arg} ожидается значение.";
                return false;
            }

            var value = args[++i];
            if (!int.TryParse(value, out var parsed) || parsed <= 0)
            {
                error = $"{arg} должен быть положительным целым, получено «{value}».";
                return false;
            }

            if (arg == "--size") size = parsed;
            else repeat = parsed;
        }

        if (size < 1_000)
        {
            error = "размер должен быть не меньше 1000 элементов.";
            return false;
        }

        return true;
    }
}
