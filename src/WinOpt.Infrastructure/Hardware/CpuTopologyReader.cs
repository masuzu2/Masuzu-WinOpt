using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace WinOpt.Infrastructure.Hardware;

/// <summary>
/// Reads CPU topology via <c>GetLogicalProcessorInformationEx</c>. Used to detect P-core / E-core counts on Intel
/// Alder Lake+ and AMD Zen 5 hybrid SKUs, and to compute true physical-core counts vs logical processors when
/// SMT/HT is enabled.
/// </summary>
[SupportedOSPlatform("windows")]
public static class CpuTopologyReader
{
    private const int RelationProcessorCore = 0;
    private const int RelationCache = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct GroupAffinity
    {
        public ulong Mask;
        public ushort Group;
        public ushort Reserved0;
        public ushort Reserved1;
        public ushort Reserved2;
    }

    public sealed record TopologySnapshot(
        int PhysicalCores,
        int LogicalProcessors,
        int PerformanceCores,
        int EfficiencyCores,
        int L1KB,
        int L2KB,
        int L3KB,
        int NumaNodeCount);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetLogicalProcessorInformationEx(
        int relationshipType,
        IntPtr buffer,
        ref uint returnedLength);

    public static TopologySnapshot Read()
    {
        int physical = 0, logical = 0, pCores = 0, eCores = 0;
        int l1 = 0, l2 = 0, l3 = 0;
        int numaNodes = Environment.ProcessorCount > 0 ? 1 : 0;

        ReadEx(RelationProcessorCore, (ReadOnlySpan<byte> span) =>
        {
            int offset = 0;
            while (offset < span.Length)
            {
                int relationship = BitConverter.ToInt32(span.Slice(offset, 4));
                int size = BitConverter.ToInt32(span.Slice(offset + 4, 4));
                if (size <= 0) break;

                if (relationship == RelationProcessorCore)
                {
                    // PROCESSOR_RELATIONSHIP layout: Flags (BYTE) at offset+8, EfficiencyClass (BYTE) at offset+9
                    byte flags = span[offset + 8];
                    byte efficiencyClass = span[offset + 9];
                    ushort groupCount = BitConverter.ToUInt16(span.Slice(offset + 10, 2));

                    physical++;
                    // Logical processors = popcount over all GroupAffinity masks
                    int groupBase = offset + 16; // header (4+4) + Flags + Eff + GroupCount + 4 reserved bytes
                    for (int g = 0; g < groupCount; g++)
                    {
                        ulong mask = BitConverter.ToUInt64(span.Slice(groupBase + g * 16, 8));
                        logical += System.Numerics.BitOperations.PopCount(mask);
                    }

                    if (efficiencyClass == 0) eCores++;
                    else pCores++;
                }
                offset += size;
            }
        });

        // If the system isn't hybrid, EfficiencyClass is 0 everywhere -> all "eCores". Re-bucket:
        // hybrid is only true if there are at least two distinct efficiency classes. Without that signal,
        // treat all cores as performance cores.
        if (pCores == 0)
        {
            pCores = eCores;
            eCores = 0;
        }

        ReadEx(RelationCache, span =>
        {
            int offset = 0;
            while (offset < span.Length)
            {
                int relationship = BitConverter.ToInt32(span.Slice(offset, 4));
                int size = BitConverter.ToInt32(span.Slice(offset + 4, 4));
                if (size <= 0) break;

                if (relationship == RelationCache)
                {
                    // CACHE_RELATIONSHIP layout: Level (BYTE) at +8, Associativity (BYTE) +9, LineSize (WORD) +10,
                    // CacheSize (DWORD) +12, Type (CACHE_TYPE enum, DWORD) +16
                    byte level = span[offset + 8];
                    uint cacheSize = BitConverter.ToUInt32(span.Slice(offset + 12, 4));
                    int kb = (int)(cacheSize / 1024);
                    switch (level)
                    {
                        case 1: l1 += kb; break;
                        case 2: l2 += kb; break;
                        case 3: l3 = Math.Max(l3, kb); break; // L3 is usually shared — take max, not sum
                    }
                }
                offset += size;
            }
        });

        return new TopologySnapshot(physical, logical, pCores, eCores, l1, l2, l3, numaNodes);
    }

    private delegate void SpanConsumer(ReadOnlySpan<byte> span);

    private static void ReadEx(int relationshipType, SpanConsumer consume)
    {
        uint length = 0;
        GetLogicalProcessorInformationEx(relationshipType, IntPtr.Zero, ref length);
        if (length == 0) return;

        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!GetLogicalProcessorInformationEx(relationshipType, buffer, ref length)) return;

            unsafe
            {
                var span = new ReadOnlySpan<byte>((void*)buffer, (int)length);
                consume(span);
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
}
