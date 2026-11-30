using System.Diagnostics;

namespace ProfilerOs.Workloads;

/// <summary>
/// Одна и та же задача — обработать массив чисел — тремя способами.
/// Нужна, чтобы сравнить поведение программы на разных устройствах
/// и показать связь с архитектурой (кэш, потоки, сборка мусора).
/// </summary>
public interface IWorkload
{
    string Name { get; }
    double Run(int size);
    double LastResult { get; }
}

/// <summary>Последовательный обход массива: базовая линия.</summary>
public sealed class SequentialWorkload : IWorkload
{
    public string Name => "sequential";
    public double LastResult { get; private set; }

    public double Run(int size)
    {
        var data = new double[size];
        for (int i = 0; i < size; i++) data[i] = i * 0.5;

        var sw = Stopwatch.StartNew();
        double sum = 0;
        for (int i = 0; i < size; i++)
            sum += Math.Sqrt(data[i] + 1.0);
        LastResult = sum;
        return sw.Elapsed.TotalSeconds;
    }
}

/// <summary>Та же работа через Parallel.For: потоки и переключения контекста.</summary>
public sealed class ParallelWorkload : IWorkload
{
    public string Name => "parallel";
    public double LastResult { get; private set; }

    public double Run(int size)
    {
        var data = new double[size];
        for (int i = 0; i < size; i++) data[i] = i * 0.5;

        var sw = Stopwatch.StartNew();
        double total = 0;
        Parallel.For(0, size, () => 0.0, (i, _, local) =>
        {
            return local + Math.Sqrt(data[i] + 1.0);
        }, local =>
        {
            // Interlocked.Exchange(ref total, total + local) читает total и
            // пишет результат неатомарно: два потока могут потерять вклад
            // друг друга. CAS-цикл добавляет локальную сумму без потерь.
            double current;
            do
            {
                current = Volatile.Read(ref total);
            }
            while (Interlocked.CompareExchange(ref total, current + local, current) != current);
        });
        LastResult = total;
        return sw.Elapsed.TotalSeconds;
    }
}

/// <summary>
/// Та же работа, но с постоянными аллокациями: давление на сборщик мусора,
/// рост рабочего множества и страничные отказы.
/// </summary>
public sealed class AllocHeavyWorkload : IWorkload
{
    public string Name => "alloc";
    public double LastResult { get; private set; }

    public double Run(int size)
    {
        var sw = Stopwatch.StartNew();
        double sum = 0;
        const int chunk = 1024;
        for (int start = 0; start < size; start += chunk)
        {
            // Последний блок может быть короче chunk: иначе нагрузка
            // обрабатывала бы больше элементов, чем задано в size.
            int count = Math.Min(chunk, size - start);
            var slice = new double[count];           // аллокация на каждом шаге
            for (int i = 0; i < count; i++) slice[i] = (start + i) * 0.5;
            for (int i = 0; i < count; i++) sum += Math.Sqrt(slice[i] + 1.0);
        }
        LastResult = sum;
        return sw.Elapsed.TotalSeconds;
    }
}
