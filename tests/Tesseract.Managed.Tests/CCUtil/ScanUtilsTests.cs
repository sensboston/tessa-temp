// Port of upstream unittest/scanutils_test.cc plus edge-case coverage for
// ccutil/scanutils.cpp (UNLV zone format, %i/%o/%x/%u/%n, float/double pow10
// bit exactness, %c/%s/%[...] widths, and EOF/error return codes).
using System;
using System.IO;
using System.Text;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public sealed class ScanUtilsTests
{
    // Exact contents of tesseract-ocr/test/testdata/scanftest.txt.
    private const string ScanfTestFile =
        "42.5 17 0.001000 -0.001000\n" +
        "0 1 123 -123 0x100\n" +
        "abcdefghijklmnopqrstuvwxyz\n" +
        "abcdefghijklmnopqrstuvwxyz\n" +
        "MF 25 6.25e-2 0.5e5 -1e+4\n" +
        "42 MF 25 6.25e-2 0.5\n" +
        "24\n";

    // scanutils_test.cc: TEST_F(ScanutilsTest, DoesScanf).
    [Fact]
    public void DoesScanfMatchesUpstreamTest()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ScanfTestFile));
        var fp = new ScanInput(stream);

        var f0 = ScanArg.Single();
        var f1 = ScanArg.Single();
        var f2 = ScanArg.Single();
        var f3 = ScanArg.Single();
        int r = ScanUtils.Tfscanf(fp, "%f %f %f %f", f0, f1, f2, f3);
        Assert.Equal(4, r);
        Assert.Equal(42.5f, f0.Value);
        Assert.Equal(17f, f1.Value);
        Assert.Equal(0.001f, f2.Value);
        Assert.Equal(-0.001f, f3.Value);

        var i0 = ScanArg.Int32();
        var i1 = ScanArg.Int32();
        var i2 = ScanArg.Int32();
        var i3 = ScanArg.Int32();
        var i4 = ScanArg.Int32();
        r = ScanUtils.Tfscanf(fp, "%d %d %d %d %i", i0, i1, i2, i3, i4);
        Assert.Equal(5, r);
        Assert.Equal(0, i0.Value);
        Assert.Equal(1, i1.Value);
        Assert.Equal(123, i2.Value);
        Assert.Equal(-123, i3.Value);
        Assert.Equal(0x100, i4.Value);

        var s = ScanArg.String();
        r = ScanUtils.Tfscanf(fp, "%1023s", s);
        Assert.Equal(1, r);
        Assert.Equal("abcdefghijklmnopqrstuvwxyz", s.Value);
        Assert.Equal(26, s.Value.Length);

        r = ScanUtils.Tfscanf(fp, "%20s", s);
        Assert.Equal(1, r);
        Assert.Equal("abcdefghijklmnopqrst", s.Value);
        Assert.Equal(20, s.Value.Length);

        // Read the rest of the alphabet.
        r = ScanUtils.Tfscanf(fp, "%1023s", s);
        Assert.Equal(1, r);
        Assert.Equal("uvwxyz", s.Value);
        Assert.Equal(6, s.Value.Length);

        r = ScanUtils.Tfscanf(fp, "%1023s", s);
        Assert.Equal(1, r);
        Assert.Equal("MF", s.Value);
        Assert.Equal(2, s.Value.Length);

        r = ScanUtils.Tfscanf(fp, "%f %f %f %f", f0, f1, f2, f3);
        Assert.Equal(4, r);
        Assert.Equal(25f, f0.Value);
        Assert.Equal(6.25e-2f, f1.Value);
        Assert.Equal(0.5e5f, f2.Value);
        Assert.Equal(-1e+4f, f3.Value);

        // Field suppression (*).
        r = ScanUtils.Tfscanf(fp, "%d %*s %*d %*f %*f", i0);
        Assert.Equal(1, r);
        Assert.Equal(42, i0.Value);

        // Next value and no phantoms at EOF.
        var trailingStr = ScanArg.String("unchanged");
        r = ScanUtils.Tfscanf(fp, "%d %1023s", i0, trailingStr);
        Assert.Equal(1, r);
        Assert.Equal(24, i0.Value);
        Assert.Equal("unchanged", trailingStr.Value);

        // Subsequent read at EOF returns -1.
        r = ScanUtils.Tfscanf(fp, "%d", i0);
        Assert.Equal(-1, r);
    }

    // blread.cpp: read_unlv_file "%d %d %d %d %*s" zone format.
    [Fact]
    public void ReadsUnlvZoneLines()
    {
        string uzfile = "  100 200 350 480 Text\r\n  12 34 56 78\tImage\n";
        var fp = new ScanInput(uzfile);
        var x = ScanArg.Int32();
        var y = ScanArg.Int32();
        var w = ScanArg.Int32();
        var h = ScanArg.Int32();

        Assert.Equal(4, ScanUtils.Tfscanf(fp, "%d %d %d %d %*s", x, y, w, h));
        Assert.Equal(100, x.Value);
        Assert.Equal(200, y.Value);
        Assert.Equal(350, w.Value);
        Assert.Equal(480, h.Value);

        Assert.Equal(4, ScanUtils.Tfscanf(fp, "%d %d %d %d %*s", x, y, w, h));
        Assert.Equal(12, x.Value);
        Assert.Equal(34, y.Value);
        Assert.Equal(56, w.Value);
        Assert.Equal(78, h.Value);

        Assert.Equal(-1, ScanUtils.Tfscanf(fp, "%d %d %d %d %*s", x, y, w, h));
    }

    // scanutils.cpp: streamtofloat exact glibc pow(10.0, exp) bits on 1e23 and 1e210.
    [Fact]
    public void StreamToFloatMatchesGlibcPow10Bits()
    {
        var d23 = ScanArg.Double();
        var d210 = ScanArg.Double();
        int rv = ScanUtils.Tfscanf("1e23 1e210", "%lf %lg", d23, d210);
        Assert.Equal(2, rv);
        Assert.Equal(0x44B52D02C7E14AF7L, BitConverter.DoubleToInt64Bits(d23.Value));
        Assert.Equal(0x6B88557F31326BBCL, BitConverter.DoubleToInt64Bits(d210.Value));
    }

    // scanutils.cpp: %i base-0 quirk, %o, %x, %u, %n, %c, %[...], length modifiers.
    [Fact]
    public void MatchesUpstreamConversionsAndQuirks()
    {
        var a = ScanArg.Int32();
        var b = ScanArg.Int32();
        var c = ScanArg.Int32();
        var d = ScanArg.Int32();
        var o = ScanArg.UInt32();
        var x = ScanArg.UInt32();
        var u = ScanArg.UInt32();
        var n = ScanArg.Int32();

        int rv = ScanUtils.Tfscanf(
            "42 052 0x2a -0X2A 77 deadBEEF 4294967295",
            "%i %i %i %i %o %x %u%n",
            a, b, c, d, o, x, u, n);
        Assert.Equal(8, rv);
        // Upstream base==0 without leading '0' keeps base=0, so v = v*0 + d = 2 on "42".
        Assert.Equal(2, a.Value);
        Assert.Equal(42, b.Value);
        Assert.Equal(42, c.Value);
        Assert.Equal(-42, d.Value);
        Assert.Equal(63u, o.Value);
        Assert.Equal(0xDEADBEEFu, x.Value);
        Assert.Equal(uint.MaxValue, u.Value);
        Assert.Equal(40, n.Value);

        var cbuf = ScanArg.String();
        var s1 = ScanArg.String();
        var s2 = ScanArg.String();
        var pct = ScanArg.Int32();
        rv = ScanUtils.Tfscanf("   XYZhello_world 100% done", "%3c%5s%15s %d%% %15s", cbuf, s1, s2, pct, s2);
        Assert.Equal(7, rv);
        Assert.Equal("XYZ", cbuf.Value);
        Assert.Equal("hello", s1.Value);
        Assert.Equal(100, pct.Value);
        Assert.Equal("done", s2.Value);

        var m1 = ScanArg.String();
        var m2 = ScanArg.String();
        var fp = new ScanInput("banana123_stop");
        Assert.Equal(1, ScanUtils.Tfscanf(fp, "%[abn]", m1));
        Assert.Equal("banana", m1.Value);
        Assert.Equal(1, ScanUtils.Tfscanf(fp, "%[^_]", m2));
        Assert.Equal("123", m2.Value);

        var byteArg = ScanArg.Byte();
        var shortArg = ScanArg.Int16();
        var longArg = ScanArg.Int64();
        Assert.Equal(3, ScanUtils.Tfscanf("300 70000 -9000000000000000000", "%hhu %hd %lld", byteArg, shortArg, longArg));
        Assert.Equal((byte)44, byteArg.Value);
        Assert.Equal((short)4464, shortArg.Value);
        Assert.Equal(-9000000000000000000L, longArg.Value);
    }
}
