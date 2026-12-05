// M1.8: ImageData (imagedata.cpp) and Input::PrepareLSTMInputs / PreparePixInput (input.cpp)
// on small synthetic images. The comparison with the native code on real lines is
// Lstm/RecognizeReferenceTests.cs.
using System;
using System.Collections.Generic;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Lstm;

namespace Tesseract.Tests.CCStruct;

public sealed class ImageDataTests
{
    private static Pix Grey(int width, int height)
    {
        Pix pix = Pix.Create(width, height, 8);
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                pix.SetPixel(x, y, (uint)((x * 13 + y * 7) % 256));
            }
        }
        return pix;
    }

    [Fact]
    public void PixSurvivesThePngRoundTrip()
    {
        Pix source = Grey(37, 11);
        var data = new ImageData(false, source);
        Assert.Equal(0, data.page_number());
        Assert.True(data.MemoryUsed() > 0);
        Pix? back = data.GetPix();
        Assert.NotNull(back);
        Assert.Equal(37, back!.Width);
        Assert.Equal(11, back.Height);
        Assert.Equal(8, back.Depth);
        for (int y = 0; y < 11; ++y)
        {
            for (int x = 0; x < 37; ++x)
            {
                back.GetPixel(x, y, out uint value);
                Assert.Equal((uint)((x * 13 + y * 7) % 256), value);
            }
        }
    }

    [Fact]
    public void DefaultImageDataHasNoPix()
    {
        var data = new ImageData();
        Assert.Equal(-1, data.page_number());
        Assert.Null(data.GetPix());
        Assert.Throws<TessErrorException>(() => data.PreScale(36, 48, out _, out _, out _, null));
    }

    [Fact]
    public void PreScaleScalesToTheTargetHeight()
    {
        var data = new ImageData(false, Grey(100, 18));
        var boxes = new List<TBOX>();
        Pix? scaled = data.PreScale(36, 48, out float factor, out int width, out int height, boxes);
        Assert.NotNull(scaled);
        Assert.Equal(2.0f, factor);
        Assert.Equal(36, height);
        Assert.Equal(200, width);
        Assert.Equal(200, scaled!.Width);
        Assert.Equal(36, scaled.Height);
        Assert.Single(boxes);
        Assert.Equal(0, boxes[0].left());
        Assert.Equal(200, boxes[0].right());
        Assert.Equal(36, boxes[0].top());
    }

    [Fact]
    public void PreScaleWithTargetHeightZeroUsesTheImageHeightUpToTheMaximum()
    {
        var data = new ImageData(false, Grey(50, 90));
        Pix? scaled = data.PreScale(0, 48, out float factor, out _, out int height, null);
        Assert.NotNull(scaled);
        Assert.Equal(48, height);
        Assert.Equal(48f / 90f, factor);
        var small = new ImageData(false, Grey(50, 20));
        small.PreScale(0, 48, out float one, out _, out int smallHeight, null);
        Assert.Equal(1.0f, one);
        Assert.Equal(20, smallHeight);
    }

    [Fact]
    public void AddBoxesKeepsTheBoxesOfThePage()
    {
        var data = new ImageData(false, Grey(10, 10));
        data.set_page_number(2);
        var boxes = new List<TBOX> { new TBOX(0, 0, 4, 4), new TBOX(5, 5, 9, 9) };
        data.AddBoxes(boxes, new List<string> { "a", "b" }, new List<int> { 1, 2 });
        Assert.Single(data.boxes());
        Assert.Equal("b", data.transcription());
        Assert.Equal("b", data.box_text(0));
    }

    [Fact]
    public void PreparePixInputConvertsAndScalesToTheShape()
    {
        var shape = new StaticShape();
        shape.SetShape(1, 36, 0, 1);
        var input = new NetworkIO();
        Input.PreparePixInput(shape, Grey(20, 18), new TRand(), input);
        Assert.False(input.int_mode);
        Assert.Equal(36 * 40, input.Width());
        Assert.Equal(36, input.stride_map.Size(FlexDimensions.FD_HEIGHT));
        Assert.Equal(40, input.stride_map.Size(FlexDimensions.FD_WIDTH));
        Assert.Equal(1, input.NumFeatures());
    }

    [Fact]
    public void PreparePixInputHeightOneUsesTheDepthAsTheHeight()
    {
        var shape = new StaticShape();
        shape.SetShape(1, 1, 0, 30);
        var input = new NetworkIO();
        Input.PreparePixInput(shape, Grey(60, 15), new TRand(), input);
        Assert.Equal(120, input.Width());
        Assert.Equal(30, input.NumFeatures());
    }

    [Fact]
    public void PrepareLSTMInputsRejectsAnImageNarrowerThanTheMinimumWidth()
    {
        var shape = new StaticShape();
        shape.SetShape(1, 36, 0, 1);
        Network network = new Input("Input", shape);
        var data = new ImageData(false, Grey(1, 36));
        Assert.NotNull(Input.PrepareLSTMInputs(data, network, 1, out float factor));
        Assert.Equal(1.0f, factor);
        Assert.Null(Input.PrepareLSTMInputs(data, network, 2, out _));
    }
}
