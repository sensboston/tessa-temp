// Port of Tesseract 5.5.5 src/lstm/lstmrecognizer.h and src/lstm/lstmrecognizer.cpp
// (M1.5: the loading part. The recognizer loads the network graph, the unicharset and the
// recoder from a traineddata file. M1.8: recognition down to the network outputs and the
// decoding of labels to text).
//
// Ported: TrainingFlags, the default constructor, NumOutputs, NumInputs,
// training_iteration, sample_iteration, learning_rate, OutputLossType, SimpleTextOutput,
// IsIntMode, IntInput (with FirstWeightsAreFullyConnected), IsRecoding, IsTensorFlow,
// EnumerateLayers, GetLayer, GetLayerLearningRate, GetNetwork (the network string),
// GetAdamBeta, GetMomentum, GetUnicharset, GetRecoder, null_char, Load (without the
// dictionary), DeSerialize, LoadCharsets, LoadRecoder; M1.8: SetRandomSeed, scratch_space_,
// OutputStats, RecognizeLine (the overload that returns the inputs and the outputs, with the
// invert logic and the re-invert pass), RecognizeLine (the overload that returns words, up to
// the outputs), LabelsFromOutputs, LabelsViaSimpleText, DecodeLabels, DecodeLabel,
// DecodeSingleLabel.
//
// M2.6: LoadDictionary, GetDict, dict_ and search_ (RecodeBeamSearch), LabelsViaReEncode,
// and RecognizeLine(image_data, invert_threshold, debug, worst_dict_cert, line_box, words, ...)
// down to the beam search (RecognizeLineToBeam).
//
// Not ported:
// (M2.6 words: RecognizeLine(image_data, invert_threshold, debug, worst_dict_cert, line_box, words, ...)
// is complete: it calls ExtractBestPathAsWords and fills CTC_symbol_choices, segmented_timesteps and
// timesteps of the words in lstm_choice_mode.)
// - Dict::GlobalDawgCache: LoadDictionary gives the dictionary a private cache.
// - The debug block at the end of RecognizeLine (LabelsFromOutputs, DisplayForward,
//   DebugActivationPath): debug output only, GRAPHICS_DISABLED display and tprintf.
// - Training: the constructor with a language data path prefix (ccutil_ is reduced to the
//   unicharset), Serialize, SetIteration, ConvertToInt, ScaleLearningRate,
//   ScaleLayerLearningRate, SetLearningRate, SetLayerLearningRate.
// - DisplayForward, DisplayLSTMOutput, DebugActivationPath, DebugActivationRange and
//   debug_win_: GRAPHICS_DISABLED debug display.
using System;
using System.Collections.Generic;
using Leptonica;
using Tesseract.Arch;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using DictClass = Tesseract.Dict.Dict;

namespace Tesseract.Lstm;

/// <summary>lstmrecognizer.h: TrainingFlags. Enum indicating training mode control flags.</summary>
internal enum TrainingFlags
{
    TF_INT_MODE = 1,
    TF_COMPRESS_UNICHARSET = 64,
}

/// <summary>lstmrecognizer.h: LSTMRecognizer. Top-level line recognizer class for LSTM-based networks.</summary>
internal sealed class LSTMRecognizer
{
    // lstmrecognizer.h: network_. The network hierarchy.
    private Network? network_;

    // lstmrecognizer.h: ccutil_.unicharset. The unicharset. Only the unicharset element is
    // serialized.
    private readonly UNICHARSET unicharset_ = new UNICHARSET();

    // lstmrecognizer.h: recoder_. For backward compatibility, recoder_ is serialized iff
    // training_flags_ & TF_COMPRESS_UNICHARSET. Further encode/decode ccutil_.unicharset's
    // ids to simplify the unicharset.
    private readonly UnicharCompress recoder_ = new UnicharCompress();

    // ==Training parameters that are serialized to provide a record of them.==
    // lstmrecognizer.h: network_str_.
    private string network_str_ = string.Empty;

    // lstmrecognizer.h: training_flags_. Flags used to determine the training method of
    // the network. See enum TrainingFlags above.
    private int training_flags_;

    // lstmrecognizer.h: training_iteration_. Number of actual backward training steps used.
    private int training_iteration_;

    // lstmrecognizer.h: sample_iteration_. Index into training sample set.
    // sample_iteration >= training_iteration_.
    private int sample_iteration_;

    // lstmrecognizer.h: null_char_. Index in softmax of null character. May take the value
    // UNICHAR_BROKEN or ccutil_.unicharset.size(). Must be smaller than the number of
    // outputs of the network, as it is used as an index into the softmax output; a model
    // with an out-of-range value is rejected when it is loaded.
    private int null_char_;

    // lstmrecognizer.h: learning_rate_ and momentum_. Learning rate and momentum
    // multipliers of deltas in backprop.
    private float learning_rate_;
    private float momentum_;

    // lstmrecognizer.h: adam_beta_. Smoothing factor for 2nd moment of gradients.
    private float adam_beta_;

    // === NOT SERIALIZED.
    // lstmrecognizer.h: randomizer_.
    private readonly TRand randomizer_ = new TRand();

    // lstmrecognizer.h: scratch_space_. Reusable scratch space for the forward pass.
    private readonly NetworkScratch scratch_space_ = new NetworkScratch();

    // lstmrecognizer.h: dict_. The dictionary used by the beam search (null without a dictionary).
    private DictClass? dict_;

    // The parameters that Dict registers (upstream: ccutil_.params()).
    private LstmParams? dictParams_;

    // lstmrecognizer.h: search_. The beam search, made on first use.
    private RecodeBeamSearch? search_;

    // lstmrecognizer.cpp: kDictRatio and kCertOffset, the arguments of the beam search of the
    // first RecognizeLine overload (M2.6).
    internal const double kDictRatio = 2.25;
    internal const double kCertOffset = -0.085;

    // lstmrecognizer.cpp: LSTMRecognizer::LSTMRecognizer().
    internal LSTMRecognizer()
    {
        scratch_space_.Randomizer = randomizer_;
        network_ = null;
        training_flags_ = 0;
        training_iteration_ = 0;
        sample_iteration_ = 0;
        null_char_ = (int)SpecialUnicharCodes.UNICHAR_BROKEN;
        learning_rate_ = 0.0f;
        momentum_ = 0.0f;
        adam_beta_ = 0.0f;
    }

    // GetNetworkObject from the oracle dump patch (oracle/patches/0001-tess-dump.patch):
    // the loaded network, for the callers that walk the graph.
    internal Network GetNetworkObject() => network_ ?? throw new InvalidOperationException("No network is loaded.");

    // lstmrecognizer.h: NumOutputs().
    internal int NumOutputs() => GetNetworkObject().NumOutputs();

    // lstmrecognizer.h: training_iteration(). Return the training iterations.
    internal int TrainingIteration => training_iteration_;

    // lstmrecognizer.h: sample_iteration(). Return the sample iterations.
    internal int SampleIteration => sample_iteration_;

    // lstmrecognizer.h: learning_rate(). Return the learning rate.
    internal float LearningRate => learning_rate_;

    // lstmrecognizer.h: training_flags_, read access for the tests.
    internal int TrainingFlagsValue => training_flags_;

    // lstmrecognizer.h: OutputLossType().
    internal LossType OutputLossType()
    {
        if (network_ == null)
        {
            return LossType.LT_NONE;
        }
        StaticShape shape = new StaticShape();
        shape = network_.OutputShape(shape);
        return shape.loss_type;
    }

    // lstmrecognizer.h: SimpleTextOutput().
    internal bool SimpleTextOutput() => OutputLossType() == LossType.LT_SOFTMAX;

    // lstmrecognizer.h: IsIntMode().
    internal bool IsIntMode() => (training_flags_ & (int)TrainingFlags.TF_INT_MODE) != 0;

    // lstmrecognizer.cpp: FirstWeightsAreFullyConnected. Helper looks for the first layer
    // with weights below the given network. Returns 1 if it is a fully connected layer, 0
    // if it is something else and -1 if there is no layer with weights.
    private static int FirstWeightsAreFullyConnected(Network network)
    {
        switch (network.Type)
        {
            case NetworkType.NT_INPUT:
            case NetworkType.NT_CONVOLVE:
            case NetworkType.NT_MAXPOOL:
            case NetworkType.NT_RECONFIG:
                // These layers only copy or rearrange their input.
                return -1;
            case NetworkType.NT_SERIES:
                foreach (Network layer in ((Plumbing)network).Stack)
                {
                    int result = FirstWeightsAreFullyConnected(layer);
                    if (result >= 0)
                    {
                        return result;
                    }
                }
                return -1;
            case NetworkType.NT_LOGISTIC:
            case NetworkType.NT_POSCLIP:
            case NetworkType.NT_SYMCLIP:
            case NetworkType.NT_TANH:
            case NetworkType.NT_RELU:
            case NetworkType.NT_LINEAR:
            case NetworkType.NT_SOFTMAX:
            case NetworkType.NT_SOFTMAX_NO_CTC:
                return 1;
            default:
                return 0;
        }
    }

    // lstmrecognizer.cpp: LSTMRecognizer::IntInput. Returns true if the image has to be
    // converted to int8 for the network. The pixel values are scaled with estimates for
    // black and white, so many pixels are outside of the range [-1, 1], and the int8
    // conversion clips them. A model is trained with the unclipped float values, therefore
    // an int model reads the image as float, too, if its first layer with weights is a
    // fully connected layer, which can use a float input with int weights.
    internal bool IntInput()
    {
        return IsIntMode() && FirstWeightsAreFullyConnected(GetNetworkObject()) != 1;
    }

    // lstmrecognizer.h: IsRecoding(). True if recoder_ is active to re-encode text to a
    // smaller space.
    internal bool IsRecoding() => (training_flags_ & (int)TrainingFlags.TF_COMPRESS_UNICHARSET) != 0;

    // lstmrecognizer.h: IsTensorFlow(). Returns true if the network is a TensorFlow network.
    internal bool IsTensorFlow() => GetNetworkObject().Type == NetworkType.NT_TENSORFLOW;

    // lstmrecognizer.h: EnumerateLayers(). Returns a vector of layer ids that can be passed
    // to other layer functions to access a specific layer.
    internal List<string> EnumerateLayers()
    {
        if (network_ == null || network_.Type != NetworkType.NT_SERIES)
        {
            throw new TessErrorException("ASSERT_HOST(network_ != nullptr && network_->type() == NT_SERIES) in LSTMRecognizer::EnumerateLayers");
        }
        Series series = (Series)network_;
        List<string> layers = new List<string>();
        series.EnumerateLayers(null, layers);
        return layers;
    }

    // lstmrecognizer.h: GetLayer(). Returns a specific layer from its id (from
    // EnumerateLayers).
    internal Network? GetLayer(string id)
    {
        if (network_ == null || network_.Type != NetworkType.NT_SERIES)
        {
            throw new TessErrorException("ASSERT_HOST(network_ != nullptr && network_->type() == NT_SERIES) in LSTMRecognizer::GetLayer");
        }
        if (id.Length <= 1 || id[0] != ':')
        {
            throw new TessErrorException("ASSERT_HOST(id.length() > 1 && id[0] == ':') in LSTMRecognizer::GetLayer");
        }
        Series series = (Series)network_;
        return series.GetLayer(id.Substring(1));
    }

    // lstmrecognizer.h: GetLayerLearningRate(). Returns the learning rate of the layer from
    // its id.
    internal float GetLayerLearningRate(string id)
    {
        if (network_ == null || network_.Type != NetworkType.NT_SERIES)
        {
            throw new TessErrorException("ASSERT_HOST(network_ != nullptr && network_->type() == NT_SERIES) in LSTMRecognizer::GetLayerLearningRate");
        }
        if (network_.TestFlag(NetworkFlags.NF_LAYER_SPECIFIC_LR))
        {
            if (id.Length <= 1 || id[0] != ':')
            {
                throw new TessErrorException("ASSERT_HOST(id.length() > 1 && id[0] == ':') in LSTMRecognizer::GetLayerLearningRate");
            }
            Series series = (Series)network_;
            return series.LayerLearningRate(id.Substring(1));
        }
        else
        {
            return learning_rate_;
        }
    }

    // lstmrecognizer.h: GetNetwork(). Return the network string.
    internal string GetNetwork() => network_str_;

    // lstmrecognizer.h: GetAdamBeta(). Return the adam beta.
    internal float GetAdamBeta() => adam_beta_;

    // lstmrecognizer.h: GetMomentum(). Return the momentum.
    internal float GetMomentum() => momentum_;

    // lstmrecognizer.h: GetUnicharset(). Provides access to the UNICHARSET that this
    // classifier works with.
    internal UNICHARSET GetUnicharset() => unicharset_;

    // lstmrecognizer.h: GetRecoder(). Provides access to the UnicharCompress that this
    // classifier works with.
    internal UnicharCompress GetRecoder() => recoder_;

    // lstmrecognizer.h: NumInputs(). Accessors for textline image normalization.
    internal int NumInputs() => GetNetworkObject().NumInputs();

    // lstmrecognizer.h: null_char(). Return the null char index.
    internal int NullChar => null_char_;

    // lstmrecognizer.cpp: LSTMRecognizer::Load. Loads a model from mgr, including the
    // dictionary only if lang is not null. The dictionary (LoadDictionary) is M2.2: until
    // then a non-empty lang is rejected rather than loaded without its dictionary.
    internal bool Load(ParamsVectors? params_, string lang, TessdataManager mgr, KernelSet? kernels = null)
    {
        TFile fp = new TFile();
        if (!mgr.GetComponent(TessdataType.TESSDATA_LSTM, fp))
        {
            return false;
        }
        if (!DeSerialize(mgr, fp, kernels))
        {
            return false;
        }
        // Recoded codes are used as indices into the network softmax output
        // (top_n_flags_/outputs), sized to the network output count. The recoder is
        // loaded independently of the network, so tie it to that count: a corrupt
        // model with a code range wider than the softmax would index out of bounds
        // during beam search. This covers both the recoding and the pass-through
        // recoder.
        //
        // It applies only when the network actually has a softmax to index into;
        // a zero-output network has no softmax array, so the recoder's code range
        // cannot point out of bounds and the check is skipped.
        Network network = GetNetworkObject();
        if (network.NumOutputs() > 0 && recoder_.code_range() > network.NumOutputs())
        {
            TessLog.TPrintf("Error: recoder code range " + Network.I(recoder_.code_range()) +
                            " exceeds network output count " + Network.I(network.NumOutputs()) + "\n");
            return false;
        }
        if (lang.Length == 0)
        {
            return true;
        }
        // Allow it to run without a dictionary.
        LoadDictionary(params_, lang, mgr);
        return true;
    }

    // lstmrecognizer.h: GetDict(). Provides access to the Dict that this classifier works with.
    internal DictClass? GetDict() => dict_;

    // lstmrecognizer.cpp: LSTMRecognizer::LoadDictionary. Loads the dictionary of the language from the
    // model. The member parameters of Dict (user words and patterns files and the load flags) live in a
    // LstmParams of the recognizer, as upstream registers them in its ccutil_; params_ (may be null) is the
    // set of parameters whose values the four user_* parameters take (upstream dereferences it, so a
    // caller there always passes one). The global dawg cache of upstream is not ported: the dictionary
    // makes its own cache (Dict.SetupForLoad(null)).
    internal bool LoadDictionary(ParamsVectors? params_, string lang, TessdataManager mgr)
    {
        dict_ = null;
        search_ = null;
        dictParams_ = new LstmParams();
        DictClass dict = new DictClass(unicharset_, dictParams_.MemberParams, lang);
        if (params_ != null)
        {
            dict.user_words_file.ResetFrom(params_);
            dict.user_words_suffix.ResetFrom(params_);
            dict.user_patterns_file.ResetFrom(params_);
            dict.user_patterns_suffix.ResetFrom(params_);
        }
        dict.SetupForLoad(null);
        dict.LoadLSTM(lang, mgr);
        if (dict.FinishLoad())
        {
            dict_ = dict;
            return true; // Success.
        }
        TessLog.TPrintf("Failed to load any lstm-specific dictionaries for lang " + lang + "!!\n");
        dict.Dispose();
        return false;
    }

    // lstmrecognizer.cpp: LSTMRecognizer::DeSerialize. Reads from the given file. Returns
    // false in case of error. If mgr contains a unicharset and recoder, then they are taken
    // from there, otherwise, they are part of the serialization in fp.
    internal bool DeSerialize(TessdataManager? mgr, TFile fp, KernelSet? kernels = null)
    {
        network_ = Network.CreateFromFile(fp, kernels);
        if (network_ == null)
        {
            return false;
        }
        bool include_charsets = mgr == null || !mgr.IsComponentAvailable(TessdataType.TESSDATA_LSTM_RECODER) ||
                                !mgr.IsComponentAvailable(TessdataType.TESSDATA_LSTM_UNICHARSET);
        if (include_charsets && !unicharset_.load_from_file(fp, false))
        {
            return false;
        }
        if (!fp.DeSerialize(out network_str_))
        {
            return false;
        }
        if (!fp.DeSerialize(out training_flags_))
        {
            return false;
        }
        if (!fp.DeSerialize(out training_iteration_))
        {
            return false;
        }
        if (!fp.DeSerialize(out sample_iteration_))
        {
            return false;
        }
        if (!fp.DeSerialize(out null_char_))
        {
            return false;
        }
        // null_char_ is used as an index into the network softmax output
        // (top_n_flags_/outputs), so it must lie within the output range. A
        // corrupt or malicious model may store a negative or oversized value,
        // which would index out of bounds during recognition, so reject it here.
        if (null_char_ < 0 || null_char_ >= network_.NumOutputs())
        {
            TessLog.TPrintf("Error: null_char " + Network.I(null_char_) + " out of range for network with " +
                            Network.I(network_.NumOutputs()) + " outputs\n");
            return false;
        }
        if (!fp.DeSerialize(out adam_beta_))
        {
            return false;
        }
        if (!fp.DeSerialize(out learning_rate_))
        {
            return false;
        }
        if (!fp.DeSerialize(out momentum_))
        {
            return false;
        }
        if (include_charsets && !LoadRecoder(fp))
        {
            return false;
        }
        if (!include_charsets && !LoadCharsets(mgr!))
        {
            return false;
        }
        network_.CacheXScaleFactor(network_.XScaleFactor());
        return true;
    }

    // lstmrecognizer.cpp: LSTMRecognizer::LoadCharsets. Loads the charsets from mgr.
    internal bool LoadCharsets(TessdataManager mgr)
    {
        TFile fp = new TFile();
        if (!mgr.GetComponent(TessdataType.TESSDATA_LSTM_UNICHARSET, fp))
        {
            return false;
        }
        if (!unicharset_.load_from_file(fp, false))
        {
            return false;
        }
        if (!mgr.GetComponent(TessdataType.TESSDATA_LSTM_RECODER, fp))
        {
            return false;
        }
        if (!LoadRecoder(fp))
        {
            return false;
        }
        return true;
    }

    // lstmrecognizer.cpp: LSTMRecognizer::LoadRecoder. Loads the Recoder.
    internal bool LoadRecoder(TFile fp)
    {
        if (IsRecoding())
        {
            if (!recoder_.DeSerialize(fp))
            {
                return false;
            }
            RecodedCharID code = new RecodedCharID();
            recoder_.EncodeUnichar((uint)SpecialUnicharCodes.UNICHAR_SPACE, code);
            if (code[0] != (int)SpecialUnicharCodes.UNICHAR_SPACE)
            {
                TessLog.TPrintf("Space was garbled in recoding!!\n");
                return false;
            }
        }
        else
        {
            recoder_.SetupPassThrough(GetUnicharset());
            training_flags_ |= (int)TrainingFlags.TF_COMPRESS_UNICHARSET;
        }
        return true;
    }

    // lstmrecognizer.h: SetRandomSeed. Sets the random seed from the sample_iteration_.
    private void SetRandomSeed()
    {
        long seed = (long)sample_iteration_ * 0x10000001L;
        randomizer_.set_seed(unchecked((ulong)seed));
        randomizer_.IntRand();
    }

    // lstmrecognizer.cpp: RecognizeLine, first overload. Recognizes the line image, contained
    // within image_data, returning the ratings matrix and matching box_word for each WERD_RES
    // in the output.
    internal void RecognizeLine(ImageData image_data, float invert_threshold, bool debug, double worst_dict_cert,
                                TBOX line_box, PointerVector<WERD_RES> words, int lstm_choice_mode,
                                int lstm_choice_amount)
    {
        if (!RecognizeLineToBeam(image_data, invert_threshold, debug, worst_dict_cert, lstm_choice_mode,
                                 out NetworkIO outputs, out float scale_factor))
        {
            return;
        }
        RecodeBeamSearch search = search_!;
        search.ExtractBestPathAsWords(line_box, scale_factor, debug, GetUnicharset(), words);
        if (lstm_choice_mode != 0)
        {
            search.extractSymbolChoices(GetUnicharset());
            for (int i = 0; i < lstm_choice_amount; ++i)
            {
                search.DecodeSecondaryBeams(outputs, kDictRatio, kCertOffset, worst_dict_cert, GetUnicharset());
                search.extractSymbolChoices(GetUnicharset());
            }
            search.segmentTimestepsByCharacters();
            uint char_it = 0;
            for (int i = 0; i < words.size(); ++i)
            {
                WERD_RES word = words[i]!;
                // The same segments as word.segmented_timesteps, in the type of the beam search.
                List<List<List<RecodeBeamSearch.Choice>>> word_segments = new List<List<List<RecodeBeamSearch.Choice>>>();
                for (int j = 0; j < word.end; ++j)
                {
                    if (char_it < search.ctc_choices.Count)
                    {
                        word.CTC_symbol_choices.Add(ToPairs(search.ctc_choices[(int)char_it]));
                    }
                    if (char_it < search.segmentedTimesteps.Count)
                    {
                        word.segmented_timesteps.Add(ToPairs(search.segmentedTimesteps[(int)char_it]));
                        word_segments.Add(search.segmentedTimesteps[(int)char_it]);
                    }
                    ++char_it;
                }
                word.timesteps = ToPairs(RecodeBeamSearch.combineSegmentedTimesteps(word_segments));
            }
            search.segmentedTimesteps.Clear();
            search.ctc_choices.Clear();
            search.excludedUnichars.Clear();
        }
    }

    // The vectors of pair<const char *, float> of WERD_RES hold the Choice entries of the beam search.
    private static List<(byte[] first, float second)> ToPairs(List<RecodeBeamSearch.Choice> choices)
    {
        List<(byte[] first, float second)> pairs = new List<(byte[] first, float second)>(choices.Count);
        foreach (RecodeBeamSearch.Choice choice in choices)
        {
            pairs.Add((choice.Character, choice.Value));
        }
        return pairs;
    }

    private static List<List<(byte[] first, float second)>> ToPairs(List<List<RecodeBeamSearch.Choice>> segment)
    {
        List<List<(byte[] first, float second)>> pairs = new List<List<(byte[] first, float second)>>(segment.Count);
        foreach (List<RecodeBeamSearch.Choice> timestep in segment)
        {
            pairs.Add(ToPairs(timestep));
        }
        return pairs;
    }

    // The part of the first RecognizeLine overload of upstream before ExtractBestPathAsWords: runs the
    // network on the line image and decodes the outputs with the beam search (search_ made on first use,
    // excludedUnichars cleared, Decode with kDictRatio, kCertOffset and worst_dict_cert). Returns false when
    // the network could not run (upstream returns without words). outputs and scale_factor are the results
    // of the second overload. The beam search stays in this recognizer: GetSearch() gives access to it, so a
    // caller can extract the best path.
    internal bool RecognizeLineToBeam(ImageData image_data, float invert_threshold, bool debug,
                                      double worst_dict_cert, int lstm_choice_mode, out NetworkIO outputs,
                                      out float scale_factor)
    {
        outputs = new NetworkIO();
        NetworkIO inputs = new NetworkIO();
        if (!RecognizeLine(image_data, invert_threshold, debug, false, false, out scale_factor, inputs, outputs))
        {
            return false;
        }
        DecodeOutputs(outputs, worst_dict_cert, lstm_choice_mode);
        return true;
    }

    // lstmrecognizer.cpp: the lines of RecognizeLine (first overload) that make search_ when it is null,
    // clear its excludedUnichars and decode the outputs with the dictionary ratio and certainty offset.
    internal RecodeBeamSearch DecodeOutputs(NetworkIO outputs, double worst_dict_cert, int lstm_choice_mode)
    {
        search_ ??= new RecodeBeamSearch(recoder_, null_char_, SimpleTextOutput(), dict_);
        search_.excludedUnichars.Clear();
        search_.Decode(outputs, kDictRatio, kCertOffset, worst_dict_cert, GetUnicharset(), lstm_choice_mode);
        return search_;
    }

    // The beam search of this recognizer (search_), null until the first decode.
    internal RecodeBeamSearch? GetSearch() => search_;

    // lstmrecognizer.cpp: LSTMRecognizer::OutputStats. Helper computes min and mean best
    // results in the output.
    internal void OutputStats(NetworkIO outputs, out float min_output, out float mean_output, out float sd)
    {
        const int kOutputScale = sbyte.MaxValue;
        STATS stats = new STATS(0, kOutputScale);
        for (int t = 0; t < outputs.Width(); ++t)
        {
            int best_label = outputs.BestLabel(t, out _);
            if (best_label != null_char_)
            {
                float best_output = outputs.f(t)[best_label];
                stats.add((int)(kOutputScale * best_output), 1);
            }
        }
        // If the output is all nulls it could be that the photometric interpretation is wrong,
        // so make it look bad, so the other way can win, even if not great.
        if (stats.get_total() == 0)
        {
            min_output = 0.0f;
            mean_output = 0.0f;
            sd = 1.0f;
        }
        else
        {
            min_output = (float)stats.min_bucket() / kOutputScale;
            mean_output = (float)(stats.mean() / kOutputScale);
            sd = (float)(stats.sd() / kOutputScale);
        }
    }

    // lstmrecognizer.cpp: RecognizeLine, second overload. Recognizes the image_data, returning
    // the inputs and the outputs of the network and the scale factor from image to coords.
    internal bool RecognizeLine(ImageData image_data, float invert_threshold, bool debug, bool re_invert,
                                bool upside_down, out float scale_factor, NetworkIO inputs, NetworkIO outputs)
    {
        Network network = GetNetworkObject();
        // This ensures consistent recognition results.
        SetRandomSeed();
        int min_width = network.XScaleFactor();
        Pix? pix = Input.PrepareLSTMInputs(image_data, network, min_width, out scale_factor);
        if (pix == null)
        {
            TessLog.TPrintf("Line cannot be recognized!!\n");
            return false;
        }
        // Maximum width of image to train on.
        int kMaxImageWidth = 128 * pix.Height;
        if (network.IsTraining() && pix.Width > kMaxImageWidth)
        {
            TessLog.TPrintf("Image too large to learn!! Size = " + Network.I(pix.Width) + "x" +
                            Network.I(pix.Height) + "\n");
            return false;
        }
        if (upside_down)
        {
            Pix.Rotate180(pix, pix);
        }
        // Reduction factor from image to coords.
        scale_factor = min_width / scale_factor;
        inputs.int_mode = IntInput();
        SetRandomSeed();
        Input.PreparePixInput(network.InputShape(), pix, randomizer_, inputs);
        network.Forward(debug, inputs, null, scratch_space_, outputs);
        // Check for auto inversion.
        if (invert_threshold > 0.0f)
        {
            OutputStats(outputs, out float pos_min, out float pos_mean, out float pos_sd);
            if (pos_mean < invert_threshold)
            {
                // Run again inverted and see if it is any better.
                NetworkIO inv_inputs = new NetworkIO();
                NetworkIO inv_outputs = new NetworkIO();
                inv_inputs.int_mode = IntInput();
                SetRandomSeed();
                Pix.Invert(pix, pix);
                Input.PreparePixInput(network.InputShape(), pix, randomizer_, inv_inputs);
                network.Forward(debug, inv_inputs, null, scratch_space_, inv_outputs);
                OutputStats(inv_outputs, out float inv_min, out float inv_mean, out float inv_sd);
                if (inv_mean > pos_mean)
                {
                    // Inverted did better. Use inverted data.
                    if (debug)
                    {
                        TessLog.TPrintf("Inverting image: old min=" + pos_min + ", mean=" + pos_mean + ", sd=" + pos_sd +
                                        ", inv " + inv_min + "," + inv_mean + "," + inv_sd + "\n");
                    }
                    outputs.Assign(inv_outputs);
                    inputs.Assign(inv_inputs);
                }
                else if (re_invert)
                {
                    // Inverting was not an improvement, so undo and run again, so the outputs
                    // match the best forward result.
                    SetRandomSeed();
                    network.Forward(debug, inputs, null, scratch_space_, outputs);
                }
            }
        }
        return true;
    }

    // lstmrecognizer.cpp: LSTMRecognizer::DecodeLabels. Converts an array of labels to utf-8,
    // whether or not the labels are augmented with character boundaries. The result is the
    // byte string of upstream (std::string).
    internal byte[] DecodeLabels(List<int> labels)
    {
        List<byte> result = new List<byte>();
        int end = 1;
        for (int start = 0; start < labels.Count; start = end)
        {
            if (labels[start] == null_char_)
            {
                end = start + 1;
            }
            else
            {
                result.AddRange(DecodeLabel(labels, start, out end, null));
            }
        }
        return result.ToArray();
    }

    // lstmrecognizer.cpp: LSTMRecognizer::LabelsFromOutputs. Converts the network output to a
    // sequence of labels. Outputs labels and start xcoords of each char, and each null_char_,
    // with an additional final xcoord for the end of the output. The conversion method is
    // determined by internal state.
    internal void LabelsFromOutputs(NetworkIO outputs, List<int> labels, List<int> xcoords)
    {
        if (SimpleTextOutput())
        {
            LabelsViaSimpleText(outputs, labels, xcoords);
        }
        else
        {
            LabelsViaReEncode(outputs, labels, xcoords);
        }
    }

    // lstmrecognizer.cpp: LSTMRecognizer::LabelsViaReEncode. As LabelsViaCTC except that this
    // function constructs the best path that contains only legal sequences of subcodes for
    // CJK.
    internal void LabelsViaReEncode(NetworkIO output, List<int> labels, List<int> xcoords)
    {
        search_ ??= new RecodeBeamSearch(recoder_, null_char_, SimpleTextOutput(), dict_);
        search_.Decode(output, 1.0, 0.0, RecodeBeamSearch.kMinCertainty, null);
        search_.ExtractBestPathAsLabels(labels, xcoords);
    }

    // lstmrecognizer.cpp: LSTMRecognizer::LabelsViaSimpleText. Converts the network output to
    // a sequence of labels, with scores, using the simple character model (each position is a
    // char, and the null_char_ is mainly intended for tail padding.)
    internal void LabelsViaSimpleText(NetworkIO output, List<int> labels, List<int> xcoords)
    {
        labels.Clear();
        xcoords.Clear();
        int width = output.Width();
        for (int t = 0; t < width; ++t)
        {
            int label = output.BestLabel(t, out _);
            if (label != null_char_)
            {
                labels.Add(label);
                xcoords.Add(t);
            }
        }
        xcoords.Add(width);
    }

    private static readonly byte[] kNullBytes = System.Text.Encoding.ASCII.GetBytes("<null>");
    private static readonly byte[] kUndecodableBytes = System.Text.Encoding.ASCII.GetBytes("<Undecodable>");
    private static readonly byte[] kSpaceBytes = System.Text.Encoding.ASCII.GetBytes(" ");
    private static readonly byte[] kPartBytes = System.Text.Encoding.ASCII.GetBytes("..");

    // lstmrecognizer.cpp: LSTMRecognizer::DecodeLabel. Returns a string (UTF-8 bytes)
    // corresponding to the label starting at start. Sets end to the next start and, if
    // decoded is not null, decoded[0] to the unichar id.
    internal byte[] DecodeLabel(List<int> labels, int start, out int end, int[]? decoded)
    {
        end = start + 1;
        if (IsRecoding())
        {
            // Decode labels via recoder_.
            RecodedCharID code = new RecodedCharID();
            if (labels[start] == null_char_)
            {
                if (decoded != null)
                {
                    code.Set(0, null_char_);
                    decoded[0] = recoder_.DecodeUnichar(code);
                }
                return kNullBytes;
            }
            int index = start;
            while (index < labels.Count && code.length() < RecodedCharID.kMaxCodeLen)
            {
                code.Set(code.length(), labels[index++]);
                while (index < labels.Count && labels[index] == null_char_)
                {
                    ++index;
                }
                int uni_id = recoder_.DecodeUnichar(code);
                // If the next label isn't a valid first code, then we need to continue
                // extending even if we have a valid uni_id from this prefix.
                if (uni_id != UNICHAR.INVALID_UNICHAR_ID &&
                    (index == labels.Count || code.length() == RecodedCharID.kMaxCodeLen ||
                     recoder_.IsValidFirstCode(labels[index])))
                {
                    end = index;
                    if (decoded != null)
                    {
                        decoded[0] = uni_id;
                    }
                    if (uni_id == (int)SpecialUnicharCodes.UNICHAR_SPACE)
                    {
                        return kSpaceBytes;
                    }
                    return GetUnicharset().get_normed_unichar(uni_id);
                }
            }
            return kUndecodableBytes;
        }
        else
        {
            if (decoded != null)
            {
                decoded[0] = labels[start];
            }
            if (labels[start] == null_char_)
            {
                return kNullBytes;
            }
            if (labels[start] == (int)SpecialUnicharCodes.UNICHAR_SPACE)
            {
                return kSpaceBytes;
            }
            return GetUnicharset().get_normed_unichar(labels[start]);
        }
    }

    // lstmrecognizer.cpp: LSTMRecognizer::DecodeSingleLabel. Returns a string corresponding to
    // a given single label id, falling back to a default of ".." for part of a multi-label
    // unichar-id.
    internal byte[] DecodeSingleLabel(int label)
    {
        if (label == null_char_)
        {
            return kNullBytes;
        }
        if (IsRecoding())
        {
            // Decode label via recoder_.
            RecodedCharID code = new RecodedCharID();
            code.Set(0, label);
            label = recoder_.DecodeUnichar(code);
            if (label == UNICHAR.INVALID_UNICHAR_ID)
            {
                return kPartBytes; // Part of a bigger code.
            }
        }
        if (label == (int)SpecialUnicharCodes.UNICHAR_SPACE)
        {
            return kSpaceBytes;
        }
        return GetUnicharset().get_normed_unichar(label);
    }
}
