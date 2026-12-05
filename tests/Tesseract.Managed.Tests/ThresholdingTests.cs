using System;
using System.IO;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract.Tests;

public class ThresholdingTests
{
    [Fact]
    public void OtsuStatsMatchesTwoClassHistogram()
    {
        int[] histogram = new int[OtsuThreshold.HistogramSize];
        histogram[0] = 10;
        histogram[255] = 10;

        int threshold = OtsuThreshold.OtsuStats(histogram, out int total, out int omega0);

        Assert.Equal(0, threshold);
        Assert.Equal(20, total);
        Assert.Equal(10, omega0);
    }

    [Fact]
    public void SetImageCopiesAndInvertsPackedBinaryInput()
    {
        byte[] input = { 0b1010_0000 };
        var thresholder = new ImageThresholder();
        thresholder.SetImage(input, 3, 1, 0, 1);

        Assert.False(thresholder.IsEmpty());
        Assert.True(thresholder.IsBinary());
        Assert.True(thresholder.ThresholdToPix(out Pix? output));
        Assert.NotNull(output);
        Assert.Equal(3, output!.Width);
        Assert.Equal(1, output.Height);
        Assert.Equal(0, ArrayAccess.GetDataBit(output.Data.AsSpan(0, output.Wpl), 0));
        Assert.Equal(1, ArrayAccess.GetDataBit(output.Data.AsSpan(0, output.Wpl), 1));
        Assert.Equal(0, ArrayAccess.GetDataBit(output.Data.AsSpan(0, output.Wpl), 2));
    }

    [Fact]
    public void SetImageCopiesGreyscaleAndRgbBuffers()
    {
        var grayThresholder = new ImageThresholder();
        grayThresholder.SetImage(new byte[] { 7, 19, 31 }, 3, 1, 1, 3);
        Pix gray = grayThresholder.GetPixRect()!;
        Assert.Equal(8, gray.Depth);
        Assert.Equal(7, ArrayAccess.GetDataByte(gray.Data.AsSpan(0, gray.Wpl), 0));
        Assert.Equal(19, ArrayAccess.GetDataByte(gray.Data.AsSpan(0, gray.Wpl), 1));
        Assert.Equal(31, ArrayAccess.GetDataByte(gray.Data.AsSpan(0, gray.Wpl), 2));

        var rgbThresholder = new ImageThresholder();
        rgbThresholder.SetImage(new byte[] { 11, 22, 33 }, 1, 1, 3, 3);
        Pix rgb = rgbThresholder.GetPixRect()!;
        Assert.Equal(32, rgb.Depth);
        ReadOnlySpan<uint> pixel = rgb.Data.AsSpan(0, rgb.Wpl);
        Assert.Equal(11, ArrayAccess.GetDataByte(pixel, L.COLOR_RED));
        Assert.Equal(22, ArrayAccess.GetDataByte(pixel, L.COLOR_GREEN));
        Assert.Equal(33, ArrayAccess.GetDataByte(pixel, L.COLOR_BLUE));
    }

    [Fact]
    public void SetRectangleClipsToImageAndOtsuReturnsCroppedOutput()
    {
        Pix input = Pix.Create(8, 4, 8);
        for (int y = 0; y < input.Height; y++)
        {
            Span<uint> line = input.Data.AsSpan(y * input.Wpl, input.Wpl);
            for (int x = 0; x < input.Width; x++)
            {
                ArrayAccess.SetDataByte(line, x, x < 4 ? 20 : 240);
            }
        }

        var thresholder = new ImageThresholder(new LstmParams());
        thresholder.SetImage(input);
        thresholder.SetRectangle(-2, 1, 7, 99);
        thresholder.GetImageSizes(out int left, out int top, out int width, out int height,
                                  out int imageWidth, out int imageHeight);
        Assert.Equal(0, left);
        Assert.Equal(1, top);
        Assert.Equal(5, width);
        Assert.Equal(3, height);
        Assert.Equal(8, imageWidth);
        Assert.Equal(4, imageHeight);

        Assert.True(thresholder.ThresholdToPix(out Pix? output, ThresholdMethod.Otsu));
        Assert.NotNull(output);
        Assert.Equal(width, output!.Width);
        Assert.Equal(height, output.Height);
    }

    [Fact]
    public void NativeBinarizedPagesAndBlocksMatchEveryMethod()
    {
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        string? reference = Environment.GetEnvironmentVariable("TESS_BINARIZE_REFERENCE");
        if (string.IsNullOrEmpty(corpus) || string.IsNullOrEmpty(reference))
        {
            return;
        }

        int checkedImages = 0;
        foreach (string set in new[] { "pages", "blocks" })
        {
            string sourceDirectory = Path.Combine(corpus, set);
            foreach (string inputPath in Directory.GetFiles(sourceDirectory))
            {
                string stem = Path.GetFileNameWithoutExtension(inputPath);
                Pix input = Pix.Read(inputPath);
                for (int method = 0; method < 3; method++)
                {
                    string expectedPath = Path.Combine(reference, $"{set}__{stem}__{method}.pnm");
                    Assert.True(File.Exists(expectedPath), $"Missing native reference: {expectedPath}");
                    Pix expected = Pix.Read(expectedPath);
                    var parameters = new LstmParams();
                    Assert.True(parameters.SetVariable("thresholding_method", method.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                    var thresholder = new ImageThresholder(parameters);
                    thresholder.SetImage(input);
                    Assert.True(thresholder.ThresholdToPix(out Pix? actual), $"Thresholding failed for {set}/{stem}, method {method}.");
                    Assert.NotNull(actual);
                    AssertPixPixelsEqual(expected, actual!, $"{set}/{stem}, method {method}");
                    checkedImages++;
                }
            }
        }

        Assert.Equal(45, checkedImages);

        (string Set, string Image, int Method, int Ppi)[] rectangleCases =
        {
            ("pages", "phototest.tif", 0, 144),
            ("pages", "phototest.tif", 1, 300),
            ("pages", "phototest.tif", 2, 600),
            ("blocks", "devatest.png", 0, 200),
            ("blocks", "devatest.png", 1, 300),
            ("blocks", "devatest.png", 2, 600),
        };
        foreach ((string set, string file, int method, int ppi) in rectangleCases)
        {
            Pix input = Pix.Read(Path.Combine(corpus, set, file));
            int width = input.Width - 2;
            int height = input.Height - 2;
            Assert.True(width > 0 && height > 0);
            string stem = Path.GetFileNameWithoutExtension(file);
            string expectedPath = Path.Combine(reference,
                $"rect__{set}__{stem}__{method}__{ppi}.pnm");
            Assert.True(File.Exists(expectedPath), $"Missing native reference: {expectedPath}");
            Pix expected = Pix.Read(expectedPath);
            var parameters = new LstmParams();
            Assert.True(parameters.SetVariable("thresholding_method",
                method.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            var thresholder = new ImageThresholder(parameters);
            thresholder.SetImage(input);
            thresholder.SetSourceYResolution(ppi);
            thresholder.SetRectangle(1, 1, width, height);
            Assert.True(thresholder.ThresholdToPix(out Pix? actual, (ThresholdMethod)method));
            Assert.NotNull(actual);
            AssertPixPixelsEqual(expected, actual!, $"rectangle {set}/{stem}, method {method}, dpi {ppi}");
        }
    }

    // Test helper: compare logical pixels, not unused padding bits in the last raster word.
    private static void AssertPixPixelsEqual(Pix expected, Pix actual, string context)
    {
        Assert.Equal(expected.Width, actual.Width);
        Assert.Equal(expected.Height, actual.Height);
        Assert.Equal(expected.Depth, actual.Depth);
        Assert.Equal(1, actual.Depth);
        for (int y = 0; y < expected.Height; y++)
        {
            ReadOnlySpan<uint> expectedLine = expected.Data.AsSpan(y * expected.Wpl, expected.Wpl);
            ReadOnlySpan<uint> actualLine = actual.Data.AsSpan(y * actual.Wpl, actual.Wpl);
            for (int x = 0; x < expected.Width; x++)
            {
                Assert.True(ArrayAccess.GetDataBit(expectedLine, x) == ArrayAccess.GetDataBit(actualLine, x),
                    $"Pixel mismatch at ({x},{y}) in {context}.");
            }
        }
    }
}
