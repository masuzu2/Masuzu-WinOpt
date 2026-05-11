using System.Runtime.Intrinsics.X86;

namespace WinOpt.Infrastructure.Hardware;

/// <summary>Probes ISA extensions via <c>System.Runtime.Intrinsics.X86</c> — avoids hand-rolling CPUID.</summary>
public static class CpuFeatureDetector
{
    public readonly record struct Features(bool Sse42, bool Avx, bool Avx2, bool Avx512);

    public static Features Detect() => new(
        Sse42: Sse42.IsSupported,
        Avx: Avx.IsSupported,
        Avx2: Avx2.IsSupported,
        // .NET 8 exposes individual AVX-512 sub-instructions; F is the baseline.
        Avx512: Avx512F.IsSupported);
}
