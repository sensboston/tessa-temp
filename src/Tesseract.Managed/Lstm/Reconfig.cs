// Port of Tesseract 5.5.5 src/lstm/reconfig.h and src/lstm/reconfig.cpp (M1.5: the graph
// without the forward pass).
//
// Ported: the constructor, OutputShape, spec, XScaleFactor, DeSerialize (with the
// parameter and overflow checks).
//
// Not ported:
// - Serialize, Backward.
// - Forward: throws until M1.6.
using System;
using Tesseract.CCUtil;

namespace Tesseract.Lstm;

/// <summary>reconfig.h: Reconfig. Reconfigures (scales down) x and y, making the output deeper.</summary>
internal class Reconfig : Network
{
    // reconfig.h: x_scale_. Non-serialized data used during forward/backward passes.
    protected int x_scale_;

    // reconfig.h: y_scale_.
    protected int y_scale_;

    // reconfig.cpp: Reconfig::Reconfig.
    internal Reconfig(string name, int ni, int x_scale, int y_scale)
        : base(NetworkType.NT_RECONFIG, name, ni, ni * x_scale * y_scale)
    {
        x_scale_ = x_scale;
        y_scale_ = y_scale;
    }

    // reconfig.cpp: Reconfig::OutputShape. Returns the shape output from the network
    // given an input shape (which may be partially unknown ie zero).
    internal override StaticShape OutputShape(StaticShape input_shape)
    {
        StaticShape result = new StaticShape(input_shape);
        result.height = result.height / y_scale_;
        result.width = result.width / x_scale_;
        if (type_ != NetworkType.NT_MAXPOOL)
        {
            result.depth = result.depth * y_scale_ * x_scale_;
        }
        return result;
    }

    // reconfig.h: spec().
    internal override string Spec()
    {
        return "S" + I(y_scale_) + "," + I(x_scale_);
    }

    // reconfig.h: x_scale_ and y_scale_, read access for the tests.
    internal int XScale => x_scale_;
    internal int YScale => y_scale_;

    // reconfig.cpp: Reconfig::XScaleFactor. Returns an integer reduction factor that the
    // network applies to the time sequence. Assumes that any 2-d is already eliminated.
    // Used for scaling bounding boxes of truth data.
    internal override int XScaleFactor()
    {
        return x_scale_;
    }

    // reconfig.cpp: Reconfig::DeSerialize. Reads from the given file. Returns false in
    // case of error.
    internal override bool DeSerialize(TFile fp)
    {
        if (!fp.DeSerialize(out x_scale_))
        {
            return false;
        }
        if (!fp.DeSerialize(out y_scale_))
        {
            return false;
        }
        if (x_scale_ <= 0 || y_scale_ <= 0 || ni_ <= 0)
        {
            TessLog.TPrintf("Error: invalid Reconfig parameters: ni=" + I(ni_) + " x_scale=" + I(x_scale_) +
                            " y_scale=" + I(y_scale_) + "\n");
            return false;
        }
        long xs = x_scale_;
        long ys = y_scale_;
        // Stepwise overflow check: ni_ * x_scale_ * y_scale_ must fit in int.
        long xsys = xs * ys;
        if (ni_ > int.MaxValue / xsys)
        {
            TessLog.TPrintf("Error: Reconfig output-channel count overflows: ni=" + I(ni_) + " x_scale=" + I(x_scale_) +
                            " y_scale=" + I(y_scale_) + "\n");
            return false;
        }
        no_ = (int)(ni_ * xsys);
        return true;
    }

    // reconfig.cpp: Reconfig::Forward. Runs forward propagation of activations on the
    // input line. See Network for a detailed discussion of the arguments. Ported in M1.6.
    internal override void Forward(bool debug, NetworkIO input, TransposedArray? input_transpose,
                                   NetworkScratch scratch, NetworkIO output)
    {
        throw new NotImplementedException("Reconfig::Forward is ported in M1.6.");
    }
}
