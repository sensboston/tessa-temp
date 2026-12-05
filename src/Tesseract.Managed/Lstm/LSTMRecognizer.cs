// Port of Tesseract 5.5.5 src/lstm/lstmrecognizer.h and src/lstm/lstmrecognizer.cpp
// (M1.5: the loading part. The recognizer loads the network graph, the unicharset and the
// recoder from a traineddata file; recognition is M1.8).
//
// Ported: TrainingFlags, the default constructor, NumOutputs, NumInputs,
// training_iteration, sample_iteration, learning_rate, OutputLossType, SimpleTextOutput,
// IsIntMode, IntInput (with FirstWeightsAreFullyConnected), IsRecoding, IsTensorFlow,
// EnumerateLayers, GetLayer, GetLayerLearningRate, GetNetwork (the network string),
// GetAdamBeta, GetMomentum, GetUnicharset, GetRecoder, null_char, Load (without the
// dictionary), DeSerialize, LoadCharsets, LoadRecoder.
//
// Not ported:
// - LoadDictionary, GetDict and the dict_ member: the dictionary is M2.2. Load with a
//   non-empty language is rejected until then, so that no caller silently runs without the
//   dictionary that upstream would have loaded.
// - RecognizeLine (both overloads), OutputStats, LabelsFromOutputs, LabelsViaReEncode,
//   LabelsViaSimpleText, DecodeLabels, DecodeLabel, DecodeSingleLabel, SetRandomSeed,
//   scratch_space_ and search_: M1.8 and the beam search (M2.x).
// - Training: the constructor with a language data path prefix (ccutil_ is reduced to the
//   unicharset), Serialize, SetIteration, ConvertToInt, ScaleLearningRate,
//   ScaleLayerLearningRate, SetLearningRate, SetLayerLearningRate.
// - DisplayForward, DisplayLSTMOutput, DebugActivationPath, DebugActivationRange and
//   debug_win_: GRAPHICS_DISABLED debug display.
using System;
using System.Collections.Generic;
using Tesseract.CCUtil;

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

    // lstmrecognizer.cpp: LSTMRecognizer::LSTMRecognizer().
    internal LSTMRecognizer()
    {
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
    internal bool Load(ParamsVectors? params_, string lang, TessdataManager mgr)
    {
        TFile fp = new TFile();
        if (!mgr.GetComponent(TessdataType.TESSDATA_LSTM, fp))
        {
            return false;
        }
        if (!DeSerialize(mgr, fp))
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
        // LoadDictionary(params, lang, mgr);
        throw new NotImplementedException("LSTMRecognizer::LoadDictionary is ported in M2.2; load with an empty lang.");
    }

    // lstmrecognizer.cpp: LSTMRecognizer::DeSerialize. Reads from the given file. Returns
    // false in case of error. If mgr contains a unicharset and recoder, then they are taken
    // from there, otherwise, they are part of the serialization in fp.
    internal bool DeSerialize(TessdataManager? mgr, TFile fp)
    {
        network_ = Network.CreateFromFile(fp);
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
        network_.SetRandomizer(randomizer_);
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
}
