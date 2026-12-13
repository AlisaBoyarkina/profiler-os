#pragma warning disable CA1416 // Registry API is guarded by OperatingSystem.IsWindows().
using System.Runtime.InteropServices;
using Microsoft.Win32;
using ProfilerOs.Core;

namespace ProfilerOs.Platform.Windows;

/// <summary>
/// Статические характеристики CPU на Windows: модель и частота — из реестра,
/// число ядер и кэши — через GetLogicalProcessorInformation.
/// Одна публичная функция — одна характеристика.
/// </summary>
public sealed class WindowsCpuInfoSource : ICpuInfoSource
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
        Source: "registry+Win32");

    public string GetName()
    {
        var name = ReadRegistryString(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
        return string.IsNullOrWhiteSpace(name) ? "Unknown CPU" : name.Trim();
    }

    public string GetVendor()
    {
        var vendor = ReadRegistryString(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "VendorIdentifier");
        return string.IsNullOrWhiteSpace(vendor) ? "Unknown" : vendor.Trim();
    }

    public string GetArchitecture() => RuntimeInformation.OSArchitecture.ToString();

    public int GetPhysicalCoreCount()
    {
        var topology = ReadProcessorTopology(GetLogicalProcessorCount());
        return topology.PhysicalCores;
    }

    public int GetLogicalProcessorCount() => Environment.ProcessorCount;

    public long? GetBaseFrequencyMHz()
    {
        var mhz = ReadRegistryInt(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "~MHz");
        return mhz > 0 ? mhz : null;
    }

    public long? GetL1CacheBytes() => ReadProcessorTopology(GetLogicalProcessorCount()).L1;

    public long? GetL2CacheBytes() => ReadProcessorTopology(GetLogicalProcessorCount()).L2;

    public long? GetL3CacheBytes() => ReadProcessorTopology(GetLogicalProcessorCount()).L3;

    public List<string> GetFeatures() => new();

    private static string? ReadRegistryString(string path, string valueName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(valueName) as string;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static int ReadRegistryInt(string path, string valueName)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(valueName) is int value ? value : 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return 0;
        }
    }

    private static (int PhysicalCores, long? L1, long? L2, long? L3) ReadProcessorTopology(int fallbackCores)
    {
        uint length = 0;
        GetLogicalProcessorInformation(IntPtr.Zero, ref length);
        if (length == 0)
            return (fallbackCores, null, null, null);

        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetLogicalProcessorInformation(buffer, ref length))
                return (fallbackCores, null, null, null);

            var size = Marshal.SizeOf<SystemLogicalProcessorInformation>();
            var count = (int)(length / size);
            var cores = 0;
            long l1 = 0, l2 = 0, l3 = 0;

            for (var i = 0; i < count; i++)
            {
                var ptr = IntPtr.Add(buffer, i * size);
                var info = Marshal.PtrToStructure<SystemLogicalProcessorInformation>(ptr);

                if (info.Relationship == RelationProcessorCore)
                    cores++;

                if (info.Relationship == RelationCache)
                {
                    var cache = info.Union.Cache;
                    switch (cache.Level)
                    {
                        case 1: l1 += cache.CacheSize; break;
                        case 2: l2 += cache.CacheSize; break;
                        case 3: l3 += cache.CacheSize; break;
                    }
                }
            }

            return (
                cores > 0 ? cores : fallbackCores,
                l1 > 0 ? l1 : null,
                l2 > 0 ? l2 : null,
                l3 > 0 ? l3 : null);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private const int RelationProcessorCore = 0;
    private const int RelationCache = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemLogicalProcessorInformation
    {
        public UIntPtr ProcessorMask;
        public int Relationship;
        public CacheUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct CacheUnion
    {
        [FieldOffset(0)] public byte Flags;
        [FieldOffset(0)] public CacheDescriptor Cache;
        [FieldOffset(0)] public ulong NodeNumber;
        [FieldOffset(0)] public ulong Reserved0;
        [FieldOffset(0)] public ulong Reserved1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CacheDescriptor
    {
        public byte Level;
        public byte Associativity;
        public ushort LineSize;
        public uint CacheSize;
        public int Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformation(
        IntPtr buffer,
        ref uint returnedLength);
}
