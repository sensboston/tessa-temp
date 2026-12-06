// Synthetic line-removal comparison against tests/native/m43/harness.cpp.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit;

namespace Tesseract.Tests.Textord;

public sealed class LineFindReferenceTests
{
    private static ulong Hash(Pix pix)
    {
        ulong hash = 14695981039346656037UL;
        int count = pix.Wpl * pix.Height;
        for (int i = 0; i < count; ++i)
        {
            unchecked
            {
                hash ^= pix.Data[i];
                hash *= 1099511628211UL;
            }
        }
        return hash;
    }

    [Fact]
    public void SyntheticLineRemovalMatchesNative()
    {
        string? expectedPath = Environment.GetEnvironmentVariable("TESS_M43_EXPECTED");
        string? reference = Environment.GetEnvironmentVariable("TESS_M43_REFERENCE");
        if (string.IsNullOrEmpty(expectedPath) || string.IsNullOrEmpty(reference))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true",
                StringComparison.OrdinalIgnoreCase),
                "TESS_M43_EXPECTED and TESS_M43_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing m43 reference: {expectedPath}");
        string[] expected = File.ReadAllLines(expectedPath);
        List<string> actual = new List<string>();
        for (int thickness = 1; thickness <= 10; ++thickness)
        {
            Pix pix = Pix.Create(640, 480, 1);
            pix.RenderLine(30, 80, 610, 80, thickness, Leptonica.L.L_SET_PIXELS);
            pix.RenderLine(210, 30, 210, 450, thickness, Leptonica.L.L_SET_PIXELS);
            int vx = 0;
            int vy = 0;
            ConsList<TabVector> vertical = new ConsList<TabVector>();
            ConsList<TabVector> horizontal = new ConsList<TabVector>();
            LineFinder.FindAndRemoveLines(300, false, new Image(pix), ref vx, ref vy,
                null, vertical, horizontal);
            actual.Add(thickness.ToString(CultureInfo.InvariantCulture) + " " +
                Hash(pix).ToString("x", CultureInfo.InvariantCulture) + " " +
                vx.ToString(CultureInfo.InvariantCulture) + " " + vy.ToString(CultureInfo.InvariantCulture));
        }
        actual.Add("END 10");
        Assert.Equal(expected, actual);
    }
}
