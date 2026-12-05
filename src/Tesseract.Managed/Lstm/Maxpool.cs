// Port of Tesseract 5.5.5 src/lstm/maxpool.h and src/lstm/maxpool.cpp (M1.5: the graph
// without the forward pass).
//
// Ported: the constructor, spec, DeSerialize.
//
// Not ported:
// - Backward and the maxes_ and back_map_ members it needs (training).
// - Forward: throws until M1.6.
using System;
using Tesseract.CCUtil;

namespace Tesseract.Lstm;

/// <summary>maxpool.h: Maxpool. Takes the max over a window; the output depth equals the input depth.</summary>
internal sealed class Maxpool : Reconfig
{
    // maxpool.cpp: Maxpool::Maxpool.
    internal Maxpool(string name, int ni, int x_scale, int y_scale)
        : base(name, ni, x_scale, y_scale)
    {
        type_ = NetworkType.NT_MAXPOOL;
        no_ = ni;
    }

    // maxpool.h: spec().
    internal override string Spec()
    {
        return "Mp" + I(y_scale_) + "," + I(x_scale_);
    }

    // maxpool.cpp: Maxpool::DeSerialize. Reads from the given file. Returns false in case
    // of error.
    internal override bool DeSerialize(TFile fp)
    {
        bool result = base.DeSerialize(fp);
        no_ = ni_;
        return result;
    }

    // maxpool.cpp: Maxpool::Forward. Runs forward propagation of activations on the input
    // line. See Network for a detailed discussion of the arguments. Ported in M1.6.
    internal override void Forward(bool debug, NetworkIO input, TransposedArray? input_transpose,
                                   NetworkScratch scratch, NetworkIO output)
    {
        throw new NotImplementedException("Maxpool::Forward is ported in M1.6.");
    }
}
