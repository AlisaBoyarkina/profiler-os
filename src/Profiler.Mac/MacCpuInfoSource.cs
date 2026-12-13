using System.Runtime.InteropServices;
using ProfilerOs.Core;

namespace ProfilerOs.Platform;

/// <summary>
/// Статические характеристики CPU на macOS через sysctl.
/// Одна публичная функция — одна характеристика; <see cref="Capture"/>
/// только собирает их в <see cref="CpuStaticInfo"/>.
/// </summary>
public sealed class MacCpuInfoSource : ICpuInfoSource
{
    public CpuStaticInfo Capture() => new(
        Name: GetName(),
        Vendor: GetVendor(),
        Architecture: GetArchitecture(),
        PhysicalCores: GetPhysicalCoreCount(),
        LogicalProcessors: GetLogicalProcessorCount(),
        BaseFrequencyMHz: GetBaseFrequencyMHz(),
        MaxFrequencyMHz: null,
        L1CacheBytes: GetL1CacheBytes(),
        L2CacheBytes: GetL2CacheBytes(),
        L3CacheBytes: GetL3CacheBytes(),
        Features: GetFeatures(),
        Source: "sysctl");

    public string GetName()
    {
        var name = ReadString("machdep.cpu.brand_string");
        return string.IsNullOrWhiteSpace(name) ? "Apple CPU" : name;
    }

    public string GetVendor()
    {
        var vendor = ReadString("machdep.cpu.vendor");
        if (!string.IsNullOrWhiteSpace(vendor))
            return vendor;
        return GetName().StartsWith("Apple", StringComparison.OrdinalIgnoreCase) ? "Apple" : "Unknown";
    }

    public string GetArchitecture() => RuntimeInformation.OSArchitecture.ToString();

    public int GetPhysicalCoreCount()
    {
        var physical = ReadInt("hw.physicalcpu");
        return physical > 0 ? physical : GetLogicalProcessorCount();
    }

    public int GetLogicalProcessorCount()
    {
        var logical = ReadInt("hw.logicalcpu");
        return logical > 0 ? logical : Environment.ProcessorCount;
    }

    public long? GetBaseFrequencyMHz()
    {
        var hz = ReadLong("hw.cpufrequency");
        return hz > 0 ? hz / 1_000_000 : null;
    }

    public long? GetL1CacheBytes()
    {
        var l1i = ReadLong("hw.l1icachesize");
        var l1d = ReadLong("hw.l1dcachesize");
        if (l1i <= 0 && l1d <= 0) return null;
        return (l1i + l1d) * GetPhysicalCoreCount();
    }

    public long? GetL2CacheBytes()
    {
        var l2 = ReadLong("hw.l2cachesize");
        return l2 > 0 ? l2 : null;
    }

    public long? GetL3CacheBytes()
    {
        var l3 = ReadLong("hw.l3cachesize");
        return l3 > 0 ? l3 : null;
    }

    public List<string> GetFeatures()
    {
        var features = new List<string>();
        AddFeature(features, "hw.optional.avx1_0", "AVX");
        AddFeature(features, "hw.optional.avx2_0", "AVX2");
        AddFeature(features, "hw.optional.avx512f", "AVX-512F");
        AddFeature(features, "hw.optional.neon", "NEON");
        return features;
    }

    private static void AddFeature(List<string> features, string key, string name)
    {
        if (ReadInt(key) == 1)
            features.Add(name);
    }

    private static string? ReadString(string name)
    {
        IntPtr length = IntPtr.Zero;
        if (SysctlString(name, IntPtr.Zero, ref length, IntPtr.Zero, IntPtr.Zero) != 0)
            return null;

        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (SysctlString(name, buffer, ref length, IntPtr.Zero, IntPtr.Zero) != 0)
                return null;
            return Marshal.PtrToStringUTF8(buffer, (int)length)?.TrimEnd('\0');
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static int ReadInt(string name)
    {
        IntPtr length = (IntPtr)sizeof(int);
        return SysctlInt(name, out var value, ref length, IntPtr.Zero, IntPtr.Zero) == 0 ? value : 0;
    }

    private static long ReadLong(string name)
    {
        IntPtr length = (IntPtr)sizeof(long);
        return SysctlLong(name, out var value, ref length, IntPtr.Zero, IntPtr.Zero) == 0 ? value : 0;
    }

    [DllImport("libc", EntryPoint = "sysctlbyname", SetLastError = true)]
    private static extern int SysctlString(string name, IntPtr oldp, ref IntPtr oldlenp, IntPtr newp, IntPtr newlen);

    [DllImport("libc", EntryPoint = "sysctlbyname", SetLastError = true)]
    private static extern int SysctlInt(string name, out int oldp, ref IntPtr oldlenp, IntPtr newp, IntPtr newlen);

    [DllImport("libc", EntryPoint = "sysctlbyname", SetLastError = true)]
    private static extern int SysctlLong(string name, out long oldp, ref IntPtr oldlenp, IntPtr newp, IntPtr newlen);
}
