using System.Runtime.InteropServices;

namespace ProfilerOs.Core;

/// <summary>
/// Среда, в которой выполняется тест. Это те самые данные об ОС, которых
/// не хватало в выводе: без них нельзя сравнивать «быстро на одном ПК,
/// медленно на другом» — непонятно, что именно сравниваем.
/// </summary>
public sealed record EnvironmentInfo(
    string OsDescription,
    string OsVersion,
    string FrameworkDescription,
    string ProcessArchitecture,
    string OsArchitecture,
    int ProcessorCount,
    bool Is64BitOperatingSystem,
    int SystemPageSize,
    string MachineName,
    string UserName)
{
    public static EnvironmentInfo Capture() => new(
        OsDescription: RuntimeInformation.OSDescription,
        OsVersion: Environment.OSVersion.ToString(),
        FrameworkDescription: RuntimeInformation.FrameworkDescription,
        ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
        OsArchitecture: RuntimeInformation.OSArchitecture.ToString(),
        ProcessorCount: Environment.ProcessorCount,
        Is64BitOperatingSystem: Environment.Is64BitOperatingSystem,
        SystemPageSize: Environment.SystemPageSize,
        MachineName: Environment.MachineName,
        UserName: Environment.UserName);
}

/// <summary>
/// Статические характеристики процессора. Собираются один раз до запуска
/// целевой программы и не меняются во время теста.
/// </summary>
public sealed record CpuStaticInfo(
    string Name,
    string Vendor,
    string Architecture,
    int PhysicalCores,
    int LogicalProcessors,
    long? BaseFrequencyMHz,
    long? MaxFrequencyMHz,
    long? L1CacheBytes,
    long? L2CacheBytes,
    long? L3CacheBytes,
    List<string> Features,
    string Source);

/// <summary>Источник статических характеристик ЦП. Одна платформа — одна реализация.</summary>
public interface ICpuInfoSource
{
    CpuStaticInfo Capture();
}

/// <summary>CPU-время одного потока целевого процесса.</summary>
public sealed record ThreadCpuSample(int Id, double CpuSeconds, string? State);

/// <summary>
/// Один динамический снимок нагрузки на ЦП со стороны целевой программы.
/// Все CPU-времена накопительные, <see cref="CpuPercent"/> — производная
/// от двух соседних снимков.
/// </summary>
public sealed record CpuSample(
    DateTimeOffset Timestamp,
    double ElapsedSeconds,
    double TotalCpuSeconds,
    double UserCpuSeconds,
    double PrivilegedCpuSeconds,
    double? CpuPercent,
    int ThreadCount,
    long WorkingSetBytes,
    long PrivateBytes,
    List<ThreadCpuSample> Threads);

/// <summary>Итог одного запуска целевой программы.</summary>
public sealed record TargetInfo(
    string Path,
    List<string> Arguments,
    int Pid,
    int? ExitCode,
    double WallClockSeconds,
    double CpuSeconds,
    double UserCpuSeconds,
    double PrivilegedCpuSeconds,
    int PeakThreadCount,
    string StdOut,
    string StdErr,
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt);

/// <summary>
/// Полный отчёт профайлера. Именно его читает оркестратор и строит графики.
/// Профайлер не знает, как рисуются графики, — только отдаёт данные.
/// </summary>
public sealed record RunReport(
    int SchemaVersion,
    string RunId,
    EnvironmentInfo Environment,
    CpuStaticInfo StaticCpu,
    TargetInfo Target,
    List<CpuSample> Samples);

/// <summary>Производные CPU-метрики. Отдельно от сбора — их можно тестировать без ОС.</summary>
public static class CpuMath
{
    /// <summary>
    /// Загрузка ЦП в процентах: <c>Δcpu / Δwall / N * 100</c>.
    /// 100 % — все логические процессоры заняты; 100/N % — одно ядро.
    /// Возвращает <c>null</c> для первого замера, при <c>Δt ≤ 0</c> и если
    /// счётчик процессорного времени уменьшился.
    /// </summary>
    public static double? CpuPercent(
        double previousCpuSeconds,
        double currentCpuSeconds,
        double deltaSeconds,
        int processorCount)
    {
        if (processorCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(processorCount), processorCount,
                "Число процессоров должно быть положительным.");

        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0)
            return null;

        if (!double.IsFinite(previousCpuSeconds) || !double.IsFinite(currentCpuSeconds))
            return null;

        var deltaCpu = currentCpuSeconds - previousCpuSeconds;
        if (deltaCpu < 0)
            return null;

        return deltaCpu / deltaSeconds / processorCount * 100.0;
    }

    /// <summary>Средняя загрузка по снимкам, у которых уже есть процент.</summary>
    public static double? AverageCpuPercent(IEnumerable<CpuSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);

        var values = samples
            .Select(s => s.CpuPercent)
            .Where(v => v.HasValue)
            .Select(v => v!.Value)
            .ToList();

        return values.Count == 0 ? null : values.Average();
    }

    /// <summary>Максимальное число потоков за запуск.</summary>
    public static int PeakThreadCount(IEnumerable<CpuSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var max = 0;
        foreach (var sample in samples)
            max = Math.Max(max, sample.ThreadCount);
        return max;
    }
}
