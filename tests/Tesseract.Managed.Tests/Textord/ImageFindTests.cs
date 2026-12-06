// Pixel-helper tests for textord/imagefind.cpp.

using Leptonica;
using Tesseract.CCStruct;
using Tesseract.Textord;
using Xunit;

namespace Tesseract.Tests.Textord;

public sealed class ImageFindTests
{
    [Fact]
    public void BoundsWithinRectShrinksToForeground()
    {
        Pix pix = Pix.Create(12, 10, 1);
        pix.SetPixel(4, 3, 1);
        pix.SetPixel(8, 7, 1);
        int left = 1;
        int top = 1;
        int right = 11;
        int bottom = 9;
        Assert.True(ImageFind.BoundsWithinRect(new Image(pix), ref left, ref top, ref right, ref bottom));
        Assert.Equal(4, left);
        Assert.Equal(3, top);
        Assert.Equal(9, right);
        Assert.Equal(8, bottom);
    }

    [Fact]
    public void BoundsWithinRectReturnsFalseForBlankRectangle()
    {
        Pix pix = Pix.Create(12, 10, 1);
        int left = 1;
        int top = 1;
        int right = 11;
        int bottom = 9;
        Assert.False(ImageFind.BoundsWithinRect(new Image(pix), ref left, ref top, ref right, ref bottom));
    }

    [Fact]
    public void FindImagesReturnsEmptyMaskForSmallPage()
    {
        Pix pix = Pix.Create(80, 60, 1);
        Image mask = ImageFind.FindImages(new Image(pix));
        Assert.NotNull(mask.Pix);
        Assert.Equal(1, mask.Pix!.Depth);
        Assert.True(mask.IsZero());
    }

    [Fact]
    public void ColorDistanceFromLineMatchesRgbGeometry()
    {
        Assert.Equal(25.0, ImageFind.ColorDistanceFromLine(new byte[] { 0, 0, 0, 0 },
            new byte[] { 10, 0, 0, 0 }, new byte[] { 0, 3, 4, 0 }));
        Assert.Equal(0.0, ImageFind.ColorDistanceFromLine(new byte[] { 4, 5, 6, 0 },
            new byte[] { 4, 5, 6, 0 }, new byte[] { 1, 2, 3, 0 }));
    }
}
