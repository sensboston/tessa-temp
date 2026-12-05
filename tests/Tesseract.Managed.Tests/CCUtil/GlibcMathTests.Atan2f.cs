using System;
using System.Globalization;
using System.IO;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public sealed partial class GlibcMathTests
{
    // geometry/atan2f.cpp: one million pairs compared with glibc 2.39 atan2f.
    [Fact]
    public void Atan2fDenseReference()
    {
        string? geometry = Environment.GetEnvironmentVariable("TESS_GEOMETRY_EXPECTED");
        if (string.IsNullOrEmpty(geometry))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_GEOMETRY_EXPECTED must be set in CI.");
            return;
        }
        string path = Path.Combine(Path.GetDirectoryName(geometry)!, "geometry-atan2f-expected.txt");
        using StreamReader reader = File.OpenText(path);
        uint state = 0x91e10da5;
        uint Next()
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return state;
        }
        uint[] specials = { 0, 0x80000000u, 0x7f800000u, 0xff800000u, 0x3f800000u, 0xbf800000u, 1u, 0x80000001u };
        for (int i = 0; i < 1000000; ++i)
        {
            uint a = Next();
            uint b = Next();
            float y;
            float x;
            if (i < 64)
            {
                y = BitConverter.Int32BitsToSingle(unchecked((int)specials[i / 8]));
                x = BitConverter.Int32BitsToSingle(unchecked((int)specials[i % 8]));
            }
            else if (i < 250000)
            {
                y = unchecked((short)(a >> 16));
                x = unchecked((short)(b >> 16));
            }
            else
            {
                y = BitConverter.Int32BitsToSingle(unchecked((int)((a & 0x807fffffu) | (((a >> 24) % 255u) << 23))));
                x = i < 500000 ? 1.0f : BitConverter.Int32BitsToSingle(unchecked((int)((b & 0x807fffffu) | (((b >> 24) % 255u) << 23))));
            }
            string? line = reader.ReadLine();
            Assert.NotNull(line);
            uint expected = uint.Parse(line, CultureInfo.InvariantCulture);
            uint actual = unchecked((uint)BitConverter.SingleToInt32Bits(GlibcMath.Atan2f(y, x)));
            Assert.True(expected == actual, $"atan2f case {i}: y={a:x8}, x={b:x8}, expected={expected:x8}, actual={actual:x8}");
        }
        Assert.Null(reader.ReadLine());
    }
}
