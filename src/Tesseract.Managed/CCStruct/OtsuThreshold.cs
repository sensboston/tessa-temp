// Port of Tesseract 5.5.5 src/ccstruct/otsuthr.h and otsuthr.cpp.

using System;
using System.Collections.Generic;
using Leptonica;
using Tesseract.CCUtil;

namespace Tesseract.CCStruct;

/// <summary>Tesseract's multichannel Otsu threshold implementation.</summary>
internal static class OtsuThreshold
{
    // otsuthr.h: kHistogramSize.
    internal const int HistogramSize = 256;

    // otsuthr.cpp: OtsuThreshold.
    internal static int Compute(Pix srcPix, int left, int top, int width, int height,
                                out int[] thresholds, out int[] hiValues)
    {
        ArgumentNullException.ThrowIfNull(srcPix);
        int numChannels = srcPix.Depth / 8;
        if (numChannels <= 0)
        {
            throw new ArgumentException("Otsu thresholding requires byte-channel pixels.", nameof(srcPix));
        }

        thresholds = new int[numChannels];
        hiValues = new int[numChannels];
        int bestHiValue = 1;
        int bestHiIndex = 0;
        bool anyGoodHiValue = false;
        double bestHiDistance = 0.0;

        for (int channel = 0; channel < numChannels; channel++)
        {
            thresholds[channel] = -1;
            hiValues[channel] = -1;
            int[] histogram = new int[HistogramSize];
            HistogramRect(srcPix, channel, left, top, width, height, histogram);
            int bestOmega0;
            int threshold = OtsuStats(histogram, out int total, out bestOmega0);
            if (bestOmega0 == 0 || bestOmega0 == total)
            {
                continue;
            }

            int hiValue = bestOmega0 < total * 0.5 ? 1 : 0;
            thresholds[channel] = threshold;
            if (bestOmega0 > total * 0.75)
            {
                anyGoodHiValue = true;
                hiValues[channel] = 0;
            }
            else if (bestOmega0 < total * 0.25)
            {
                anyGoodHiValue = true;
                hiValues[channel] = 1;
            }
            else
            {
                double hiDistance = hiValue != 0 ? total - bestOmega0 : bestOmega0;
                if (hiDistance > bestHiDistance)
                {
                    bestHiDistance = hiDistance;
                    bestHiValue = hiValue;
                    bestHiIndex = channel;
                }
            }
        }

        if (!anyGoodHiValue)
        {
            hiValues[bestHiIndex] = bestHiValue;
        }

        return numChannels;
    }

    // otsuthr.cpp: HistogramRect.
    internal static void HistogramRect(Pix srcPix, int channel, int left, int top,
                                       int width, int height, int[] histogram)
    {
        ArgumentNullException.ThrowIfNull(srcPix);
        ArgumentNullException.ThrowIfNull(histogram);
        if (histogram.Length < HistogramSize)
        {
            throw new ArgumentException("Histogram must contain 256 entries.", nameof(histogram));
        }

        int numChannels = srcPix.Depth / 8;
        channel = Helpers.ClipToRange(channel, 0, numChannels - 1);
        Array.Clear(histogram, 0, HistogramSize);
        int endY = top + height;
        uint[] data = srcPix.Data;
        int wpl = srcPix.Wpl;
        for (int y = top; y < endY; y++)
        {
            ReadOnlySpan<uint> line = data.AsSpan(y * wpl, wpl);
            for (int x = 0; x < width; x++)
            {
                int pixel = ArrayAccess.GetDataByte(line, (x + left) * numChannels + channel);
                histogram[pixel]++;
            }
        }
    }

    // otsuthr.cpp: OtsuStats.
    internal static int OtsuStats(int[] histogram, out int total, out int omega0)
    {
        ArgumentNullException.ThrowIfNull(histogram);
        if (histogram.Length < HistogramSize)
        {
            throw new ArgumentException("Histogram must contain 256 entries.", nameof(histogram));
        }

        int h = 0;
        double muTotal = 0.0;
        for (int i = 0; i < HistogramSize; i++)
        {
            h += histogram[i];
            muTotal += (double)i * histogram[i];
        }

        int bestThreshold = -1;
        int cumulative = 0;
        int bestOmega0 = 0;
        double bestBetweenClassVariance = 0.0;
        double cumulativeMean = 0.0;
        for (int threshold = 0; threshold < HistogramSize - 1; threshold++)
        {
            cumulative += histogram[threshold];
            cumulativeMean += threshold * (double)histogram[threshold];
            if (cumulative == 0)
            {
                continue;
            }

            int other = h - cumulative;
            if (other == 0)
            {
                break;
            }

            double mean0 = cumulativeMean / cumulative;
            double mean1 = (muTotal - cumulativeMean) / other;
            double betweenClassVariance = mean1 - mean0;
            betweenClassVariance *= betweenClassVariance * cumulative * other;
            if (bestThreshold < 0 || betweenClassVariance > bestBetweenClassVariance)
            {
                bestBetweenClassVariance = betweenClassVariance;
                bestThreshold = threshold;
                bestOmega0 = cumulative;
            }
        }

        total = h;
        omega0 = bestOmega0;
        return bestThreshold;
    }
}
