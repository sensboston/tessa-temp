// Port of the remaining non-renderer TessBaseAPI members from Tesseract 5.5.5 src/api/baseapi.cpp.
//
// Ported in this file and its M51 partials: input/language metadata, config and debug parameters, parameter printing,
// dictionary and unichar access, TesseractRect, text direction/length, component images, box and UNLV output, page
// processing, cache clearing and the other small public accessors.
//
// Not ported, and why:
// - ProcessPages supports filesystem images, TIFF pages and file lists. URL and stdin streaming are omitted because
//   managed code has no CURL or native FILE stream interface.
// - GetBlockTextOrientations returns rotations present in the current block list; PSM_AUTO orientation data from
//   AutoPageSeg is unavailable until M4.17.
// - PrintFontsTable is inside #ifndef DISABLED_LEGACY_ENGINE. DetectOrientationScript, DetectOS, GetOsdText,
//   AdaptToWordStr and ClearAdaptiveClassifier are also legacy-engine-only. ScrollView output methods are omitted.
//
// ClearPersistentCache sweeps unused DAWGs from all live engine-local caches. Unlike upstream's shared singleton, the
// managed Dict retains the per-engine cache model documented in architecture section 10.
// Methods preserve upstream baseapi.cpp names where the managed API exposes the corresponding operation.

using System;
using System.Collections.Generic;
using System.IO;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCUtil;
using Tesseract.Dict;
using TessEngine = Tesseract.CCMain.Tesseract;

namespace Tesseract;

public sealed partial class TessBaseApi
{
    // baseapi.cpp: TessBaseAPI::GetInitLanguagesAsString.
    internal string GetInitLanguagesAsString()
    {
        return language_;
    }

    // baseapi.cpp: TessBaseAPI::GetLoadedLanguagesAsVector.
    internal List<string> GetLoadedLanguagesAsVector()
    {
        List<string> langs = new List<string>();
        if (tesseract_ != null)
        {
            langs.Add(tesseract_.lang);
            for (int i = 0; i < tesseract_.sub_langs_.Count; i++)
            {
                langs.Add(tesseract_.sub_langs_[i].lang);
            }
        }
        return langs;
    }

    // baseapi.cpp: TessBaseAPI::GetAvailableLanguagesAsVector.
    internal List<string> GetAvailableLanguagesAsVector()
    {
        List<string> langs = new List<string>();
        if (tesseract_ != null)
        {
            string[] files = Directory.GetFiles(tesseract_.datadir, "*.traineddata");
            for (int i = 0; i < files.Length; i++)
            {
                langs.Add(Path.GetFileNameWithoutExtension(files[i]));
            }
            string[] sorted = langs.ToArray();
            StdAlgorithms.Sort(sorted.AsSpan(), (a, b) => string.CompareOrdinal(a, b));
            return new List<string>(sorted);
        }
        return langs;
    }

    // baseapi.cpp: TessBaseAPI::SetDebugVariable.
    internal bool SetDebugVariable(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(value);
        return EnsureEngine().Params.SetDebugVariable(name, value);
    }

    // baseapi.cpp: TessBaseAPI::ReadConfigFile.
    internal void ReadConfigFile(string filename)
    {
        ArgumentNullException.ThrowIfNull(filename);
        tesseract_!.Params.ReadConfigFile(filename);
    }

    // baseapi.cpp: TessBaseAPI::ReadDebugConfigFile.
    internal void ReadDebugConfigFile(string filename)
    {
        ArgumentNullException.ThrowIfNull(filename);
        tesseract_!.Params.ReadDebugConfigFile(filename);
    }

    // baseapi.cpp: TessBaseAPI::PrintVariables.
    internal string PrintVariables()
    {
        return tesseract_!.Params.PrintVariables();
    }

    // baseapi.cpp: TessBaseAPI::GetInputImage.
    internal Pix? GetInputImage()
    {
        return tesseract_?.pix_original()?.Pix;
    }

    // baseapi.cpp: TessBaseAPI::GetInputName.
    internal string? GetInputName()
    {
        return input_file_.Length == 0 ? null : input_file_;
    }

    // baseapi.cpp: TessBaseAPI::GetDatapath.
    internal string GetDatapath()
    {
        return tesseract_!.datadir;
    }

    // baseapi.cpp: TessBaseAPI::GetSourceYResolution.
    internal int GetSourceYResolution()
    {
        if (thresholder_ == null)
        {
            return -1;
        }
        return thresholder_.GetSourceYResolution();
    }

    // baseapi.cpp: TessBaseAPI::GetGradient.
    internal float GetGradient()
    {
        return tesseract_!.gradient();
    }

    // baseapi.cpp: TessBaseAPI::TesseractRect.
    internal byte[]? TesseractRect(byte[] imageData, int bytesPerPixel, int bytesPerLine, int left, int top,
                                   int width, int height)
    {
        if (tesseract_ == null || width < 10 || height < 10)
        {
            return null;
        }
        int bitsPerPixel = bytesPerPixel == 0 ? 1 : bytesPerPixel * 8;
        SetImage(imageData, bytesPerLine * 8 / bitsPerPixel, height + top, bytesPerPixel, bytesPerLine);
        SetRectangle(left, top, width, height);
        return GetUTF8TextBytes();
    }

    // baseapi.cpp: TessBaseAPI::IsValidCharacter.
    internal bool IsValidCharacter(string utf8Character)
    {
        ArgumentNullException.ThrowIfNull(utf8Character);
        return tesseract_!.unicharset.contains_unichar(utf8Character);
    }

    // baseapi.cpp: TessBaseAPI::GetUnichar.
    internal string GetUnichar(int unicharId)
    {
        return System.Text.Encoding.UTF8.GetString(tesseract_!.unicharset.id_to_unichar(unicharId));
    }

    // baseapi.cpp: TessBaseAPI::GetDawg.
    internal Dawg? GetDawg(int index)
    {
        if (tesseract_ == null || index >= NumDawgs())
        {
            return null;
        }
        return tesseract_.getDict().GetDawg(index);
    }

    // baseapi.cpp: TessBaseAPI::NumDawgs.
    internal int NumDawgs()
    {
        return tesseract_ == null ? 0 : tesseract_.getDict().NumDawgs();
    }

    // baseapi.cpp: TessBaseAPI::ClearPersistentCache.
    internal static void ClearPersistentCache()
    {
        DawgCache.DeleteUnusedDawgsInAllCaches();
    }

    // baseapi.cpp: TessBaseAPI::SetDictFunc.
    internal void SetDictFunc(LetterIsOkayFunction function)
    {
        if (tesseract_ != null)
        {
            tesseract_.getDict().letter_is_okay_ = function;
        }
    }

    // baseapi.cpp: TessBaseAPI::SetProbabilityInContextFunc.
    internal void SetProbabilityInContextFunc(ProbabilityInContextFunction function)
    {
        if (tesseract_ != null)
        {
            tesseract_.getDict().probability_in_context_ = function;
            for (int i = 0; i < tesseract_.sub_langs_.Count; i++)
            {
                tesseract_.sub_langs_[i].getDict().probability_in_context_ = function;
            }
        }
    }

    // baseapi.h: TessBaseAPI::tesseract.
    internal TessEngine? tesseract()
    {
        return tesseract_;
    }

    // baseapi.h: TessBaseAPI::oem.
    internal OcrEngineMode oem()
    {
        return last_oem_requested_;
    }

    // baseapi.cpp: TessBaseAPI::set_min_orientation_margin.
    internal void set_min_orientation_margin(double margin)
    {
        tesseract_!.min_orientation_margin.SetValue(margin);
    }
}
