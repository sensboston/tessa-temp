// Port of Tesseract 5.5.5 src/ccmain/tessedit.cpp (Tesseract::read_config_file, init_tesseract_lang_data,
// ParseLanguageString, init_tesseract, init_tesseract_internal, end_tesseract) and of CCUtil::main_setup
// (ccutil/ccutil.cpp), for the LSTM build (DISABLED_LEGACY_ENGINE): the engine mode is always
// OEM_LSTM_ONLY, the traineddata is read through TessdataManager, the config and the parameters are read
// from it, the LSTM recognizer and its dictionary are loaded, and the sub-languages are loaded from
// tessedit_load_sublangs and from the + syntax of the language string.
//
// Not ported, and why:
// - The branches under #ifndef DISABLED_LEGACY_ENGINE: the engine mode from the availability of the
//   components and from the oem argument (the oem argument is accepted and has no effect, as upstream
//   in this build), the legacy unicharset and the unichar ambiguities, the ParamsModel of the language
//   model, the params model of the sub-languages, CollectFonts, AssignIds and SetupUniversalFontIds.
// - CCUtil::main_setup on Windows: the lookup of a tessdata directory next to the executable, and the
//   compiled-in TESSDATA_PREFIX: this port has no installed layout. Without argv0 and without a
//   TESSDATA_PREFIX the data directory is "./", as upstream does when TESSDATA_PREFIX was not compiled in.
//
// Notes on fidelity:
// - Parameters are written to and read from the registry of the engine (LstmParams): the global part is
//   shared by the Tesseract objects of the sub-languages (LstmParams(LstmParams)), as the *_VAR parameters
//   of upstream are shared in the process.
// - Messages that upstream prints with tprintf go to TessLog.TPrintf.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Tesseract.Arch;
using Tesseract.CCUtil;
using Tesseract.Lstm;

namespace Tesseract.CCMain;

internal sealed partial class Tesseract
{
    // tessdatamanager.h: kTrainedDataSuffix.
    private const string kTrainedDataSuffix = "traineddata";

    // ccutil.cpp: CCUtil::main_setup.
    // Set location of tessdata and name of image. argv0 is the path to the directory with language files
    // and config files; an actual value is used if not empty, otherwise TESSDATA_PREFIX is used if it
    // exists, else the current directory.
    internal void main_setup(string argv0, string basename)
    {
        imagebasename = basename; // name of image

        string? tessdata_prefix = Environment.GetEnvironmentVariable("TESSDATA_PREFIX");

        // Ignore TESSDATA_PREFIX if there is no matching filesystem entry.
        if (tessdata_prefix != null && !(File.Exists(tessdata_prefix) || Directory.Exists(tessdata_prefix)))
        {
            TessLog.TPrintf("Warning: TESSDATA_PREFIX " + tessdata_prefix + " does not exist, ignore it\n");
            tessdata_prefix = null;
        }

        if (argv0.Length != 0)
        {
            // Use tessdata prefix from the command line.
            datadir = argv0;
        }
        else if (!string.IsNullOrEmpty(tessdata_prefix))
        {
            // Use tessdata prefix from the environment.
            datadir = tessdata_prefix;
        }

        // datadir may still be empty:
        if (datadir.Length == 0)
        {
            datadir = "./";
        }

        // check for missing directory separator
        char lastchar = datadir[datadir.Length - 1];
        if (lastchar != '/' && lastchar != '\\')
        {
            datadir += '/';
        }
    }

    // tessedit.cpp: Tesseract::read_config_file.
    // Read a "config" file containing a set of variable, value pairs. Searches the standard places:
    // tessdata/configs, tessdata/tessconfigs and also accepts a relative or absolute path name.
    internal void read_config_file(string filename, SetParamConstraint constraint)
    {
        string path = datadir;
        path += "configs/";
        path += filename;
        if (File.Exists(path))
        {
            // fopen succeeded.
        }
        else
        {
            path = datadir;
            path += "tessconfigs/";
            path += filename;
            if (File.Exists(path))
            {
                // fopen succeeded.
            }
            else
            {
                path = filename;
            }
        }
        ParamUtils.ReadParamsFile(path, constraint, Params.GlobalParams, Params.MemberParams);
    }

    // tessedit.cpp: Tesseract::init_tesseract_lang_data.
    // Returns false if a unicharset file for the specified language was not found or was invalid.
    // This function initializes TessdataManager. After TessdataManager is no longer needed,
    // TessdataManager::End() should be called.
    // This function sets tessedit_oem_mode to OEM_LSTM_ONLY (the legacy engine is not in this build).
    internal bool init_tesseract_lang_data(string language, OcrEngineMode oem, IReadOnlyList<string>? configs,
                                           IReadOnlyList<string>? vars_vec, IReadOnlyList<string>? vars_values,
                                           bool set_only_non_debug_params, TessdataManager mgr)
    {
        // Set the language data path prefix
        lang = language.Length != 0 ? language : "eng";
        language_data_path_prefix = datadir;
        language_data_path_prefix += lang;
        language_data_path_prefix += ".";
        dict_.Lang = lang;
        dict_.LanguageDataPathPrefix = language_data_path_prefix;

        // Initialize TessdataManager.
        string tessdata_path = language_data_path_prefix + kTrainedDataSuffix;
        if (!mgr.IsLoaded && !mgr.Init(tessdata_path))
        {
            TessLog.TPrintf("Error opening data file " + tessdata_path + "\n");
            TessLog.TPrintf("Please make sure the TESSDATA_PREFIX environment variable is set to your \"tessdata\" directory.\n");
            return false;
        }
        // DISABLED_LEGACY_ENGINE: the engine mode is OEM_LSTM_ONLY.
        tessedit_ocr_engine_mode.SetValue((int)OcrEngineMode.OEM_LSTM_ONLY);

        // If a language specific config file (lang.config) exists, load it in.
        TFile fp = new TFile();
        if (mgr.GetComponent(TessdataType.TESSDATA_LANG_CONFIG, fp))
        {
            ParamUtils.ReadParamsFromFp(SetParamConstraint.None, fp, Params.GlobalParams, Params.MemberParams);
        }

        SetParamConstraint set_params_constraint =
            set_only_non_debug_params ? SetParamConstraint.NonDebugOnly : SetParamConstraint.None;
        // Load tesseract variables from config files. This is done after loading
        // language-specific variables from [lang].traineddata file, so that custom
        // config files can override values in [lang].traineddata file.
        if (configs != null)
        {
            for (int i = 0; i < configs.Count; ++i)
            {
                read_config_file(configs[i], set_params_constraint);
            }
        }

        // Set params specified in vars_vec (done after setting params from config
        // files, so that params in vars_vec can override those from files).
        if (vars_vec != null && vars_values != null)
        {
            for (int i = 0; i < vars_vec.Count; ++i)
            {
                if (!ParamUtils.SetParam(vars_vec[i], vars_values[i], set_params_constraint, Params.GlobalParams,
                                         Params.MemberParams))
                {
                    TessLog.TPrintf("Warning: The parameter '" + vars_vec[i] + "' was not found.\n");
                }
            }
        }

        if (!tessedit_write_params_to_file.Empty())
        {
            try
            {
                string dumped = ParamUtils.PrintParamsToString(Params.GlobalParams, Params.MemberParams);
                File.WriteAllBytes(tessedit_write_params_to_file.CStr(), Encoding.UTF8.GetBytes(dumped));
            }
            catch (IOException)
            {
                TessLog.TPrintf("Failed to open " + tessedit_write_params_to_file.CStr() + " for writing params.\n");
            }
            catch (UnauthorizedAccessException)
            {
                TessLog.TPrintf("Failed to open " + tessedit_write_params_to_file.CStr() + " for writing params.\n");
            }
        }

        // If we are only loading the config file (and so not planning on doing any
        // recognition) then there's nothing else do here.
        if (tessedit_init_config_only)
        {
            return true;
        }

        // The various OcrEngineMode settings (see tesseract/publictypes.h) determine
        // which engine-specific data files need to be loaded. If LSTM_ONLY is
        // requested, the base Tesseract files are *Not* required.
        // The kernels for the weights of this network are chosen here, from the final value of the parameter dotproduct
        // (after the config files and the variables). Upstream selects them process wide in SIMDDetect::Update().
        KernelSet kernels = Params.UpdateDotProduct();
        if (tessedit_ocr_engine_mode.Value == (int)OcrEngineMode.OEM_LSTM_ONLY)
        {
            if (mgr.IsComponentAvailable(TessdataType.TESSDATA_LSTM))
            {
                lstm_recognizer_ = new LSTMRecognizer();
                if (!lstm_recognizer_.Load(Params.MemberParams, lstm_use_matrix ? language : string.Empty, mgr, kernels))
                {
                    lstm_recognizer_ = null;
                    TessLog.TPrintf("Error: Failed to load the LSTM model from " + tessdata_path + "\n");
                    return false;
                }
            }
            else
            {
                // The legacy engine is compiled out, so we cannot fall back to it.
                // Returning false here propagates a load failure to init_tesseract,
                // which logs "Failed loading language '%s'" and skips this language.
                TessLog.TPrintf("Error: LSTM requested, but not present in " + tessdata_path +
                                "; the legacy engine is disabled in this build, so there is no fallback.\n");
                return false;
            }
        }

        // Load the unicharset
        if (tessedit_ocr_engine_mode.Value == (int)OcrEngineMode.OEM_LSTM_ONLY)
        {
            // Avoid requiring a unicharset when we aren't running base tesseract.
            unicharset.CopyFrom(lstm_recognizer_!.GetUnicharset());
        }
        if (unicharset.size() > UNICHARSET.MaxNumClasses)
        {
            TessLog.TPrintf("Error: Size of unicharset is greater than MAX_NUM_CLASSES\n");
            return false;
        }
        right_to_left_ = unicharset.major_right_to_left();
        return true;
    }

    // tessedit.cpp: IsStrInList.
    // Helper returns true if the given string is in the vector of strings.
    private static bool IsStrInList(string str, List<string> str_list)
    {
        foreach (string i in str_list)
        {
            if (i == str)
            {
                return true;
            }
        }
        return false;
    }

    // tessedit.cpp: Tesseract::ParseLanguageString.
    // Parse a string of the form [~]<lang>[+[~]<lang>]*. Langs with no prefix get appended to to_load,
    // provided they are not in there already. Langs with ~ prefix get appended to not_to_load, provided
    // they are not in there already.
    internal void ParseLanguageString(string lang_str, List<string> to_load, List<string> not_to_load)
    {
        string remains = lang_str;
        // Look whether the model file uses a prefix which must be applied to
        // included model files as well.
        string prefix = string.Empty;
        int found = lang.LastIndexOf('/');
        if (found >= 0)
        {
            // A prefix was found.
            prefix = lang.Substring(0, found + 1);
        }

        while (remains.Length != 0)
        {
            // Find the start of the lang code and which vector to add to.
            int start = 0;
            while (start < remains.Length && remains[start] == '+')
            {
                ++start;
            }
            List<string> target = to_load;
            if (start < remains.Length && remains[start] == '~')
            {
                target = not_to_load;
                ++start;
            }
            // Find the index of the end of the lang code in string start.
            int end = remains.Length - start;
            int plus = remains.IndexOf('+', start);
            if (plus >= 0 && plus - start < end)
            {
                end = plus - start;
            }
            string lang_code = remains.Substring(start, end);
            string next = remains.Substring(start + end);
            remains = next;
            lang_code = prefix + lang_code;
            // Check whether lang_code is already in the target vector and add.
            if (!IsStrInList(lang_code, target))
            {
                target.Add(lang_code);
            }
        }
    }

    // tessedit.cpp: Tesseract::init_tesseract.
    // Initialize for potentially a set of languages defined by the language string and recursively any
    // additional languages required by any language traineddata file (via tessedit_load_sublangs in its
    // config) that is loaded. arg0 is the datapath for the tessdata directory. See
    // init_tesseract_internal for remaining args. Returns 0 on success and -1 when no language could be
    // loaded.
    internal int init_tesseract(string arg0, string textbase, string language, OcrEngineMode oem,
                                IReadOnlyList<string>? configs, IReadOnlyList<string>? vars_vec,
                                IReadOnlyList<string>? vars_values, bool set_only_non_debug_params,
                                TessdataManager mgr)
    {
        List<string> langs_to_load = new List<string>();
        List<string> langs_not_to_load = new List<string>();
        ParseLanguageString(language, langs_to_load, langs_not_to_load);

        foreach (Tesseract old_lang in sub_langs_)
        {
            old_lang.Dispose();
        }
        // Set the basename, compute the data directory.
        main_setup(arg0, textbase);
        sub_langs_.Clear();

        // Find the first loadable lang and load into this.
        // Add any languages that this language requires
        bool loaded_primary = false;
        // Load the rest into sub_langs_.
        // WARNING: A range based for loop does not work here because langs_to_load
        // might be changed in the loop when a new submodel is found.
        for (int lang_index = 0; lang_index < langs_to_load.Count; ++lang_index)
        {
            string lang_to_load = langs_to_load[lang_index];
            if (!IsStrInList(lang_to_load, langs_not_to_load))
            {
                string lang_str = lang_to_load;
                Tesseract tess_to_init;
                if (!loaded_primary)
                {
                    tess_to_init = this;
                }
                else
                {
                    tess_to_init = new Tesseract(new LstmParams(Params));
                    tess_to_init.main_setup(arg0, textbase);
                }

                int result = tess_to_init.init_tesseract_internal(textbase, lang_str, oem, configs, vars_vec,
                                                                  vars_values, set_only_non_debug_params, mgr);
                // Forget that language, but keep any reader we were given.
                mgr.Clear();

                if (!loaded_primary)
                {
                    if (result < 0)
                    {
                        TessLog.TPrintf("Failed loading language '" + lang_str + "'\n");
                    }
                    else
                    {
                        ParseLanguageString(tess_to_init.tessedit_load_sublangs.CStr(), langs_to_load, langs_not_to_load);
                        loaded_primary = true;
                    }
                }
                else
                {
                    if (result < 0)
                    {
                        TessLog.TPrintf("Failed loading language '" + lang_str + "'\n");
                    }
                    else
                    {
                        sub_langs_.Add(tess_to_init);
                        // Add any languages that this language requires
                        ParseLanguageString(tess_to_init.tessedit_load_sublangs.CStr(), langs_to_load, langs_not_to_load);
                    }
                }
            }
        }
        if (!loaded_primary && langs_to_load.Count != 0)
        {
            TessLog.TPrintf("Tesseract couldn't load any languages!\n");
            return -1; // Couldn't load any language!
        }
        return 0;
    }

    // tessedit.cpp: Tesseract::init_tesseract_internal.
    // Common initialization for a single language. textbase is an optional output file basename (used
    // only for training), language is the language code to load, oem controls which engine(s) will
    // operate on the image, configs is the list of config filenames to load variables from (may be
    // null), vars_vec is an optional vector of variables to set and vars_values the corresponding values.
    // If set_only_non_debug_params is true, only params that do not contain "debug" in the name will be
    // set.
    internal int init_tesseract_internal(string textbase, string language, OcrEngineMode oem,
                                         IReadOnlyList<string>? configs, IReadOnlyList<string>? vars_vec,
                                         IReadOnlyList<string>? vars_values, bool set_only_non_debug_params,
                                         TessdataManager mgr)
    {
        if (!init_tesseract_lang_data(language, oem, configs, vars_vec, vars_values, set_only_non_debug_params, mgr))
        {
            return -1;
        }
        if (tessedit_init_config_only)
        {
            return 0;
        }
        // If only LSTM will be used, skip loading Tesseract classifier's
        // pre-trained templates and dictionary.
        bool init_tesseract = tessedit_ocr_engine_mode.Value != (int)OcrEngineMode.OEM_LSTM_ONLY;
        if (!program_editup(textbase, init_tesseract ? mgr : null, init_tesseract ? mgr : null))
        {
            return -1;
        }
        return 0; // Normal exit
    }

    // tessedit.cpp: Tesseract::end_tesseract.
    internal void end_tesseract()
    {
        end_recog();
    }
}
