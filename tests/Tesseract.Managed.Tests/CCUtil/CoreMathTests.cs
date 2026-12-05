// Tests of CoreMath.Sin, Cos, Atan2 and Tan (ports of CORE-MATH, correctly rounded).
//
// The differential test compares bit for bit with the real CORE-MATH C sources built by
// tests/native/coremath/harness.c in the CI reference job. The harness writes one FNV-1a hash
// per block of 256 inputs for sets of inputs generated from a seed; the generator below is
// the same as in harness.c. See docs/GLIBC_MATH.md.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCUtil;

public sealed class CoreMathTests
{
    private const int Block = 256;
    private const ulong Seed = 0x5EED0C0DE2026UL;
    private const ulong FnvOffset = 0xcbf29ce484222325UL;
    private const ulong FnvPrime = 0x100000001b3UL;
    private const double Pi = 3.141592653589793;

    private readonly ITestOutputHelper output;

    public CoreMathTests(ITestOutputHelper output) => this.output = output;

    // ---- generator, mirrored from tests/native/coremath/harness.c ----

    private static ulong SplitMix64(ulong x)
    {
        unchecked
        {
            x += 0x9e3779b97f4a7c15UL;
            ulong z = x;
            z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL;
            z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL;
            return z ^ (z >> 31);
        }
    }

    private static ulong Rnd(ulong salt, ulong i, ulong k)
    {
        unchecked
        {
            return SplitMix64(Seed + salt * 0x2545f4914f6cdd1dUL + i * 0xd1b54a32d192ed03UL +
                              k * 0x8cb92ba72f3d8dd7UL);
        }
    }

    private static double FromBits(ulong b) => BitConverter.Int64BitsToDouble(unchecked((long)b));

    private static ulong ToBits(double d) => unchecked((ulong)BitConverter.DoubleToInt64Bits(d));

    private static double Uniform(ulong r, double lo, double hi) =>
        lo + (double)(r >> 11) * 1.1102230246251565e-16 * (hi - lo);

    private static double Sized(ulong rs, ulong rm, ulong bLo, ulong bHi)
    {
        ulong b = bLo + (rs & 0x7fffffffffffffffUL) % (bHi - bLo + 1);
        return FromBits(((rs >> 63) << 63) | (b << 52) | (rm & 0xfffffffffffffUL));
    }

    private sealed record SetInfo(string Name, ulong Salt, ulong Count);

    private static readonly SetInfo[] SinSets =
    {
        new("bits", 1, 2000000), new("wide4pi", 2, 2000000), new("halfpi", 3, 1000000),
        new("expsweep", 4, 1000000), new("special", 5, 0),
    };

    private static readonly SetInfo[] TanSets =
    {
        new("bits", 21, 2000000), new("wide4pi", 22, 1000000), new("halfpi", 23, 1000000),
        new("small", 24, 1000000), new("expsweep", 25, 1000000), new("special", 26, 0),
    };

    private static readonly SetInfo[] Atan2Sets =
    {
        new("bits", 11, 2000000), new("coord", 12, 1000000), new("variance", 13, 1000000),
        new("llsq", 14, 1000000), new("ratio", 15, 500000), new("extreme", 16, 500000),
        new("special", 17, 0),
    };

    private static double Gen1(SetInfo s, ulong i, ulong[] special)
    {
        ulong r = Rnd(s.Salt, i, 0);
        switch (s.Salt)
        {
            case 1: return FromBits(r);
            case 2: return Uniform(r, -4.0 * Pi, 4.0 * Pi);
            case 3: return Uniform(r, -Pi / 2.0, Pi / 2.0);
            case 4: return Sized(r, Rnd(s.Salt, i, 1), 1023 - 40, 1023 + 45);
            case 5: return FromBits(special[i]);
            case 21: return FromBits(r);
            case 22: return Uniform(r, -4.0 * Pi, 4.0 * Pi);
            case 23: return Uniform(r, -Pi / 2.0, Pi / 2.0);
            case 24: return Uniform(r, -0.2, 0.2);
            case 25: return Sized(r, Rnd(s.Salt, i, 1), 1023 - 40, 1023 + 45);
            case 26: return FromBits(special[i]);
        }
        throw new InvalidOperationException();
    }

    private static void LlsqPair(ulong salt, ulong i, out double y, out double x)
    {
        ulong n = 2 + Rnd(salt, i, 0) % 39;
        var llsq = new LLSQ();
        for (ulong j = 0; j < n; ++j)
        {
            ulong r = Rnd(salt, i, 1 + j);
            double px = (double)(int)(r % 4000);
            double py = (double)(int)((r >> 32) % 4000);
            llsq.add(px, py);
        }
        y = 2.0 * llsq.covariance();
        x = llsq.x_variance() - llsq.y_variance();
    }

    private static void Gen2(SetInfo s, ulong i, ulong[] special, out double y, out double x)
    {
        ulong r0 = Rnd(s.Salt, i, 0), r1 = Rnd(s.Salt, i, 1), r2 = Rnd(s.Salt, i, 2);
        ulong r3 = Rnd(s.Salt, i, 3);
        switch (s.Salt)
        {
            case 11:
                y = FromBits(r0);
                x = FromBits(r1);
                return;
            case 12:
                y = (double)((int)(r0 % 8192) - 4096);
                x = (double)((int)(r1 % 8192) - 4096);
                return;
            case 13:
                y = Sized(r0, r2, 1023 - 10, 1023 + 33);
                x = Sized(r1, r3, 1023 - 10, 1023 + 33);
                return;
            case 14:
                LlsqPair(s.Salt, i, out y, out x);
                return;
            case 15:
            {
                int e = -60 + (int)(r0 % 121);
                int d = -70 + (int)(r1 % 141);
                y = Sized(r2, r3, (ulong)(1023 + e), (ulong)(1023 + e));
                x = Sized(Rnd(s.Salt, i, 4), Rnd(s.Salt, i, 5), (ulong)(1023 + e + d), (ulong)(1023 + e + d));
                return;
            }
            case 16:
                y = Sized(r0, r2, 0, 2046);
                x = Sized(r1, r3, 0, 2046);
                return;
            case 17:
                y = FromBits(special[i / (ulong)special.Length]);
                x = FromBits(special[i % (ulong)special.Length]);
                return;
        }
        throw new InvalidOperationException();
    }

    // NaN results are hashed as one canonical NaN, as in the harness.
    private static ulong Canon(double d) => double.IsNaN(d) ? 0x7ff8000000000000UL : ToBits(d);

    // ---- reference file ----

    private sealed class Reference
    {
        public string Version = "";
        public List<ulong> Special = new();
        public Dictionary<(string func, string set), List<ulong>> Hashes = new();
        public Dictionary<(string func, string set), ulong> Counts = new();
        public List<(string func, ulong input, ulong output)> SinCosSpecial = new();
        public List<string> GlibcLines = new();
    }

    private static Reference? LoadReference(ITestOutputHelper output)
    {
        string? path = Environment.GetEnvironmentVariable("TESS_COREMATH_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_COREMATH_EXPECTED is required in CI.");
            output.WriteLine("CORE-MATH native reference is not available.");
            return null;
        }
        Assert.True(File.Exists(path), "Missing CORE-MATH native reference: " + path);
        var r = new Reference();
        foreach (string line in File.ReadLines(path))
        {
            string[] f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (f[0])
            {
                case "V":
                    r.Version = line;
                    break;
                case "P":
                    r.Special.Add(ulong.Parse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    break;
                case "H":
                {
                    var key = (f[1], f[2]);
                    if (!r.Hashes.TryGetValue(key, out var list))
                    {
                        r.Hashes[key] = list = new List<ulong>();
                    }
                    Assert.Equal(list.Count, int.Parse(f[3], CultureInfo.InvariantCulture));
                    list.Add(ulong.Parse(f[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    break;
                }
                case "N":
                    r.Counts[(f[1], f[2])] = ulong.Parse(f[3], CultureInfo.InvariantCulture);
                    break;
                case "X":
                    r.SinCosSpecial.Add((f[1], ulong.Parse(f[2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                        ulong.Parse(f[3], NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                    break;
                case "G":
                    r.GlibcLines.Add(line);
                    break;
            }
        }
        Assert.NotEmpty(r.Special);
        return r;
    }

    private void RunFunction(string func, SetInfo[] sets)
    {
        Reference? reference = LoadReference(output);
        if (reference == null)
        {
            return;
        }
        output.WriteLine(reference.Version);
        ulong[] special = reference.Special.ToArray();
        ulong total = 0;
        foreach (SetInfo set in sets)
        {
            ulong count = (set.Salt == 5 || set.Salt == 26) ? (ulong)special.Length
                : set.Salt == 17 ? (ulong)special.Length * (ulong)special.Length : set.Count;
            Assert.True(reference.Counts.TryGetValue((func, set.Name), out ulong refCount), "no reference for " + func + " " + set.Name);
            Assert.Equal(count, refCount);
            List<ulong> expected = reference.Hashes[(func, set.Name)];
            int blocks = (int)((count + Block - 1) / Block);
            Assert.Equal(blocks, expected.Count);
            var bad = new ConcurrentBag<int>();
            Parallel.For(0, blocks, b =>
            {
                ulong h = FnvOffset;
                ulong end = Math.Min(count, (ulong)(b + 1) * Block);
                for (ulong i = (ulong)b * Block; i < end; ++i)
                {
                    h = unchecked((h ^ Canon(Evaluate(func, set, i, special, out _, out _))) * FnvPrime);
                }
                if (h != expected[b])
                {
                    bad.Add(b);
                }
            });
            total += count;
            if (!bad.IsEmpty)
            {
                int first = bad.Min();
                var sb = new StringBuilder();
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0} set {1}: {2} of {3} blocks differ, first block {4} (inputs {5}..{6}).",
                    func, set.Name, bad.Count, blocks, first, first * Block, first * Block + Block - 1));
                sb.AppendLine("Reference values of the block: tests/native/coremath/harness --dump " + func + " " + set.Name + " " + first);
                for (ulong i = (ulong)first * Block; i < (ulong)first * Block + 8 && i < count; ++i)
                {
                    double r = Evaluate(func, set, i, special, out double a, out double b2);
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0} {1:x16} {2:x16} -> {3:x16}",
                        i, ToBits(a), func == "atan2" ? ToBits(b2) : 0UL, Canon(r)));
                }
                Assert.Fail(sb.ToString());
            }
            output.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} {1}: {2} inputs identical", func, set.Name, count));
        }
        output.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0}: {1} inputs in total", func, total));
        foreach (string g in reference.GlibcLines.Where(g => g.StartsWith("G " + func + " ", StringComparison.Ordinal)))
        {
            output.WriteLine(g);
        }
    }

    // Evaluate input i of a set; a and b receive the arguments (b only for atan2: a = y, b = x).
    private static double Evaluate(string func, SetInfo set, ulong i, ulong[] special, out double a, out double b)
    {
        if (func == "atan2")
        {
            Gen2(set, i, special, out a, out b);
            return CoreMath.Atan2(a, b);
        }
        a = Gen1(set, i, special);
        b = 0;
        return func == "sin" ? CoreMath.Sin(a) : func == "cos" ? CoreMath.Cos(a) : CoreMath.Tan(a);
    }

    [Fact]
    public void SinMatchesCoreMath() => RunFunction("sin", SinSets);

    [Fact]
    public void CosMatchesCoreMath() => RunFunction("cos", SinSets);

    [Fact]
    public void Atan2MatchesCoreMath() => RunFunction("atan2", Atan2Sets);

    [Fact]
    public void TanMatchesCoreMath() => RunFunction("tan", TanSets);

    // The explicit special-value results of the reference, with the input in the message.
    [Fact]
    public void SinCosSpecialValuesMatchCoreMath()
    {
        Reference? reference = LoadReference(output);
        if (reference == null)
        {
            return;
        }
        Assert.NotEmpty(reference.SinCosSpecial);
        foreach (var (func, input, expected) in reference.SinCosSpecial)
        {
            double x = FromBits(input);
            ulong actual = Canon(func == "sin" ? CoreMath.Sin(x) : func == "cos" ? CoreMath.Cos(x) : CoreMath.Tan(x));
            Assert.True(expected == actual,
                string.Format(CultureInfo.InvariantCulture, "{0}({1:x16}): expected {2:x16}, got {3:x16}", func, input, expected, actual));
        }
    }

    // ---- tests that need no reference ----

    private static ulong B(double d) => ToBits(d);

    [Fact]
    public void KnownValues()
    {
        Assert.Equal(0x3FEAED548F090CEEUL, B(CoreMath.Sin(1.0)));
        Assert.Equal(0x3FE14A280FB5068CUL, B(CoreMath.Cos(1.0)));
        Assert.Equal(0x3FF8EB245CBEE3A6UL, B(CoreMath.Tan(1.0)));
        Assert.Equal(0xBFF8EB245CBEE3A6UL, B(CoreMath.Tan(-1.0)));
        Assert.Equal(0x3FE921FB54442D18UL, B(CoreMath.Atan2(1.0, 1.0)));
        Assert.Equal(0x400921FB54442D18UL, B(CoreMath.Atan2(0.0, -1.0)));
        Assert.Equal(0xC00921FB54442D18UL, B(CoreMath.Atan2(-0.0, -1.0)));
        Assert.Equal(0x3FF921FB54442D18UL, B(CoreMath.Atan2(1.0, 0.0)));
        Assert.Equal(0x0000000000000000UL, B(CoreMath.Atan2(0.0, 1.0)));
        Assert.Equal(0x8000000000000000UL, B(CoreMath.Atan2(-0.0, 1.0)));
        Assert.Equal(0x3FE921FB54442D18UL, B(CoreMath.Atan2(double.PositiveInfinity, double.PositiveInfinity)));
    }

    [Fact]
    public void SignedZerosAndNaN()
    {
        Assert.Equal(0x0000000000000000UL, B(CoreMath.Sin(0.0)));
        Assert.Equal(0x8000000000000000UL, B(CoreMath.Sin(-0.0)));
        Assert.Equal(0x3FF0000000000000UL, B(CoreMath.Cos(0.0)));
        Assert.Equal(0x3FF0000000000000UL, B(CoreMath.Cos(-0.0)));
        Assert.Equal(0x0000000000000000UL, B(CoreMath.Tan(0.0)));
        Assert.Equal(0x8000000000000000UL, B(CoreMath.Tan(-0.0)));
        Assert.True(double.IsNaN(CoreMath.Tan(double.PositiveInfinity)));
        Assert.True(double.IsNaN(CoreMath.Tan(double.NegativeInfinity)));
        Assert.True(double.IsNaN(CoreMath.Tan(double.NaN)));
        Assert.Equal(0x7FF8000000000000UL, B(CoreMath.Sin(double.PositiveInfinity)));
        Assert.Equal(0x7FF8000000000000UL, B(CoreMath.Sin(double.NaN)) & 0x7FFFFFFFFFFFFFFFUL);
        // cos keeps the sign and payload of a NaN and sets the quiet bit.
        Assert.Equal(0x7FF8000000000123UL, B(CoreMath.Cos(FromBits(0x7FF0000000000123UL))));
        Assert.Equal(0xFFF8000000000000UL, B(CoreMath.Cos(double.NegativeInfinity)));
        Assert.True(double.IsNaN(CoreMath.Atan2(double.NaN, 1.0)));
        Assert.True(double.IsNaN(CoreMath.Atan2(1.0, double.NaN)));
    }

    // CORE-MATH atan2 calls exit(1) for this input (its result lies within 2^-152 ulp of a
    // rounding boundary). The exact value, from 100-digit arithmetic with the series
    // t - t^3/3 + t^5/5 - t^7/7 on the exact quotient, is slightly above the midpoint of
    // 0x1.7ffffffffffffp-51 and its lower neighbour, so the correctly rounded result is
    // 0x1.7ffffffffffffp-51 (bits 0x3cc7ffffffffffff).
    [Fact]
    public void Atan2HardCaseBeyondCoreMathPrecision()
    {
        double y = FromBits(0x3CC8000000000003UL); // 0x1.8000000000003p-51
        double x = FromBits(0x3FF0000000000003UL); // 0x1.0000000000003p+0
        Assert.Equal(0x3CC7FFFFFFFFFFFFUL, B(CoreMath.Atan2(y, x)));
        Assert.Equal(0x3CC7FFFFFFFFFFFFUL, B(CoreMath.Atan2Exact(y, x)));
        Assert.Equal(0xBCC7FFFFFFFFFFFFUL, B(CoreMath.Atan2(-y, x)));
        // The same quotient in another scale and quadrant: still a hard case or a plain one,
        // but never an exception.
        Assert.Equal(B(CoreMath.Atan2Exact(y * 4, x * 4)), B(CoreMath.Atan2(y * 4, x * 4)));
        Assert.Equal(B(CoreMath.Atan2Exact(y, -x)), B(CoreMath.Atan2(y, -x)));
    }

    // The exact fallback must agree with the CORE-MATH port wherever the latter is defined.
    [Fact]
    public void Atan2ExactAgreesWithCoreMath()
    {
        var sets = Atan2Sets.Where(s => s.Salt != 17).ToArray();
        var special = Array.Empty<ulong>();
        int checkedCount = 0;
        foreach (SetInfo set in sets)
        {
            for (ulong i = 0; i < 5000; ++i)
            {
                Gen2(set, i, special, out double y, out double x);
                if (!double.IsFinite(y) || !double.IsFinite(x) || y == 0 || x == 0)
                {
                    continue;
                }
                ulong expected = B(CoreMath.Atan2(y, x));
                ulong actual = B(CoreMath.Atan2Exact(y, x));
                Assert.True(expected == actual, string.Format(CultureInfo.InvariantCulture,
                    "atan2({0:x16}, {1:x16}): fast {2:x16}, exact {3:x16}", B(y), B(x), expected, actual));
                ++checkedCount;
            }
        }
        Assert.True(checkedCount > 20000);
    }

    // Sanity against the platform: a correctly rounded value never differs from a good libm by
    // more than 1 ulp, so a gross error in a port shows here even without the native reference.
    [Fact]
    public void CloseToPlatformMath()
    {
        const int n = 200000;
        for (ulong i = 0; i < n; ++i)
        {
            double x = Uniform(Rnd(99, i, 0), -100.0, 100.0);
            Assert.True(Ulps(CoreMath.Sin(x), Math.Sin(x)) <= 1, "sin " + x.ToString("R", CultureInfo.InvariantCulture));
            Assert.True(Ulps(CoreMath.Cos(x), Math.Cos(x)) <= 1, "cos " + x.ToString("R", CultureInfo.InvariantCulture));
            // The tan of the macOS libm is less accurate than 1 ulp (it is not the reference here: the bit
            // for bit comparison with CORE-MATH is TanMatchesCoreMath); a gross error is far above 4 ulps.
            Assert.True(Ulps(CoreMath.Tan(x), Math.Tan(x)) <= 4, "tan " +x.ToString("R", CultureInfo.InvariantCulture));
            double y = Uniform(Rnd(99, i, 1), -1000.0, 1000.0);
            double z = Uniform(Rnd(99, i, 2), -1000.0, 1000.0);
            Assert.True(Ulps(CoreMath.Atan2(y, z), Math.Atan2(y, z)) <= 1,
                "atan2 " + y.ToString("R", CultureInfo.InvariantCulture) + " " + z.ToString("R", CultureInfo.InvariantCulture));
        }
    }

    private static long Ulps(double a, double b)
    {
        static long Ordered(double d)
        {
            long bits = BitConverter.DoubleToInt64Bits(d);
            return bits < 0 ? -(bits & long.MaxValue) : bits;
        }
        return Math.Abs(Ordered(a) - Ordered(b));
    }
}
