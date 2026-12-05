// Port of Tesseract 5.5.5 src/lstm/parallel.h and src/lstm/parallel.cpp.
//
// Ported: the constructor, OutputShape, spec, inference Forward.
//
// Not ported:
// - Backward (training).
using System;
using System.Text;
using Tesseract.CCUtil;

namespace Tesseract.Lstm;

/// <summary>parallel.h: Parallel. Runs networks in parallel on the same input, concatenating the outputs.</summary>
internal sealed class Parallel : Plumbing
{
    // parallel.cpp: Parallel::Parallel. ni_ and no_ will be set by AddToStack.
    internal Parallel(string name, NetworkType type)
        : base(name)
    {
        type_ = type;
    }

    // parallel.cpp: Parallel::OutputShape. Returns the shape output from the network
    // given an input shape (which may be partially unknown ie zero).
    internal override StaticShape OutputShape(StaticShape input_shape)
    {
        StaticShape result = stack_[0].OutputShape(input_shape);
        int stack_size = stack_.Count;
        for (int i = 1; i < stack_size; ++i)
        {
            StaticShape shape = stack_[i].OutputShape(input_shape);
            result.depth = result.depth + shape.depth;
        }
        return result;
    }

    // parallel.h: spec().
    internal override string Spec()
    {
        StringBuilder spec = new StringBuilder();
        if (type_ == NetworkType.NT_PAR_2D_LSTM)
        {
            // We have 4 LSTMs operating in parallel here, so the size of each is
            // the number of outputs/4.
            spec.Append("L2xy").Append(I(no_ / 4));
        }
        else if (type_ == NetworkType.NT_PAR_RL_LSTM)
        {
            // We have 2 LSTMs operating in parallel here, so the size of each is
            // the number of outputs/2.
            if (stack_[0].Type == NetworkType.NT_LSTM_SUMMARY)
            {
                spec.Append("Lbxs").Append(I(no_ / 2));
            }
            else
            {
                spec.Append("Lbx").Append(I(no_ / 2));
            }
        }
        else
        {
            if (type_ == NetworkType.NT_REPLICATED)
            {
                spec.Append('R').Append(I(stack_.Count)).Append('(').Append(stack_[0].Spec());
            }
            else
            {
                // As upstream: the children follow each other without an opening "(".
                foreach (Network it in stack_)
                {
                    spec.Append(it.Spec());
                }
            }
            spec.Append(')');
        }
        return spec.ToString();
    }

    // parallel.cpp: Parallel::Forward. Runs forward propagation of activations on the
    // input line. See Network for a detailed discussion of the arguments. Ported in M1.6.
    internal override void Forward(bool debug, NetworkIO input, TransposedArray? input_transpose,
                                   NetworkScratch scratch, NetworkIO output)
    {
        int stackSize = stack_.Count;
        if (stackSize <= 0)
        {
            throw new TessErrorException("ASSERT_HOST(stack_size > 0) in Parallel::Forward");
        }
        using NetworkScratch.IO result = new NetworkScratch.IO(input, scratch);
        int outOffset = 0;
        for (int i = 0; i < stackSize; ++i)
        {
            stack_[i].Forward(debug, input, input_transpose, scratch, result.get);
            if (i == 0)
            {
                output.Resize(result.get, no_);
            }
            else if (result.get.Width() != output.Width())
            {
                throw new TessErrorException("ASSERT_HOST(result->Width() == output->Width()) in Parallel::Forward");
            }
            outOffset = output.CopyPacking(result.get, outOffset);
        }
    }
}
