// Port of Tesseract 5.5.5 src/lstm/maxpool.h and src/lstm/maxpool.cpp.
//
// Ported: the constructor, spec, DeSerialize, Forward.
//
// Not ported:
// - Backward and its max-index map (training).
using System;
using Tesseract.CCUtil;
using static Tesseract.Lstm.FlexDimensions;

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
    // line. See Network for a detailed discussion of the arguments.
    internal override void Forward(bool debug, NetworkIO input, TransposedArray? input_transpose,
                                   NetworkScratch scratch, NetworkIO output)
    {
        output.ResizeScaled(input, x_scale_, y_scale_, no_);
        StrideMap.Index destIndex = new StrideMap.Index(output.stride_map);
        do
        {
            int outT = destIndex.t;
            StrideMap.Index srcIndex = new StrideMap.Index(input.stride_map,
                destIndex.index(FD_BATCH), destIndex.index(FD_HEIGHT) * y_scale_,
                destIndex.index(FD_WIDTH) * x_scale_);
            int inT = srcIndex.t;
            output.CopyTimeStepFrom(outT, input, inT);
            for (int x = 0; x < x_scale_; ++x)
            {
                for (int y = 0; y < y_scale_; ++y)
                {
                    StrideMap.Index srcXY = new StrideMap.Index(srcIndex);
                    if (srcXY.AddOffset(x, FD_WIDTH) && srcXY.AddOffset(y, FD_HEIGHT))
                    {
                        output.MaxpoolTimeStep(outT, input, srcXY.t, Span<int>.Empty);
                    }
                }
            }
        } while (destIndex.Increment());
    }
}
