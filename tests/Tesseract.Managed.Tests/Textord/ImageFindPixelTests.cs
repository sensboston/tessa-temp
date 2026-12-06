using Leptonica;
using Tesseract.CCStruct;
using Tesseract.Textord;
using Xunit;

namespace Tesseract.Tests.Textord;

public sealed class ImageFindPixelTests
{
    [Fact]
    public void ColorDistanceFromLineUsesSquaredRgbDistance()
    {
        byte[] line1 = { 0, 0, 0, 255 };
        byte[] line2 = { 10, 0, 0, 255 };
        byte[] point = { 0, 10, 0, 255 };
        Assert.Equal(100.0, ImageFind.ColorDistanceFromLine(line1, line2, point));
    }

    [Fact]
    public void FindImagesSkipsImagesBelowMinimumSize()
    {
        Image mask = ImageFind.FindImages(new Image(Pix.Create(199, 240, 1)));
        Assert.Equal(0, mask.Pix!.CountPixels(null));
    }

    [Fact]
    public void CountPixelsInRotatedBoxCountsTheClippedImageRegion()
    {
        Pix pix = Pix.Create(10, 10, 1);
        pix.SetInRect(Box.Create(2, 5, 3, 2));
        TBOX image_box = new TBOX(0, 0, 10, 10);
        TBOX box = new TBOX(2, 3, 5, 5);
        Assert.Equal(6, ImageFind.CountPixelsInRotatedBox(box, image_box, new FCOORD(1.0f, 0.0f),
                                                         new Image(pix)));
    }

    [Fact]
    public void BoundsWithinRectReturnsForegroundBounds()
    {
        Pix pix = Pix.Create(10, 10, 1);
        pix.SetInRect(Box.Create(4, 2, 3, 4));
        Image image = new Image(pix);
        int x_start = 0;
        int y_start = 0;
        int x_end = 10;
        int y_end = 10;
        Assert.True(ImageFind.BoundsWithinRect(image, ref x_start, ref y_start, ref x_end, ref y_end));
        Assert.Equal(4, x_start);
        Assert.Equal(2, y_start);
        Assert.Equal(7, x_end);
        Assert.Equal(6, y_end);
    }
}
