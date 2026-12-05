// Exhaustive differential for logf used by NetworkIO::ProbToCertainty.
// Real glibc FMA/SSE2 results are hashed by tests/native/logf/harness.cpp.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public sealed partial class GlibcMathTests
{
    private const uint LogfBlockSize = 1u << 20;
    private const uint LogfLast = 0x40000000u;

    // logf/harness.cpp: float output bits, preserving NaN payloads and signed zero.
    private static uint LogfBits(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));

    // logf/harness.cpp: float input bits.
    private static float LogfInput(uint value) => BitConverter.Int32BitsToSingle(unchecked((int)value));

    // logf/harness.cpp: Exhaustive, FNV-1a word hashing as in the expf reference.
    private static (ulong fma, ulong sse2) LogfBlockHashes(uint start, int count)
    {
        ulong fma = FnvOffset;
        ulong sse2 = FnvOffset;
        for (uint i = 0; i < count; ++i)
        {
            float x = LogfInput(start + i);
            fma = unchecked((fma ^ LogfBits(GlibcMath.Logf(x))) * FnvPrime);
            sse2 = unchecked((sse2 ^ LogfBits(LogfSse2Reference.Evaluate(x))) * FnvPrime);
        }
        return (fma, sse2);
    }

    // e_logf.c: reconstruct native FMA bits from the exhaustively checked SSE2
    // formula and the complete native FMA/SSE2 difference list. Only diagnostics
    // use this; pass/fail always compares real native hashes above.
    private static uint ExpectedLogf(uint input, IReadOnlyDictionary<uint, uint> corrections)
    {
        return corrections.TryGetValue(input, out uint expected)
            ? expected : LogfBits(LogfSse2Reference.Evaluate(LogfInput(input)));
    }

    // logf/harness.cpp: validate reconstructed diagnostic values against the
    // real native FMA block hash before using them to name a failing input.
    private static ulong ExpectedLogfHash(uint start, int count, IReadOnlyDictionary<uint, uint> corrections)
    {
        ulong hash = FnvOffset;
        for (uint i = 0; i < count; ++i)
        {
            hash = unchecked((hash ^ ExpectedLogf(start + i, corrections)) * FnvPrime);
        }
        return hash;
    }

    // logf/harness.cpp: find the first mismatching input, not merely the block.
    private static (uint input, uint expected, uint actual)? FirstLogfDifference(uint start, int count,
        IReadOnlyDictionary<uint, uint> corrections, Func<float, float> actual)
    {
        for (uint i = 0; i < count; ++i)
        {
            uint input = start + i;
            uint expected_bits = ExpectedLogf(input, corrections);
            uint actual_bits = LogfBits(actual(LogfInput(input)));
            if (expected_bits != actual_bits)
            {
                return (input, expected_bits, actual_bits);
            }
        }
        return null;
    }

    // e_logf.c: diagnostic regression, simulating two one-bit implementation
    // errors. The first input must be reported, including a native correction.
    [Fact]
    public void LogfMismatchDiagnosticFindsFirstValue()
    {
        const uint start = 0x3f000000u;
        var corrections = new Dictionary<uint, uint>
        {
            [start + 1] = LogfBits(LogfSse2Reference.Evaluate(LogfInput(start + 1))) ^ 1u,
        };
        float Broken(float x)
        {
            uint input = LogfBits(x);
            uint expected = ExpectedLogf(input, corrections);
            return LogfInput(input == start + 1 || input == start + 5 ? expected ^ 1u : expected);
        }
        var difference = FirstLogfDifference(start, 8, corrections, Broken);
        Assert.True(difference.HasValue);
        Assert.Equal(start + 1, difference.Value.input);
        Assert.Equal(corrections[start + 1], difference.Value.expected);
        Assert.Equal(difference.Value.expected ^ 1u, difference.Value.actual);
        Assert.Null(FirstLogfDifference(start + 2, 2, corrections, LogfSse2Reference.Evaluate));
    }

    // e_logf.c: all 1,073,741,825 nonnegative float patterns from +0 through 2.
    // Includes all [FLT_MIN,2], every positive subnormal and (expf(-20),1].
    [Fact]
    public void NativeLogfDifferential()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_LOGF_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_LOGF_EXPECTED is required in CI.");
            output.WriteLine("Native logf reference is not available.");
            return;
        }
        Assert.True(File.Exists(path), "Missing exhaustive native logf reference.");
        var starts = new List<uint>();
        var counts = new List<int>();
        var fmaHashes = new List<ulong>();
        var sse2Hashes = new List<ulong>();
        var corrections = new Dictionary<uint, uint>();
        var specialInputs = new List<uint>();
        var specialFma = new List<uint>();
        var specialSse2 = new List<uint>();
        bool header = false;
        bool variants = false;
        bool ended = false;
        uint min_prob = 0;
        long difference_count = -1;
        long recognition_differences = -1;
        foreach (string line in File.ReadLines(path))
        {
            Assert.False(ended, "Unexpected data after the logf reference footer.");
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (fields[0])
            {
                case "LOGF":
                    Assert.False(header);
                    Assert.Equal(new[] { "LOGF", "1", "0", "1073741824", "1048576" }, fields);
                    header = true;
                    break;
                case "VARIANTS":
                    Assert.False(variants);
                    Assert.Equal(4, fields.Length);
                    Assert.NotEqual(0UL, ParseHash(fields[1]));
                    Assert.Equal(ParseHash(fields[1]), ParseHash(fields[2]));
                    Assert.NotEqual(ParseHash(fields[2]), ParseHash(fields[3]));
                    variants = true;
                    break;
                case "MINPROB":
                    Assert.Equal(0u, min_prob);
                    min_prob = ParseUInt(fields[1]);
                    Assert.Equal(LogfBits(GlibcMath.Expf(-20f)), min_prob);
                    break;
                case "B":
                    Assert.Equal(5, fields.Length);
                    starts.Add(ParseUInt(fields[1]));
                    counts.Add(ParseInt(fields[2]));
                    fmaHashes.Add(ParseHash(fields[3]));
                    sse2Hashes.Add(ParseHash(fields[4]));
                    break;
                case "D":
                {
                    Assert.Equal(4, fields.Length);
                    uint input = ParseUInt(fields[1]);
                    uint fma = ParseUInt(fields[2]);
                    uint sse2 = ParseUInt(fields[3]);
                    Assert.InRange(input, 0u, LogfLast);
                    Assert.NotEqual(fma, sse2);
                    Assert.Equal(sse2, LogfBits(LogfSse2Reference.Evaluate(LogfInput(input))));
                    Assert.True(corrections.TryAdd(input, fma), "Duplicate native logf difference.");
                    break;
                }
                case "P":
                    Assert.Equal(4, fields.Length);
                    specialInputs.Add(ParseUInt(fields[1]));
                    specialFma.Add(ParseUInt(fields[2]));
                    specialSse2.Add(ParseUInt(fields[3]));
                    break;
                case "END":
                    Assert.Equal(6, fields.Length);
                    Assert.Equal(1025u, ParseUInt(fields[1]));
                    Assert.Equal(1073741825UL, ParseHash(fields[2]));
                    difference_count = (long)ParseHash(fields[3]);
                    recognition_differences = (long)ParseHash(fields[4]);
                    Assert.Equal(33u, ParseUInt(fields[5]));
                    ended = true;
                    break;
                default:
                    Assert.Fail("Unknown logf reference record: " + fields[0]);
                    break;
            }
        }
        Assert.True(header && variants && ended && min_prob != 0, "Truncated native logf reference.");
        Assert.Equal(1025, starts.Count);
        Assert.Equal(1073741825L, TotalCount(counts));
        Assert.Equal(difference_count, corrections.Count);
        long recognition_count = 0;
        foreach (uint input in corrections.Keys)
        {
            if (input > min_prob && input <= 0x3f800000u)
            {
                ++recognition_count;
            }
        }
        Assert.Equal(recognition_differences, recognition_count);
        uint next = 0;
        for (int block = 0; block < starts.Count; ++block)
        {
            Assert.Equal(next, starts[block]);
            Assert.Equal((int)Math.Min(LogfBlockSize, LogfLast - next + 1), counts[block]);
            next += (uint)counts[block];
        }
        Assert.Equal(LogfLast + 1, next);
        var mismatches = new string?[starts.Count];
        Parallel.For(0, starts.Count, block =>
        {
            var hashes = LogfBlockHashes(starts[block], counts[block]);
            if (hashes.sse2 != sse2Hashes[block])
            {
                mismatches[block] = $"SSE2 diagnostic formula hash differs in block 0x{starts[block]:x8}: "
                    + $"expected {sse2Hashes[block]}, got {hashes.sse2}.";
            }
            else if (hashes.fma != fmaHashes[block])
            {
                // Hashes cannot reveal a single value. Check the independent
                // reconstruction against native before reporting exact bits.
                ulong expected_hash = ExpectedLogfHash(starts[block], counts[block], corrections);
                Assert.Equal(fmaHashes[block], expected_hash);
                var first = FirstLogfDifference(starts[block], counts[block], corrections, GlibcMath.Logf);
                Assert.True(first.HasValue, "Hash differs but no input mismatch was found.");
                mismatches[block] = $"logf block 0x{starts[block]:x8}: first input 0x{first.Value.input:x8}, "
                    + $"expected 0x{first.Value.expected:x8}, got 0x{first.Value.actual:x8}; "
                    + $"native hash {fmaHashes[block]}, managed hash {hashes.fma}.";
            }
        });
        var failures = new List<string>();
        foreach (string? mismatch in mismatches)
        {
            if (mismatch != null)
            {
                failures.Add(mismatch);
            }
        }
        Assert.True(failures.Count == 0, "logf differs in " + failures.Count + " blocks:\n" + string.Join("\n", failures));
        uint[] expected_specials =
        {
            0x00000000u, 0x80000000u, 0x00000001u, 0x00000002u, 0x007fffffu,
            0x00800000u, 0x00800001u, 0x80000001u, 0x807fffffu, 0x80800000u,
            0x3f000000u, 0x3f7fffffu, 0x3f800000u, 0x3f800001u, 0x40000000u,
            0xbf000000u, 0xbf800000u, 0xc0000000u, 0x7f7fffffu, 0xff7fffffu,
            0x7f800000u, 0xff800000u, 0x7fc00000u, 0xffc00000u, 0x7fc12345u,
            0xffc12345u, 0x7f800001u, 0xff800001u, 0x7fffffffu, 0xffffffffu,
            min_prob - 1, min_prob, min_prob + 1,
        };
        Assert.Equal(expected_specials, specialInputs);
        for (int i = 0; i < specialInputs.Count; ++i)
        {
            uint input = specialInputs[i];
            uint actual = LogfBits(GlibcMath.Logf(LogfInput(input)));
            Assert.True(specialFma[i] == actual,
                $"logf special input 0x{input:x8}: expected 0x{specialFma[i]:x8}, got 0x{actual:x8}.");
            Assert.Equal(specialSse2[i], LogfBits(LogfSse2Reference.Evaluate(LogfInput(input))));
        }
        output.WriteLine($"Compared {TotalCount(counts)} logf input patterns (+0 through 2, including all positive subnormals) "
            + $"in {starts.Count} blocks and {specialInputs.Count} specials. "
            + $"Actual native FMA/SSE2 differences: {difference_count}, including {recognition_differences} in (kMinProb,1].");
    }
}
