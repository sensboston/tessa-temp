// Port of Tesseract 5.5.5 src/ccmain/thresholder.h and thresholder.cpp.
// Debug image output and diagnostic drawing are intentionally not ported.

using System;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract.CCMain;

/// <summary>Thresholding algorithm selected by thresholding_method.</summary>
internal enum ThresholdMethod
{
    // thresholder.h: ThresholdMethod::Otsu.
    Otsu = 0,
    // thresholder.h: ThresholdMethod::LeptonicaOtsu.
    LeptonicaOtsu = 1,
    // thresholder.h: ThresholdMethod::Sauvola.
    Sauvola = 2,
    // thresholder.h: ThresholdMethod::Max.
    Max = 3,
}

/// <summary>Owns the source Pix and the rectangle that will be binarized.</summary>
internal sealed class ImageThresholder
{
    private readonly LstmParams parameters;
    private Pix? pix_;
    private int image_width_;
    private int image_height_;
    private int pix_channels_;
    private int pix_wpl_;
    private int scale_ = 1;
    private int yres_ = 300;
    private int estimated_res_ = 300;
    private int rect_left_;
    private int rect_top_;
    private int rect_width_;
    private int rect_height_;

    // thresholder.cpp: ImageThresholder::ImageThresholder.
    internal ImageThresholder(LstmParams? parameters = null)
    {
        this.parameters = parameters ?? new LstmParams();
        SetRectangle(0, 0, 0, 0);
    }

    // thresholder.cpp: ImageThresholder::Clear.
    internal void Clear()
    {
        pix_ = null;
    }

    // thresholder.cpp: ImageThresholder::IsEmpty.
    internal bool IsEmpty()
    {
        return pix_ == null;
    }

    // thresholder.cpp: ImageThresholder::SetImage(const unsigned char*, ...).
    internal void SetImage(byte[] imageData, int width, int height, int bytesPerPixel, int bytesPerLine)
    {
        ArgumentNullException.ThrowIfNull(imageData);
        int bpp = bytesPerPixel * 8;
        if (bpp == 0)
        {
            bpp = 1;
        }

        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        }

        int depth = bpp == 24 ? 32 : bpp;
        if (depth != 1 && depth != 8 && depth != 32)
        {
            throw new ArgumentOutOfRangeException(nameof(bytesPerPixel), "Only 1, 8, 24 and 32 bpp input is supported.");
        }

        int minimumLineBytes = bpp == 1 ? (width + 7) / 8 : checked(width * bytesPerPixel);
        if (bytesPerLine < minimumLineBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(bytesPerLine));
        }

        long requiredLength = checked((long)(height - 1) * bytesPerLine + minimumLineBytes);
        if (requiredLength > imageData.LongLength)
        {
            throw new ArgumentException("The input buffer is shorter than its dimensions and stride.", nameof(imageData));
        }

        Pix pix = Pix.Create(width, height, depth);
        uint[] data = pix.Data;
        int wpl = pix.Wpl;
        for (int y = 0; y < height; y++)
        {
            Span<uint> line = data.AsSpan(y * wpl, wpl);
            int lineOffset = y * bytesPerLine;
            if (bpp == 1)
            {
                for (int x = 0; x < width; x++)
                {
                    bool white = (imageData[lineOffset + x / 8] & (0x80 >> (x & 7))) != 0;
                    ArrayAccess.SetDataBitVal(line, x, white ? 0 : 1);
                }
            }
            else if (bpp == 8)
            {
                for (int x = 0; x < width; x++)
                {
                    ArrayAccess.SetDataByte(line, x, imageData[lineOffset + x]);
                }
            }
            else if (bpp == 24)
            {
                for (int x = 0; x < width; x++)
                {
                    int source = lineOffset + 3 * x;
                    ArrayAccess.SetDataByte(line, 4 * x + L.COLOR_RED, imageData[source]);
                    ArrayAccess.SetDataByte(line, 4 * x + L.COLOR_GREEN, imageData[source + 1]);
                    ArrayAccess.SetDataByte(line, 4 * x + L.COLOR_BLUE, imageData[source + 2]);
                    ArrayAccess.SetDataByte(line, 4 * x + L.L_ALPHA_CHANNEL, 0);
                }
            }
            else
            {
                for (int x = 0; x < width; x++)
                {
                    int source = lineOffset + 4 * x;
                    data[y * wpl + x] = ((uint)imageData[source] << 24) |
                                        ((uint)imageData[source + 1] << 16) |
                                        ((uint)imageData[source + 2] << 8) |
                                        imageData[source + 3];
                }
            }
        }

        SetImage(pix);
    }

    // thresholder.cpp: ImageThresholder::SetImage(const Image).
    internal void SetImage(Pix pix)
    {
        ArgumentNullException.ThrowIfNull(pix);
        Clear();
        image_width_ = pix.Width;
        image_height_ = pix.Height;
        Pix copy;
        if (pix.Depth > 1 && pix.Depth < 8)
        {
            copy = pix.ConvertTo8(false);
        }
        else if (pix.Depth == 24)
        {
            copy = pix.Convert24To32();
        }
        else
        {
            copy = Pix.Copy(null, pix);
        }

        pix_ = copy;
        pix_channels_ = copy.Depth / 8;
        pix_wpl_ = copy.Wpl;
        scale_ = 1;
        estimated_res_ = yres_ = copy.YRes;
        Init();
    }

    // thresholder.cpp: ImageThresholder::SetRectangle.
    internal void SetRectangle(int left, int top, int width, int height)
    {
        long right = Math.Min((long)left + width, image_width_);
        long bottom = Math.Min((long)top + height, image_height_);
        rect_left_ = Math.Clamp(left, 0, image_width_);
        rect_top_ = Math.Clamp(top, 0, image_height_);
        rect_width_ = (int)Math.Max(right - rect_left_, 0L);
        rect_height_ = (int)Math.Max(bottom - rect_top_, 0L);
    }

    // thresholder.h: ImageThresholder::GetImageSizes.
    internal void GetImageSizes(out int left, out int top, out int width, out int height,
                                out int imageWidth, out int imageHeight)
    {
        left = rect_left_;
        top = rect_top_;
        width = rect_width_;
        height = rect_height_;
        imageWidth = image_width_;
        imageHeight = image_height_;
    }

    // thresholder.h: ImageThresholder::IsColor.
    internal bool IsColor()
    {
        return pix_channels_ >= 3;
    }

    // thresholder.h: ImageThresholder::IsBinary.
    internal bool IsBinary()
    {
        return pix_channels_ == 0;
    }

    // thresholder.h: ImageThresholder::GetScaleFactor.
    internal int GetScaleFactor()
    {
        return scale_;
    }

    // thresholder.h: ImageThresholder::SetSourceYResolution.
    internal void SetSourceYResolution(int ppi)
    {
        yres_ = ppi;
        estimated_res_ = ppi;
    }

    // thresholder.h: ImageThresholder::GetSourceYResolution.
    internal int GetSourceYResolution()
    {
        return yres_;
    }

    // thresholder.h: ImageThresholder::GetScaledYResolution.
    internal int GetScaledYResolution()
    {
        return scale_ * yres_;
    }

    // thresholder.h: ImageThresholder::SetEstimatedResolution.
    internal void SetEstimatedResolution(int ppi)
    {
        estimated_res_ = ppi;
    }

    // thresholder.h: ImageThresholder::GetScaledEstimatedResolution.
    internal int GetScaledEstimatedResolution()
    {
        return scale_ * estimated_res_;
    }

    // thresholder.cpp: ImageThresholder::ThresholdToPix.
    internal bool ThresholdToPix(out Pix? pix, ThresholdMethod? method = null)
    {
        return ThresholdToPix(out pix, out _, method);
    }

    // thresholder.cpp: ImageThresholder::Threshold (the part that makes the images). Also returns the
    // thresholds image of the Leptonica methods (null for Otsu and for a binary image).
    internal bool ThresholdToPix(out Pix? pix, out Pix? thresholds, ThresholdMethod? method)
    {
        pix = null;
        thresholds = null;
        if (image_width_ > short.MaxValue || image_height_ > short.MaxValue)
        {
            return false;
        }

        if (pix_ == null)
        {
            return false;
        }

        if (IsBinary())
        {
            pix = GetPixRect();
            return pix != null;
        }

        ThresholdMethod selected = method ?? GetThresholdMethod();
        if (selected == ThresholdMethod.Otsu)
        {
            Pix source = pix_;
            if (source.Colormap != null)
            {
                source = source.RemoveColormap(L.REMOVE_CMAP_BASED_ON_SRC);
            }

            OtsuThresholdRectToPix(source, out pix);
            return true;
        }

        Pix grey = GetPixRectGrey();
        if (selected == ThresholdMethod.LeptonicaOtsu)
        {
            GetOtsuAdaptiveSizes(out int tileSize, out int halfSmoothSize, out float scoreFraction);
            grey.OtsuAdaptiveThreshold(tileSize, tileSize, halfSmoothSize, halfSmoothSize,
                                       scoreFraction, out Pix leptonicaThresholds, out Pix binary);
            thresholds = leptonicaThresholds;
            binary.XRes = grey.XRes;
            binary.YRes = grey.YRes;
            pix = binary;
            return true;
        }

        if (selected == ThresholdMethod.Sauvola)
        {
            if (grey.Width <= 6 || grey.Height <= 6)
            {
                pix = null;
                return false;
            }

            GetSauvolaSizes(grey.Width, grey.Height, out int halfWindow, out int nx, out int ny,
                            out float kFactor);
            grey.SauvolaBinarizeTiled(halfWindow, kFactor, nx, ny, out Pix sauvolaThresholds, out Pix binary);
            thresholds = sauvolaThresholds;
            binary.XRes = grey.XRes;
            binary.YRes = grey.YRes;
            pix = binary;
            return true;
        }

        throw new ArgumentOutOfRangeException(nameof(method));
    }

    // thresholder.cpp: ImageThresholder::GetPixRectThresholds.
    internal Pix? GetPixRectThresholds()
    {
        if (IsBinary())
        {
            return null;
        }

        Pix grey = GetPixRectGrey();
        OtsuThreshold.Compute(grey, 0, 0, grey.Width, grey.Height,
                              out int[] thresholds, out _);
        Pix result = Pix.Create(grey.Width, grey.Height, 8);
        int threshold = thresholds[0] > 0 ? thresholds[0] : 128;
        Array.Fill(result.Data, (uint)(threshold * 0x01010101));
        result.XRes = grey.XRes;
        result.YRes = grey.YRes;
        return result;
    }

    // thresholder.cpp: ImageThresholder::GetPixRect.
    internal Pix? GetPixRect()
    {
        if (pix_ == null)
        {
            return null;
        }

        if (IsFullImage())
        {
            return Pix.Copy(null, pix_);
        }

        Pix result = Pix.Create(rect_width_, rect_height_, pix_.Depth);
        result.CopyResolution(pix_);
        uint[] sourceData = pix_.Data;
        uint[] resultData = result.Data;
        for (int y = 0; y < rect_height_; y++)
        {
            ReadOnlySpan<uint> sourceLine = sourceData.AsSpan((rect_top_ + y) * pix_wpl_, pix_wpl_);
            Span<uint> destinationLine = resultData.AsSpan(y * result.Wpl, result.Wpl);
            if (pix_.Depth == 1)
            {
                for (int x = 0; x < rect_width_; x++)
                {
                    ArrayAccess.SetDataBitVal(destinationLine, x, ArrayAccess.GetDataBit(sourceLine, rect_left_ + x));
                }
            }
            else
            {
                int channels = pix_.Depth / 8;
                for (int x = 0; x < rect_width_ * channels; x++)
                {
                    ArrayAccess.SetDataByte(destinationLine, x,
                        ArrayAccess.GetDataByte(sourceLine, rect_left_ * channels + x));
                }
            }
        }

        return result;
    }

    // thresholder.cpp: ImageThresholder::GetPixRectGrey.
    internal Pix GetPixRectGrey()
    {
        Pix pix = GetPixRect() ?? throw new InvalidOperationException("No image has been set.");
        if (pix.Depth != 8 || pix.Colormap != null)
        {
            if (pix.Depth == 24)
            {
                Pix converted = pix.Convert24To32();
                pix = converted;
            }

            return pix.ConvertTo8(false);
        }

        return pix;
    }

    // thresholder.cpp: ImageThresholder::Init.
    private void Init()
    {
        SetRectangle(0, 0, image_width_, image_height_);
    }

    // thresholder.cpp: ImageThresholder::IsFullImage.
    private bool IsFullImage()
    {
        return rect_left_ == 0 && rect_top_ == 0 &&
               rect_width_ == image_width_ && rect_height_ == image_height_;
    }

    // thresholder.cpp: ImageThresholder::OtsuThresholdRectToPix.
    private void OtsuThresholdRectToPix(Pix srcPix, out Pix? outPix)
    {
        int channels = OtsuThreshold.Compute(srcPix, rect_left_, rect_top_, rect_width_, rect_height_,
                                             out int[] thresholds, out int[] hiValues);
        ThresholdRectToPix(srcPix, channels, thresholds, hiValues, out outPix);
    }

    // thresholder.cpp: ImageThresholder::ThresholdRectToPix.
    private void ThresholdRectToPix(Pix srcPix, int numChannels, int[] thresholds,
                                    int[] hiValues, out Pix? output)
    {
        Pix binary = Pix.Create(rect_width_, rect_height_, 1);
        binary.XRes = srcPix.XRes;
        binary.YRes = srcPix.YRes;
        uint[] sourceData = srcPix.Data;
        uint[] destinationData = binary.Data;
        for (int y = 0; y < rect_height_; y++)
        {
            ReadOnlySpan<uint> sourceLine = sourceData.AsSpan((y + rect_top_) * srcPix.Wpl, srcPix.Wpl);
            Span<uint> destinationLine = destinationData.AsSpan(y * binary.Wpl, binary.Wpl);
            for (int x = 0; x < rect_width_; x++)
            {
                bool whiteResult = true;
                for (int channel = 0; channel < numChannels; channel++)
                {
                    int pixel = ArrayAccess.GetDataByte(sourceLine,
                        (x + rect_left_) * numChannels + channel);
                    if (hiValues[channel] >= 0 &&
                        (pixel > thresholds[channel]) == (hiValues[channel] == 0))
                    {
                        whiteResult = false;
                        break;
                    }
                }

                if (!whiteResult)
                {
                    ArrayAccess.SetDataBit(destinationLine, x);
                }
            }
        }

        output = binary;
    }

    // thresholder.cpp: ImageThresholder::Threshold method parameter lookup.
    private ThresholdMethod GetThresholdMethod()
    {
        if (!parameters.GetIntVariable("thresholding_method", out int value) ||
            value < (int)ThresholdMethod.Otsu || value >= (int)ThresholdMethod.Max)
        {
            return ThresholdMethod.Otsu;
        }

        return (ThresholdMethod)value;
    }

    // thresholder.cpp: ImageThresholder::Threshold Leptonica Otsu parameter calculations.
    private void GetOtsuAdaptiveSizes(out int tileSize, out int halfSmoothSize, out float scoreFraction)
    {
        parameters.GetDoubleVariable("thresholding_tile_size", out double tileSizeFactor);
        tileSize = Math.Max(16, (int)(tileSizeFactor * yres_));
        parameters.GetDoubleVariable("thresholding_smooth_kernel_size", out double smoothSizeFactor);
        smoothSizeFactor = Math.Max(0.0, smoothSizeFactor);
        int smoothSize = (int)(smoothSizeFactor * yres_);
        halfSmoothSize = smoothSize / 2;
        parameters.GetDoubleVariable("thresholding_score_fraction", out double score);
        scoreFraction = (float)score;
    }

    // thresholder.cpp: ImageThresholder::Threshold Sauvola parameter calculations.
    private void GetSauvolaSizes(int width, int height, out int halfWindow, out int nx,
                                 out int ny, out float kFactor)
    {
        parameters.GetDoubleVariable("thresholding_window_size", out double windowSizeFactor);
        int windowSize = (int)(windowSizeFactor * yres_);
        windowSize = Math.Max(7, windowSize);
        windowSize = Math.Min(Math.Min(width, height) - 3, windowSize);
        halfWindow = windowSize / 2;
        nx = Math.Max(1, (width + 125) / 250);
        ny = Math.Max(1, (height + 125) / 250);
        int xRatio = width / nx;
        int yRatio = height / ny;
        if (xRatio < halfWindow + 2)
        {
            nx = width / (halfWindow + 2);
        }

        if (yRatio < halfWindow + 2)
        {
            ny = height / (halfWindow + 2);
        }

        parameters.GetDoubleVariable("thresholding_kfactor", out double factor);
        kFactor = (float)Math.Max(0.0, factor);
    }
}
