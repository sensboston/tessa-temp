// Port of the remaining non-renderer TessBaseAPI members from Tesseract 5.5.5 src/api/baseapi.cpp.
//
// Not ported yet, and why:
// - GetRegions, GetTextlines, GetStrips, GetWords, GetConnectedComponents and GetComponentImages need
//   the Boxa/Pixa Leptonica API, which is not exposed by Leptonica.Managed (the layout iterator pieces
//   are implemented in PageIterator).
// - GetBoxText and GetUNLVText need the legacy box/UNLV result formatters, which are not ported.
// - ProcessPages, ProcessPage and their file-list and multipage-TIFF helpers need the upstream file
//   reader and the renderer lifecycle; these are not ported yet.
// - GetBlockTextOrientations requires layout orientation produced by AutoPageSeg, which is not
//   implemented for PSM_AUTO and related modes (M4.17).
// - ClearPersistentCache requires Dict::GlobalDawgCache, which the managed Dict intentionally does
//   not share process-wide (CCStruct/Dict.cs, architecture section 10).
// - PrintFontsTable is under #ifndef DISABLED_LEGACY_ENGINE. DetectOrientationScript, DetectOS,
//   GetOsdText, AdaptToWordStr and ClearAdaptiveClassifier are legacy-engine-only. SetDictFunc and
//   SetProbabilityInContextFunc expose legacy callbacks and are not part of the managed LSTM API.
// - ScrollView output methods are omitted.
//
// Methods below preserve the upstream baseapi.cpp function names. Complex image-component output,
// box output and multipage processing are being ported in subsequent sections of this file.

using System;
using System.Collections.Generic;
using System.IO;
using Leptonica;
using Tesseract.CCMain;
using Tesseract.CCStruct;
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
        if (tesseract_ == null)
        {
            return;
        }
        tesseract_.Params.ReadConfigFile(filename);
    }

    // baseapi.cpp: TessBaseAPI::ReadDebugConfigFile.
    internal void ReadDebugConfigFile(string filename)
    {
        ArgumentNullException.ThrowIfNull(filename);
        if (tesseract_ == null)
        {
            return;
        }
        tesseract_.Params.ReadDebugConfigFile(filename);
    }

    // baseapi.cpp: TessBaseAPI::PrintVariables.
    internal string PrintVariables()
    {
        if (tesseract_ == null)
        {
            return string.Empty;
        }
        return tesseract_.Params.PrintVariables();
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
    internal string? GetDatapath()
    {
        return tesseract_?.datadir;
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
}
