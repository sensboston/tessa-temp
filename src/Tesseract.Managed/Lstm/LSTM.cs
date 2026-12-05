// Port of Tesseract 5.5.5 src/lstm/lstm.h and src/lstm/lstm.cpp (M1.5: the structure of
// the layer, what the graph needs to load; the forward pass is M1.7).
//
// Ported: WeightType, ceil_log2, the constructor, OutputShape, spec, SetEnableTraining (the
// state machine; the InitBackward call of the transition to training is not available),
// DeSerialize (with the consistency checks of na_, ns_, the gate dimensions and the
// softmax), Is2D.
//
// Not ported:
// - Training: InitWeights, RemapOutputs, ConvertToInt, Update, CountAlternators, Backward,
//   PrintW, PrintDW, DebugWeights, kErrClip.
// - Serialize.
// - Forward, ResizeForward, kStateClip and the forward state (source_, state_, which_fg_,
//   node_values_, input_map_, input_width_): M1.7. Forward throws until then.
using System;
using Tesseract.CCUtil;

namespace Tesseract.Lstm;

/// <summary>lstm.h: LSTM. C++ Implementation of the LSTM class from lstm.py.</summary>
internal sealed class LSTM : Network
{
    // lstm.h: WeightType. Enum for the different weights in LSTM, to reduce some of the
    // I/O and setup code to loops. The elements of the enum correspond to elements of an
    // array of WeightMatrix or a corresponding array of NetworkIO.
    internal enum WeightType
    {
        CI,  // Cell Inputs.
        GI,  // Gate at the input.
        GF1, // Forget gate at the memory (1-d or looking back 1 timestep).
        GO,  // Gate at the output.
        GFS, // Forget gate at the memory, looking back in the other dimension.
        WT_COUNT // Number of WeightTypes.
    }

    // lstm.h: na_. Size of padded input to weight matrices = ni_ + no_ for 1-D operation
    // and ni_ + 2 * no_ for 2-D operation. Note that there is a phantom 1 input for the
    // bias that makes the weight matrices of size [na + 1][no].
    private int na_;

    // lstm.h: ns_. Number of internal states. Equal to no_ except for a softmax LSTM.
    // ns_ is NOT serialized, but is calculated from gate_weights_.
    private int ns_;

    // lstm.h: nf_. Number of additional feedback states. The softmax types feed back
    // additional output information on top of the ns_ internal states. In the case of a
    // binary-coded (EMBEDDED) softmax, nf_ < no_.
    private int nf_;

    // lstm.h: is_2d_. Flag indicating 2-D operation.
    private bool is_2d_;

    // lstm.h: gate_weights_. Gate weight arrays of size [na + 1, no].
    private readonly WeightMatrix[] gate_weights_ = new WeightMatrix[(int)WeightType.WT_COUNT];

    // lstm.h: softmax_. Used only if this is a softmax LSTM.
    private FullyConnected? softmax_;

    // lstm.cpp: ceil_log2. Calculate ceil(log2(n)). This is the portable branch of
    // upstream; the gcc branch (31 - __builtin_clz(n)) is undefined for n == 0, which a
    // valid model never has (an encoded softmax LSTM with no outputs).
    private static uint ceil_log2(uint n)
    {
        if (n == 0)
        {
            return uint.MaxValue;
        }
        if (n == 1)
        {
            return 0;
        }
        uint val = n;
        uint l2 = 0;
        while (val > 1)
        {
            val >>= 1;
            l2++;
        }
        // Round up if n is not a power of 2.
        return (n == (1u << (int)l2)) ? l2 : l2 + 1;
    }

    // lstm.cpp: LSTM::LSTM. Constructor for NT_LSTM (regular 1 or 2-d LSTM),
    // NT_LSTM_SOFTMAX (LSTM with additional softmax layer included and fed back into the
    // input at the next timestep), or NT_LSTM_SOFTMAX_ENCODED (as LSTM_SOFTMAX, but the
    // feedback is binary encoded instead of categorical) only. 2-d and bidi softmax LSTMs
    // are not rejected, but are impossible to build in the conventional way because the
    // output feedback both forwards and backwards in time does become impossible.
    internal LSTM(string name, int ni, int ns, int no, bool two_dimensional, NetworkType type)
        : base(type, name, ni, no)
    {
        na_ = ni + ns;
        ns_ = ns;
        nf_ = 0;
        is_2d_ = two_dimensional;
        softmax_ = null;
        for (int w = 0; w < gate_weights_.Length; ++w)
        {
            gate_weights_[w] = new WeightMatrix();
        }
        if (two_dimensional)
        {
            na_ += ns_;
        }
        if (type_ == NetworkType.NT_LSTM || type_ == NetworkType.NT_LSTM_SUMMARY)
        {
            nf_ = 0;
            // networkbuilder ensures this is always true.
            if (no != ns)
            {
                throw new TessErrorException("ASSERT_HOST(no == ns) in LSTM::LSTM");
            }
        }
        else if (type_ == NetworkType.NT_LSTM_SOFTMAX || type_ == NetworkType.NT_LSTM_SOFTMAX_ENCODED)
        {
            nf_ = type_ == NetworkType.NT_LSTM_SOFTMAX ? no_ : unchecked((int)ceil_log2((uint)no_));
            softmax_ = new FullyConnected("LSTM Softmax", ns_, no_, NetworkType.NT_SOFTMAX);
        }
        else
        {
            TessLog.TPrintf(I((int)type) + " is invalid type of LSTM!\n");
            throw new TessErrorException("ASSERT_HOST(false) in LSTM::LSTM: invalid type");
        }
        na_ += nf_;
    }

    // lstm.h: Is2D(). Returns true of this is a 2-d lstm.
    internal bool Is2D() => is_2d_;

    // lstm.h: na_, ns_ and nf_, read access for the tests and the dumps.
    internal int Na => na_;
    internal int Ns => ns_;
    internal int Nf => nf_;

    // lstm.h: gate_weights_[w], read access for the tests and the dumps.
    internal WeightMatrix GateWeights(WeightType w) => gate_weights_[(int)w];

    // lstm.h: softmax_, read access for the tests and the dumps.
    internal FullyConnected? Softmax => softmax_;

    // lstm.cpp: LSTM::OutputShape. Returns the shape output from the network given an
    // input shape (which may be partially unknown ie zero).
    internal override StaticShape OutputShape(StaticShape input_shape)
    {
        StaticShape result = new StaticShape(input_shape);
        result.depth = no_;
        if (type_ == NetworkType.NT_LSTM_SUMMARY)
        {
            result.width = 1;
        }
        if (softmax_ != null)
        {
            return softmax_.OutputShape(result);
        }
        return result;
    }

    // lstm.h: spec().
    internal override string Spec()
    {
        string spec = string.Empty;
        if (type_ == NetworkType.NT_LSTM)
        {
            spec += "Lfx" + I(ns_);
        }
        else if (type_ == NetworkType.NT_LSTM_SUMMARY)
        {
            spec += "Lfxs" + I(ns_);
        }
        else if (type_ == NetworkType.NT_LSTM_SOFTMAX)
        {
            spec += "LS" + I(ns_);
        }
        else if (type_ == NetworkType.NT_LSTM_SOFTMAX_ENCODED)
        {
            spec += "LE" + I(ns_);
        }
        if (softmax_ != null)
        {
            spec += softmax_.Spec();
        }
        return spec;
    }

    // lstm.cpp: LSTM::SetEnableTraining. Suspends/Enables training by setting the
    // training_ flag. Serialize and DeSerialize only operate on the run-time data if state
    // is false.
    internal override void SetEnableTraining(TrainingState state)
    {
        if (state == TrainingState.TS_RE_ENABLE)
        {
            // Enable only from temp disabled.
            if (training_ == TrainingState.TS_TEMP_DISABLE)
            {
                training_ = TrainingState.TS_ENABLED;
            }
        }
        else if (state == TrainingState.TS_TEMP_DISABLE)
        {
            // Temp disable only from enabled.
            if (training_ == TrainingState.TS_ENABLED)
            {
                training_ = state;
            }
        }
        else
        {
            if (state == TrainingState.TS_ENABLED && training_ != TrainingState.TS_ENABLED)
            {
                // gate_weights_[w].InitBackward() allocates the training deltas; training
                // is not ported, so a recognizer cannot be converted back to a trainer.
                throw new NotSupportedException("LSTM::SetEnableTraining(TS_ENABLED): training is not ported.");
            }
            training_ = state;
        }
        if (softmax_ != null)
        {
            softmax_.SetEnableTraining(state);
        }
    }

    // lstm.cpp: LSTM::DeSerialize. Reads from the given file. Returns false in case of
    // error.
    internal override bool DeSerialize(TFile fp)
    {
        if (!fp.DeSerialize(out na_))
        {
            return false;
        }
        if (type_ == NetworkType.NT_LSTM_SOFTMAX)
        {
            nf_ = no_;
        }
        else if (type_ == NetworkType.NT_LSTM_SOFTMAX_ENCODED)
        {
            nf_ = unchecked((int)ceil_log2((uint)no_));
        }
        else
        {
            nf_ = 0;
        }
        is_2d_ = false;
        for (int w = 0; w < (int)WeightType.WT_COUNT; ++w)
        {
            if (w == (int)WeightType.GFS && !Is2D())
            {
                continue;
            }
            if (!gate_weights_[w].DeSerialize(IsTraining(), fp))
            {
                return false;
            }
            if (w == (int)WeightType.CI)
            {
                ns_ = gate_weights_[(int)WeightType.CI].NumOutputs;
                is_2d_ = na_ - nf_ == ni_ + 2 * ns_;
            }
        }
        // The deserialized dimensions must be mutually consistent: the forward
        // pass sizes its buffers from na_, no_ and ns_ while the gate matrices
        // drive their own dimensions.
        if (na_ != ni_ + nf_ + (is_2d_ ? 2 : 1) * ns_)
        {
            return false;
        }
        for (int w = 0; w < (int)WeightType.WT_COUNT; ++w)
        {
            if (w == (int)WeightType.GFS && !Is2D())
            {
                continue;
            }
            if (gate_weights_[w].Dim1 != ns_ || gate_weights_[w].Dim2 != na_ + 1)
            {
                return false;
            }
        }
        if ((type_ == NetworkType.NT_LSTM || type_ == NetworkType.NT_LSTM_SUMMARY) && ns_ != no_)
        {
            return false;
        }
        softmax_ = null;
        if (type_ == NetworkType.NT_LSTM_SOFTMAX || type_ == NetworkType.NT_LSTM_SOFTMAX_ENCODED)
        {
            Network? network = Network.CreateFromFile(fp);
            FullyConnected? softmax = network as FullyConnected;
            if (softmax == null || softmax.NumInputs() != ns_ ||
                softmax.NumOutputs() != no_)
            {
                return false;
            }
            softmax_ = softmax;
        }
        return true;
    }

    // lstm.cpp: LSTM::Forward. Runs forward propagation of activations on the input line.
    // See Network for a detailed discussion of the arguments. Ported in M1.7.
    internal override void Forward(bool debug, NetworkIO input, TransposedArray? input_transpose,
                                   NetworkScratch scratch, NetworkIO output)
    {
        throw new NotImplementedException("LSTM::Forward is ported in M1.7.");
    }
}
