// Differential test for the glibc expf port used by SoftmaxInPlace.
// The reference is built by tests/native/functions/harness.cpp on Linux, where
// expf resolves to glibc's -mfma variant. The harness writes one FNV-1a hash
// per block of 2^20 consecutive float bit patterns over [-104, 89] plus exact
// input/output bits for the special values, so the whole float range that can
// reach exp is covered without storing billions of values.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCUtil;

public sealed partial class GlibcMathTests
{
    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    private readonly ITestOutputHelper output;

    public GlibcMathTests(ITestOutputHelper output) => this.output = output;

    private static int ParseInt(string value) => int.Parse(value, CultureInfo.InvariantCulture);

    private static ulong ParseHash(string value) => ulong.Parse(value, CultureInfo.InvariantCulture);

    private static uint ParseUInt(string value) => uint.Parse(value, CultureInfo.InvariantCulture);

    private static ulong BlockHash(uint start, int count)
    {
        ulong hash = FnvOffset;
        for (int i = 0; i < count; ++i)
        {
            float x = BitConverter.Int32BitsToSingle(unchecked((int)(start + (uint)i)));
            float y = GlibcMath.Expf(x);
            hash ^= unchecked((uint)BitConverter.SingleToInt32Bits(y));
            hash = unchecked(hash * FnvPrime);
        }
        return hash;
    }

    // e_expf.c special cases. Values are glibc 2.39 x86_64 output.
    [Fact]
    public void ExpfSpecialValues()
    {
        Assert.Equal(0x3f800000, Bits(GlibcMath.Expf(0f)));
        Assert.Equal(0x3f800000, Bits(GlibcMath.Expf(-0f)));
        Assert.Equal(0x402df854, Bits(GlibcMath.Expf(1f)));
        Assert.Equal(0x3ebc5ab2, Bits(GlibcMath.Expf(-1f)));
        Assert.Equal(0x7ef882b7, Bits(GlibcMath.Expf(88f)));
        Assert.Equal(0x0041edc4, Bits(GlibcMath.Expf(-88f)));
        Assert.Equal(0x7f7fff84, Bits(GlibcMath.Expf(BitConverter.Int32BitsToSingle(0x42b17217))));
        Assert.Equal(0x7f800000, Bits(GlibcMath.Expf(BitConverter.Int32BitsToSingle(0x42b17218))));
        Assert.Equal(0x00000001, Bits(GlibcMath.Expf(BitConverter.Int32BitsToSingle(unchecked((int)0xc2cff1b4u)))));
        Assert.Equal(0x00000000, Bits(GlibcMath.Expf(BitConverter.Int32BitsToSingle(unchecked((int)0xc2cff1b5u)))));
        Assert.Equal(0x00000000, Bits(GlibcMath.Expf(float.NegativeInfinity)));
        Assert.Equal(0x7f800000, Bits(GlibcMath.Expf(float.PositiveInfinity)));
        // x + x in the C source quiets a signalling NaN and keeps the payload.
        Assert.Equal(0x7fc12345, Bits(GlibcMath.Expf(BitConverter.Int32BitsToSingle(0x7fc12345))));
        Assert.Equal(0x7fc00001, Bits(GlibcMath.Expf(BitConverter.Int32BitsToSingle(0x7f800001))));
        Assert.Equal(unchecked((int)0xffc00000u),
            Bits(GlibcMath.Expf(BitConverter.Int32BitsToSingle(unchecked((int)0xffc00000u)))));
    }

    private static int Bits(float value) => BitConverter.SingleToInt32Bits(value);

    // Exhaustive expf differential over every float in [-104, 89] plus specials.
    [Fact]
    public void NativeExpfDifferential()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_FUNCTIONS_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_FUNCTIONS_EXPECTED is required in CI.");
            output.WriteLine("Native reference is not available.");
            return;
        }
        var starts = new List<uint>();
        var counts = new List<int>();
        var hashes = new List<ulong>();
        var specialInputs = new List<uint>();
        var specialOutputs = new List<uint>();
        using (var reader = new StreamReader(path))
        {
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (fields[0] == "E")
                {
                    starts.Add(ParseUInt(fields[1]));
                    counts.Add(ParseInt(fields[2]));
                    hashes.Add(ParseHash(fields[3]));
                }
                else if (fields[0] == "P")
                {
                    specialInputs.Add(ParseUInt(fields[1]));
                    specialOutputs.Add(ParseUInt(fields[2]));
                }
            }
        }
        Assert.Equal(2138, starts.Count);
        Assert.Equal(23, specialInputs.Count);
        Assert.Equal(2239889410L, TotalCount(counts));

        var mismatches = new string?[starts.Count];
        Parallel.For(0, starts.Count, block =>
        {
            ulong actual = BlockHash(starts[block], counts[block]);
            if (actual != hashes[block])
            {
                mismatches[block] = "block starting at 0x" + starts[block].ToString("x8", CultureInfo.InvariantCulture)
                    + " (" + counts[block] + " values): expected hash " + hashes[block] + ", got " + actual + ".";
            }
        });
        var failures = new List<string>();
        for (int i = 0; i < mismatches.Length; ++i)
        {
            if (mismatches[i] != null)
            {
                failures.Add(mismatches[i]!);
            }
        }
        Assert.True(failures.Count == 0, "expf differs in " + failures.Count + " blocks:\n" + string.Join("\n", failures));

        for (int i = 0; i < specialInputs.Count; ++i)
        {
            uint input = specialInputs[i];
            float x = BitConverter.Int32BitsToSingle(unchecked((int)input));
            uint actual = unchecked((uint)Bits(GlibcMath.Expf(x)));
            Assert.True(actual == specialOutputs[i],
                "expf(0x" + input.ToString("x8", CultureInfo.InvariantCulture) + ") expected 0x"
                + specialOutputs[i].ToString("x8", CultureInfo.InvariantCulture) + ", got 0x"
                + actual.ToString("x8", CultureInfo.InvariantCulture) + ".");
        }
        output.WriteLine("Compared every float bit pattern in [-104, 89] (" + TotalCount(counts)
            + " values) through " + starts.Count + " block hashes and " + specialInputs.Count + " special values.");
    }

    private static long TotalCount(List<int> counts)
    {
        long total = 0;
        foreach (int count in counts)
        {
            total += count;
        }
        return total;
    }
}
