// Port of upstream unittest/unichar_test.cc (Tesseract 5.5.5), plus a
// const_iterator check for the ported UNICHAR iterator surface.
using System;
using System.Text;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public sealed class UnicharTests
{
    // unichar_test.cc: UnicharTest.Conversion. Round-trip UTF-8 to UTF-32
    // and back for 1, 2, 3 and 4 byte codes.
    [Fact]
    public void Conversion()
    {
        var source = "a\u05D0\u0CA4\U0002A714";
        var expected32 = new[] { 0x61, 0x5D0, 0xCA4, 0x2A714 };
        var utf32 = UNICHAR.UTF8ToUTF32(source);
        Assert.Equal(expected32, utf32);
        var utf8 = UNICHAR.UTF32ToUTF8(utf32.AsSpan());
        Assert.Equal(Encoding.UTF8.GetBytes(source), utf8);
    }

    // unichar_test.cc: UnicharTest.InvalidText. Invalid UTF-8 produces an
    // empty vector; invalid UTF-32 produces an empty string.
    [Fact]
    public void InvalidText()
    {
        var invalidUtf8 = new byte[] { (byte)'a', (byte)' ', 0x80, (byte)'d', (byte)' ', (byte)'s', (byte)'t', (byte)'r', (byte)'i', (byte)'n', (byte)'g' };
        Assert.Empty(UNICHAR.UTF8ToUTF32(invalidUtf8.AsSpan()));
        var invalidUtf32 = new[] { 0x61, 0x20, 0x200000, 0x78 };
        Assert.Empty(UNICHAR.UTF32ToUTF8(invalidUtf32.AsSpan()));
    }

    // unichar_test.cc: UnicharTest.TruncatedUtf8. A truncated multibyte
    // prefix at the end of the string must not be read past the end and
    // yields an empty result.
    [Fact]
    public void TruncatedUtf8()
    {
        Assert.Empty(UNICHAR.UTF8ToUTF32(new byte[] { 0xC2 }.AsSpan()));
        Assert.Empty(UNICHAR.UTF8ToUTF32(new byte[] { 0xE8 }.AsSpan()));
        Assert.Empty(UNICHAR.UTF8ToUTF32(new byte[] { 0xF0 }.AsSpan()));
        Assert.Empty(UNICHAR.UTF8ToUTF32(new byte[] { (byte)'a', (byte)'b', 0xE8 }.AsSpan()));
        Assert.Empty(UNICHAR.UTF8ToUTF32(new byte[] { 0x80 }.AsSpan()));
    }

    // const_iterator over a mixed-width string: begin, dereference,
    // increment and end comparison from unichar.h.
    [Fact]
    public void ConstIteratorWalksCodePoints()
    {
        var bytes = Encoding.UTF8.GetBytes("a\u05D0\u0CA4\U0002A714");
        var expected = new[] { 0x61, 0x5D0, 0xCA4, 0x2A714 };
        var it = UNICHAR.begin(bytes, bytes.Length);
        var end = UNICHAR.end(bytes, bytes.Length);
        var index = 0;
        while (it != end)
        {
            Assert.True(it.is_legal());
            Assert.Equal(expected[index], it.Current);
            index++;
            it.Increment();
        }
        Assert.Equal(expected.Length, index);
    }
}
