using System.Diagnostics;

namespace WinOpt.Benchmarks.Implementations;

/// <summary>
/// Random 4 KB read benchmark against a freshly-created 1 GB temp file. Measures IOPS observed by an application
/// — this is what games and editors actually see during asset streaming.
/// </summary>
/// <remarks>
/// Caveat: Windows aggressively caches recently-written files in RAM. Even though we use
/// <see cref="FileOptions.RandomAccess"/>, the first ~1 GB of reads will largely hit the page cache. The benchmark
/// is still useful for comparing before/after the same plan change (cache behavior is the same in both runs) —
/// but it should NOT be read as a hardware-only IOPS number. The "Notes" field reports the test-file path so the
/// user can verify it lands on their main drive.
/// </remarks>
public sealed class StorageRandom4kBenchmark : IBenchmark
{
    public string Id => "storage_random4k";
    public string Name => "Storage random 4K read";
    public string Description => "Random 4 KB reads from a 1 GB temp file. Reflects OS cache + driver path latency.";
    public string Unit => "IOPS";
    public bool HigherIsBetter => true;
    public TimeSpan ExpectedDuration => TimeSpan.FromSeconds(5.0);

    private const long FileSize = 1024L * 1024 * 1024; // 1 GB
    private const int BlockSize = 4096;

    public Task<BenchmarkResult> RunAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var tempPath = Path.Combine(Path.GetTempPath(), $"winopt-bench-{Guid.NewGuid():N}.bin");

            try
            {
                CreateTestFile(tempPath, FileSize, cancellationToken);

                using var fs = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                    BlockSize, FileOptions.RandomAccess);
                var buffer = new byte[BlockSize];
                var rng = new Random(unchecked((int)0xC0FFEEU));

                // Warmup
                for (int i = 0; i < 200; i++)
                {
                    long off = (long)(rng.NextDouble() * (FileSize - BlockSize)) & ~(BlockSize - 1L);
                    fs.Position = off;
                    fs.Read(buffer, 0, BlockSize);
                }

                long ops = 0;
                long checksum = 0;
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed.TotalSeconds < 3.0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    long off = (long)(rng.NextDouble() * (FileSize - BlockSize)) & ~(BlockSize - 1L);
                    fs.Position = off;
                    int read = fs.Read(buffer, 0, BlockSize);
                    if (read != BlockSize) continue;
                    ops++;
                    // Touch the buffer so JIT doesn't optimize away the read.
                    checksum ^= buffer[0] | ((long)buffer[BlockSize / 2] << 8) | ((long)buffer[BlockSize - 1] << 16);
                }
                sw.Stop();

                double iops = ops / sw.Elapsed.TotalSeconds;
                return new BenchmarkResult(Id, Name, iops, Unit, HigherIsBetter,
                    sw.Elapsed, DateTimeOffset.Now,
                    $"file={tempPath} ops={ops:N0} checksum=0x{checksum:X}");
            }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                catch { /* best-effort */ }
            }
        }, cancellationToken);
    }

    private static void CreateTestFile(string path, long size, CancellationToken ct)
    {
        using var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            1 << 20, FileOptions.WriteThrough);
        var buf = new byte[1 << 20]; // 1 MB
        new Random(42).NextBytes(buf);
        long written = 0;
        while (written < size)
        {
            ct.ThrowIfCancellationRequested();
            int toWrite = (int)Math.Min(buf.Length, size - written);
            fs.Write(buf, 0, toWrite);
            written += toWrite;
        }
        fs.Flush(flushToDisk: true);
    }
}
