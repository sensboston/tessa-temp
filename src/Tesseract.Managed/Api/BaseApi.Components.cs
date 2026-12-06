// Port of the component-image API methods from Tesseract 5.5.5 src/api/baseapi.cpp.
// Leptonica.Managed has Pix but not the native Boxa/Pixa containers, so this internal API returns
// an ordered managed sequence with the same coordinates, pixels and optional identifiers.

using System.Collections.Generic;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract;

internal readonly record struct BaseApiComponent(int Left, int Top, int Right, int Bottom, Pix? Image,
                                                   int BlockId, int ParagraphId);

public sealed partial class TessBaseApi
{
    // baseapi.cpp: TessBaseAPI::GetRegions.
    internal List<BaseApiComponent>? GetRegions()
    {
        return GetComponentImages(PageIteratorLevel.RIL_BLOCK, false, false, 0);
    }

    // baseapi.cpp: TessBaseAPI::GetTextlines.
    internal List<BaseApiComponent>? GetTextlines(bool rawImage, int rawPadding)
    {
        return GetComponentImages(PageIteratorLevel.RIL_TEXTLINE, true, rawImage, rawPadding);
    }

    // baseapi.cpp: TessBaseAPI::GetTextlines (thresholded-image convenience overload).
    internal List<BaseApiComponent>? GetTextlines()
    {
        return GetTextlines(false, 0);
    }

    // baseapi.cpp: TessBaseAPI::GetStrips.
    internal List<BaseApiComponent>? GetStrips()
    {
        return GetComponentImages(PageIteratorLevel.RIL_TEXTLINE, false, false, 0);
    }

    // baseapi.cpp: TessBaseAPI::GetWords.
    internal List<BaseApiComponent>? GetWords()
    {
        return GetComponentImages(PageIteratorLevel.RIL_WORD, true, false, 0);
    }

    // baseapi.cpp: TessBaseAPI::GetConnectedComponents.
    internal List<BaseApiComponent>? GetConnectedComponents()
    {
        return GetComponentImages(PageIteratorLevel.RIL_SYMBOL, true, false, 0);
    }

    // baseapi.cpp: TessBaseAPI::GetComponentImages.
    internal List<BaseApiComponent>? GetComponentImages(PageIteratorLevel level, bool textOnly, bool rawImage,
                                                          int rawPadding)
    {
        PageIterator? pageIt = GetIterator();
        if (pageIt == null)
        {
            pageIt = AnalyseLayout();
        }
        if (pageIt == null)
        {
            return null;
        }

        int componentCount = 0;
        do
        {
            if (HasComponent(pageIt, level, textOnly, rawImage, rawPadding, out _, out _, out _, out _))
            {
                componentCount++;
            }
        }
        while (pageIt.Next(level));

        List<BaseApiComponent> components = new List<BaseApiComponent>(componentCount);
        int blockId = 0;
        int paragraphId = 0;
        pageIt.Begin();
        do
        {
            if (HasComponent(pageIt, level, textOnly, rawImage, rawPadding, out int left, out int top,
                             out int right, out int bottom))
            {
                Pix? pix;
                if (rawImage)
                {
                    pix = pageIt.GetImage(level, rawPadding, GetInputImage(), out _, out _);
                }
                else
                {
                    pix = pageIt.GetBinaryImage(level);
                }
                components.Add(new BaseApiComponent(left, top, right, bottom, pix, blockId, paragraphId));
                if (pageIt.IsAtFinalElement(PageIteratorLevel.RIL_PARA, level))
                {
                    paragraphId++;
                }
                if (pageIt.IsAtFinalElement(PageIteratorLevel.RIL_BLOCK, level))
                {
                    blockId++;
                    paragraphId = 0;
                }
            }
        }
        while (pageIt.Next(level));
        return components;
    }

    // baseapi.cpp: TessBaseAPI::GetComponentImages bounding-box and text filter.
    private static bool HasComponent(PageIterator pageIt, PageIteratorLevel level, bool textOnly,
                                     bool rawImage, int rawPadding, out int left, out int top, out int right,
                                     out int bottom)
    {
        bool hasBox;
        if (rawImage)
        {
            hasBox = pageIt.BoundingBox(level, rawPadding, out left, out top, out right, out bottom);
        }
        else
        {
            hasBox = pageIt.BoundingBoxInternal(level, out left, out top, out right, out bottom);
        }
        return hasBox && (!textOnly || PolyBlockTypes.PTIsTextType(pageIt.BlockType()));
    }
}
