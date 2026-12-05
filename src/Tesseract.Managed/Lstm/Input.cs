// Port of Tesseract 5.5.5 src/lstm/input.h and src/lstm/input.cpp (M1.5: the graph
// without the forward pass).
//
// Ported: both constructors, spec, InputShape, OutputShape, DeSerialize, XScaleFactor,
// CacheXScaleFactor.
//
// Not ported:
// - PrepareLSTMInputs and PreparePixInput (image preparation, kMaxInputHeight): M1.8.
// - Serialize, Backward.
// - Forward: throws until M1.6.
using System;
using Tesseract.CCUtil;

namespace Tesseract.Lstm;

/// <summary>input.h: Input. The input layer: it fixes the shape of the image the network expects.</summary>
internal sealed class Input : Network
{
    // input.h: shape_. Input shape determines how images are dealt with.
    private StaticShape shape_ = new StaticShape();

    // input.h: cached_x_scale_. Cached total network x scale factor for scaling bounding
    // boxes.
    private int cached_x_scale_;

    // input.cpp: Input::Input(const std::string&, int, int).
    internal Input(string name, int ni, int no)
        : base(NetworkType.NT_INPUT, name, ni, no)
    {
        cached_x_scale_ = 1;
    }

    // input.cpp: Input::Input(const std::string&, const StaticShape&).
    internal Input(string name, StaticShape shape)
        : base(NetworkType.NT_INPUT, name, shape.height, shape.depth)
    {
        shape_ = new StaticShape(shape);
        cached_x_scale_ = 1;
        if (shape.height == 1)
        {
            ni_ = shape.depth;
        }
    }

    // input.h: spec().
    internal override string Spec()
    {
        return I(shape_.batch) + "," + I(shape_.height) + "," + I(shape_.width) + "," + I(shape_.depth);
    }

    // input.h: InputShape(). Returns the required shape input to the network.
    internal override StaticShape InputShape() => new StaticShape(shape_);

    // input.h: OutputShape(). Returns the shape output from the network given an input
    // shape (which may be partially unknown ie zero).
    internal override StaticShape OutputShape(StaticShape input_shape) => new StaticShape(shape_);

    // input.cpp: Input::DeSerialize. Reads from the given file. Returns false in case of
    // error.
    internal override bool DeSerialize(TFile fp)
    {
        return shape_.DeSerialize(fp);
    }

    // input.cpp: Input::XScaleFactor. Returns an integer reduction factor that the network
    // applies to the time sequence. Assumes that any 2-d is already eliminated. Used for
    // scaling bounding boxes of truth data.
    internal override int XScaleFactor()
    {
        return 1;
    }

    // input.cpp: Input::CacheXScaleFactor. Provides the (minimum) x scale factor to the
    // network (of interest only to input units) so they can determine how to scale
    // bounding boxes.
    internal override void CacheXScaleFactor(int factor)
    {
        cached_x_scale_ = factor;
    }

    // input.h: cached_x_scale_, read access for the tests.
    internal int CachedXScale => cached_x_scale_;

    // input.cpp: Input::Forward. Runs forward propagation of activations on the input
    // line. See Network for a detailed discussion of the arguments. Ported in M1.6.
    internal override void Forward(bool debug, NetworkIO input, TransposedArray? input_transpose,
                                   NetworkScratch scratch, NetworkIO output)
    {
        throw new NotImplementedException("Input::Forward is ported in M1.6.");
    }
}
