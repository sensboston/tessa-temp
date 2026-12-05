// Port of Tesseract 5.5.5 src/lstm/convolve.h and src/lstm/convolve.cpp (M1.5: the graph
// without the forward pass).
//
// Ported: the constructor, spec, DeSerialize (with the parameter and overflow checks).
//
// Not ported:
// - Serialize, Backward.
// - Forward: throws until M1.6.
using System;
using Tesseract.CCUtil;

namespace Tesseract.Lstm;

/// <summary>convolve.h: Convolve. Makes each time-step deeper by copying the inputs of a window around it.</summary>
internal sealed class Convolve : Network
{
    // convolve.h: half_x_. Serialized data: the half-size of the window in x.
    private int half_x_;

    // convolve.h: half_y_. Serialized data: the half-size of the window in y.
    private int half_y_;

    // convolve.cpp: Convolve::Convolve. The area of convolution is 2*half_x + 1 by
    // 2*half_y + 1, forcing it to always be odd, so the center is the current pixel.
    internal Convolve(string name, int ni, int half_x, int half_y)
        : base(NetworkType.NT_CONVOLVE, name, ni, ni * (2 * half_x + 1) * (2 * half_y + 1))
    {
        half_x_ = half_x;
        half_y_ = half_y;
    }

    // convolve.h: spec().
    internal override string Spec()
    {
        return "C" + I(half_y_ * 2 + 1) + "," + I(half_x_ * 2 + 1);
    }

    // convolve.h: half_x_ and half_y_, read access for the tests.
    internal int HalfX => half_x_;
    internal int HalfY => half_y_;

    // convolve.cpp: Convolve::DeSerialize. Reads from the given file. Returns false in
    // case of error.
    internal override bool DeSerialize(TFile fp)
    {
        if (!fp.DeSerialize(out half_x_))
        {
            return false;
        }
        if (!fp.DeSerialize(out half_y_))
        {
            return false;
        }
        if (half_x_ < 0 || half_y_ < 0 || ni_ <= 0)
        {
            TessLog.TPrintf("Error: invalid Convolve parameters: ni=" + I(ni_) + " half_x=" + I(half_x_) +
                            " half_y=" + I(half_y_) + "\n");
            return false;
        }
        long kx = 2L * half_x_ + 1;
        long ky = 2L * half_y_ + 1;
        // Stepwise overflow check: ni_ * kx * ky must fit in int.
        if (kx > int.MaxValue / ky)
        {
            TessLog.TPrintf("Error: Convolve output-channel count overflows: ni=" + I(ni_) + " half_x=" + I(half_x_) +
                            " half_y=" + I(half_y_) + "\n");
            return false;
        }
        long kxky = kx * ky;
        if (ni_ > int.MaxValue / kxky)
        {
            TessLog.TPrintf("Error: Convolve output-channel count overflows: ni=" + I(ni_) + " half_x=" + I(half_x_) +
                            " half_y=" + I(half_y_) + "\n");
            return false;
        }
        no_ = (int)(ni_ * kxky);
        return true;
    }

    // convolve.cpp: Convolve::Forward. Runs forward propagation of activations on the
    // input line. See Network for a detailed discussion of the arguments. Ported in M1.6.
    internal override void Forward(bool debug, NetworkIO input, TransposedArray? input_transpose,
                                   NetworkScratch scratch, NetworkIO output)
    {
        throw new NotImplementedException("Convolve::Forward is ported in M1.6.");
    }
}
