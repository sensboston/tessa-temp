// Port of Tesseract 5.5.5 src/lstm/fullyconnected.h and src/lstm/fullyconnected.cpp (M1.5:
// the graph without the forward pass).
//
// Ported: the constructor, OutputShape, spec, ChangeType, SetEnableTraining (the state
// machine; the InitBackward call of the transition to training is not available),
// DeSerialize (with the dimension check of the weight matrix).
//
// Not ported:
// - Training: InitWeights, RemapOutputs, ConvertToInt, Update, CountAlternators, Backward,
//   BackwardTimeStep, FinishBackward, and the source_t_ and external_source_ members.
// - Serialize, DebugWeights.
// - Forward, SetupForward, the ForwardTimeStep overloads and the acts_ and int_mode_
//   members: M1.6. Forward throws until then.
using System;
using Tesseract.CCUtil;

namespace Tesseract.Lstm;

/// <summary>fullyconnected.h: FullyConnected. A fully connected layer with one of the nonlinearities, or a softmax.</summary>
internal sealed class FullyConnected : Network
{
    // fullyconnected.h: weights_. Weight arrays of size [no, ni + 1].
    private readonly WeightMatrix weights_ = new WeightMatrix();

    // fullyconnected.cpp: FullyConnected::FullyConnected.
    internal FullyConnected(string name, int ni, int no, NetworkType type)
        : base(type, name, ni, no)
    {
    }

    // fullyconnected.h: weights_, read access for the LSTM, the tests and the dumps.
    internal WeightMatrix Weights => weights_;

    // fullyconnected.cpp: FullyConnected::OutputShape. Returns the shape output from the
    // network given an input shape (which may be partially unknown ie zero).
    internal override StaticShape OutputShape(StaticShape input_shape)
    {
        LossType loss_type = LossType.LT_NONE;
        if (type_ == NetworkType.NT_SOFTMAX)
        {
            loss_type = LossType.LT_CTC;
        }
        else if (type_ == NetworkType.NT_SOFTMAX_NO_CTC)
        {
            loss_type = LossType.LT_SOFTMAX;
        }
        else if (type_ == NetworkType.NT_LOGISTIC)
        {
            loss_type = LossType.LT_LOGISTIC;
        }
        StaticShape result = new StaticShape(input_shape);
        result.depth = no_;
        result.loss_type = loss_type;
        return result;
    }

    // fullyconnected.h: spec().
    internal override string Spec()
    {
        string spec;
        if (type_ == NetworkType.NT_TANH)
        {
            spec = "Ft" + I(no_);
        }
        else if (type_ == NetworkType.NT_LOGISTIC)
        {
            spec = "Fs" + I(no_);
        }
        else if (type_ == NetworkType.NT_RELU)
        {
            spec = "Fr" + I(no_);
        }
        else if (type_ == NetworkType.NT_LINEAR)
        {
            spec = "Fl" + I(no_);
        }
        else if (type_ == NetworkType.NT_POSCLIP)
        {
            spec = "Fp" + I(no_);
        }
        else if (type_ == NetworkType.NT_SYMCLIP)
        {
            spec = "Fn" + I(no_);
        }
        else if (type_ == NetworkType.NT_SOFTMAX)
        {
            spec = "Fc" + I(no_);
        }
        else
        {
            spec = "Fm" + I(no_);
        }
        return spec;
    }

    // fullyconnected.h: ChangeType. Changes the type to the given type. Used to commute a
    // softmax to a non-output type for adding on other networks.
    internal void ChangeType(NetworkType type)
    {
        type_ = type;
    }

    // fullyconnected.cpp: FullyConnected::SetEnableTraining. Suspends/Enables training by
    // setting the training_ flag.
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
                // weights_.InitBackward() allocates the training deltas; training is not
                // ported, so a recognizer cannot be converted back to a trainer.
                throw new NotSupportedException("FullyConnected::SetEnableTraining(TS_ENABLED): training is not ported.");
            }
            training_ = state;
        }
    }

    // fullyconnected.cpp: FullyConnected::DeSerialize. Reads from the given file. Returns
    // false in case of error.
    internal override bool DeSerialize(TFile fp)
    {
        if (!weights_.DeSerialize(IsTraining(), fp))
        {
            return false;
        }
        // The weight matrix must match the declared sizes (the second dimension
        // includes the bias column); otherwise Forward would read or write
        // outside the scratch buffers sized from ni_ and no_.
        if (weights_.Dim1 != no_ || weights_.Dim2 != ni_ + 1)
        {
            return false;
        }
        return true;
    }

    // fullyconnected.cpp: FullyConnected::Forward. Runs forward propagation of activations
    // on the input line. See Network for a detailed discussion of the arguments. Ported in
    // M1.6.
    internal override void Forward(bool debug, NetworkIO input, TransposedArray? input_transpose,
                                   NetworkScratch scratch, NetworkIO output)
    {
        throw new NotImplementedException("FullyConnected::Forward is ported in M1.6.");
    }
}
