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

public sealed class M43ReferenceTests
{
    private const ulong kBasis = 14695981039346656037UL;

    private static string? Env(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool IsCi()
    {
        return string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string B(bool value) => value ? "1" : "0";

    private static void Mix(ref ulong h, long value)
    {
        unchecked
        {
            h ^= (ulong)value;
            h *= 1099511628211UL;
        }
    }

    private static string Hex(ulong value) => value.ToString("x16", CultureInfo.InvariantCulture);

    private static ulong HashPix(Pix? pix)
    {
        ulong h = kBasis;
        if (pix == null)
        {
            Mix(ref h, 0);
            return h;
        }
        Mix(ref h, pix.Width);
        Mix(ref h, pix.Height);
        Mix(ref h, pix.Depth);
        uint[] data = pix.Data;
        int wpl = pix.Wpl;
        for (int y = 0; y < pix.Height; ++y)
        {
            for (int x = 0; x < pix.Width; ++x)
            {
                Mix(ref h, (data[y * wpl + (x >> 5)] & (0x80000000u >> (x & 31))) != 0 ? 1 : 0);
            }
        }
        return h;
    }

    private static void EmitPix(List<string> output, string name, Pix? pix)
    {
        output.Add("P " + name + " " + N(pix?.Width ?? 0) + " " + N(pix?.Height ?? 0) + " " + Hex(HashPix(pix)));
    }

    private static Pix MakeSynthetic(int id)
    {
        Pix pix = Pix.Create(1000, 800, 1);
        if (id == 0)
        {
            pix.SetInRect(Box.Create(100, 80, 800, 3));
            pix.SetInRect(Box.Create(200, 100, 4, 600));
        }
        else if (id == 1)
        {
            for (int i = 0; i < 8; ++i)
            {
                pix.SetInRect(Box.Create(80 + i * 100, 50, 2 + i, 690));
                pix.SetInRect(Box.Create(60, 100 + i * 75, 850, 2 + i));
            }
        }
        else if (id == 2)
        {
            pix.SetInRect(Box.Create(40, 40, 900, 6));
            pix.SetInRect(Box.Create(40, 750, 900, 6));
            pix.SetInRect(Box.Create(40, 40, 6, 716));
            pix.SetInRect(Box.Create(934, 40, 6, 716));
        }
        return pix;
    }

    private static void RunImage(List<string> output, string name, Pix pix, int resolution, ParamsVectors globalParams)
    {
        output.Add("I " + name + " " + N(pix.Width) + " " + N(pix.Height));
        LineFinder.GetLineMasks(resolution, new Image(pix), true, out Image? vline, out Image? non_vline,
                                out Image? hline, out Image? non_hline, out Image? intersections,
                                out Image? music);
        EmitPix(output, "vline_mask", vline?.Pix);
        EmitPix(output, "non_vline_mask", non_vline?.Pix);
        EmitPix(output, "hline_mask", hline?.Pix);
        EmitPix(output, "non_hline_mask", non_hline?.Pix);
        EmitPix(output, "intersection_mask", intersections?.Pix);
        EmitPix(output, "mask_music", music?.Pix);
        vline?.Destroy();
        non_vline?.Destroy();
        hline?.Destroy();
        non_hline?.Destroy();
        intersections?.Destroy();
        music?.Destroy();

        Image image_mask = ImageFind.FindImages(new Image(pix));
        EmitPix(output, "images", image_mask.Pix);
        image_mask.Destroy();

        if (name.StartsWith("synthetic/", StringComparison.Ordinal))
        {
            ImageFind.ConnCompAndRectangularize(new Image(pix), out Boxa boxes, out Pixa components,
                                                out Boxa mask_boxes, out Pixa mask_components);
            output.Add("CC " + N(boxes.Count) + " " + N(components.Count) + " " +
                       N(mask_boxes.Count) + " " + N(mask_components.Count));
            for (int i = 0; i < components.Count; ++i)
            {
                Pix component = components.GetPix(i, L.L_CLONE);
                bool rectangular = ImageFind.pixNearlyRectangular(new Image(component), 0.125, 0.75, 0.1,
                                                                   out int xs, out int ys, out int xe, out int ye);
                output.Add("R " + N(i) + " " + B(rectangular) + " " + N(xs) + " " + N(ys) + " " +
                           N(xe) + " " + N(ye) + " " + Hex(HashPix(component)));
            }
        }

        byte[] c1 = { 0, 0, 0, 255 };
        byte[] c2 = { 10, 0, 0, 255 };
        byte[] cp = { 0, 10, 0, 255 };
        output.Add("D " + ImageFind.ColorDistanceFromLine(c1, c2, cp).ToString("G", CultureInfo.InvariantCulture));
        TBOX im_box = new TBOX(0, 0, 1000, 800);
        TBOX count_box = new TBOX(100, 100, 200, 200);
        output.Add("C " + N(ImageFind.CountPixelsInRotatedBox(count_box, im_box,
                                                              new FCOORD(1.0f, 0.0f), new Image(pix))));

        int x0 = 0;
        int y0 = 0;
        int x1 = pix.Width;
        int y1 = pix.Height;
        bool bounds = ImageFind.BoundsWithinRect(new Image(pix), ref x0, ref y0, ref x1, ref y1);
        output.Add("B " + B(bounds) + " " + N(x0) + " " + N(y0) + " " + N(x1) + " " + N(y1));

        Pix working = Pix.Copy(null, pix);
        Image work_image = new Image(working);
        ConsList<TabVector> verticals = new ConsList<TabVector>();
        ConsList<TabVector> horizontals = new ConsList<TabVector>();
        LineFinder.FindAndRemoveLines(globalParams, resolution, true, work_image,
                                      out int vertical_x, out int vertical_y, out Image? music_mask,
                                      verticals, horizontals);
        EmitPix(output, "lines_removed", working);
        EmitPix(output, "music_mask", music_mask?.Pix);
        output.Add("V " + N(vertical_x) + " " + N(vertical_y) + " " + N(verticals.Length()));
        ConsList<TabVector>.Iterator vit = new ConsList<TabVector>.Iterator(verticals);
        for (vit.MarkCyclePt(); !vit.CycledList(); vit.Forward())
        {
            TabVector vector = vit.Data();
            output[output.Count - 1] += " " + N(vector.startpt().x()) + "," + N(vector.startpt().y()) + "," +
                                        N(vector.endpt().x()) + "," + N(vector.endpt().y()) + "," + N(vector.sort_key());
        }
        output.Add("H " + N(horizontals.Length()));
        ConsList<TabVector>.Iterator hit = new ConsList<TabVector>.Iterator(horizontals);
        for (hit.MarkCyclePt(); !hit.CycledList(); hit.Forward())
        {
            TabVector vector = hit.Data();
            output[output.Count - 1] += " " + N(vector.startpt().x()) + "," + N(vector.startpt().y()) + "," +
                                        N(vector.endpt().x()) + "," + N(vector.endpt().y()) + "," + N(vector.sort_key());
        }
        music_mask?.Destroy();
        work_image.Destroy();
        output.Add("ENDIMAGE");
    }

    [Fact]
    public void LineFindingAndImagePixelFunctionsMatchNative()
    {
        string? expectedPath = Env("TESS_M43_EXPECTED");
        string? reference = Env("TESS_M43_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(), "TESS_M43_EXPECTED, TESS_M43_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), "Missing M43 expected output: " + expectedPath);
        List<string> actual = new List<string>();
        LstmParams parameters = new LstmParams();
        for (int i = 0; i < 3; ++i)
        {
            Pix pix = MakeSynthetic(i);
            RunImage(actual, "synthetic/" + N(i), pix, 300, parameters.GlobalParams);
        }
        List<string> names = new List<string>();
        if (Directory.Exists(binarize))
        {
            foreach (string path in Directory.GetFiles(binarize, "*.pnm"))
            {
                string file = Path.GetFileName(path);
                if (!file.StartsWith("rect__", StringComparison.Ordinal) &&
                    file.EndsWith("__0.pnm", StringComparison.Ordinal))
                {
                    names.Add(file);
                }
            }
        }
        names.Sort(StringComparer.Ordinal);
        foreach (string name in names)
        {
            Pix pix = Pix.Read(Path.Combine(binarize, name));
            Assert.Equal(1, pix.Depth);
            RunImage(actual, "binarize/" + name, pix, 300, parameters.GlobalParams);
        }
        actual.Add("END " + N(names.Count + 3));
        string[] expected = File.ReadAllLines(expectedPath);
        Assert.Equal(expected, actual);
    }
}
