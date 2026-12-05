// Port of Tesseract 5.5.5 src/arch/intsimdmatrix.h and src/arch/intsimdmatrix.cpp.
// Only the generic path is ported. Init, the shaped weights and the SIMD
// variants (AVX2, SSE, NEON, RVV) are not ported. They are M6. For the
// generic path intSimdMatrix is null.
using System;
using System.Diagnostics;

namespace Tesseract.Arch;

/// <summary>Generic int8 matrix times vector with float scales.</summary>
internal sealed class IntSimdMatrix
{
    // intsimdmatrix.h: MatrixDotVectorFunction.
    internal delegate void MatrixDotVectorFunction(int dim1, int dim2, ReadOnlySpan<sbyte> wi, ReadOnlySpan<float> scales, ReadOnlySpan<sbyte> u, Span<float> v);

    // intsimdmatrix.h: matrixDotVectorFunction.
    internal MatrixDotVectorFunction? matrixDotVectorFunction;

    // intsimdmatrix.h: num_outputs_per_register_.
    internal int num_outputs_per_register;

    // intsimdmatrix.h: max_output_registers_.
    internal int max_output_registers;

    // intsimdmatrix.h: num_inputs_per_register_.
    internal int num_inputs_per_register;

    // intsimdmatrix.h: num_inputs_per_group_.
    internal int num_inputs_per_group;

    // intsimdmatrix.h: intSimdMatrix.
    internal static IntSimdMatrix? intSimdMatrix;

    // intsimdmatrix.h: IntSimdMatrix.
    internal IntSimdMatrix(MatrixDotVectorFunction? func, int numOutputsPerRegister, int maxOutputRegisters, int numInputsPerRegister, int numInputsPerGroup)
    {
        matrixDotVectorFunction = func;
        num_outputs_per_register = numOutputsPerRegister;
        max_output_registers = maxOutputRegisters;
        num_inputs_per_register = numInputsPerRegister;
        num_inputs_per_group = numInputsPerGroup;
    }

    // intsimdmatrix.h: RoundInputs.
    internal int RoundInputs(int size)
    {
        return Roundup(size, num_inputs_per_register);
    }

    // intsimdmatrix.h: RoundOutputs.
    internal int RoundOutputs(int size)
    {
        return Roundup(size, num_outputs_per_register);
    }

    // intsimdmatrix.h: Roundup.
    internal static int Roundup(int input, int factor)
    {
        return (input + factor - 1) / factor * factor;
    }

    // intsimdmatrix.cpp: IntSimdMatrix::MatrixDotVector.
    internal static void MatrixDotVector(ReadOnlySpan<sbyte> w, ReadOnlySpan<float> scales, ReadOnlySpan<sbyte> u, Span<float> v)
    {
        int numOut = v.Length;
        int numIn = u.Length;
        int stride = numIn + 1;
        Debug.Assert(w.Length == numOut * stride);
        Debug.Assert(scales.Length >= numOut);
        int i = 0;
        for (; i < (numOut / 4) * 4; i += 4)
        {
            ReadOnlySpan<sbyte> wi0 = w.Slice((i + 0) * stride, stride);
            ReadOnlySpan<sbyte> wi1 = w.Slice((i + 1) * stride, stride);
            ReadOnlySpan<sbyte> wi2 = w.Slice((i + 2) * stride, stride);
            ReadOnlySpan<sbyte> wi3 = w.Slice((i + 3) * stride, stride);
            int total0 = 0;
            int total1 = 0;
            int total2 = 0;
            int total3 = 0;
            for (int j = 0; j < numIn; ++j)
            {
                total0 += wi0[j] * u[j];
                total1 += wi1[j] * u[j];
                total2 += wi2[j] * u[j];
                total3 += wi3[j] * u[j];
            }
            v[i + 0] = (total0 + wi0[numIn] * 127) * scales[i + 0];
            v[i + 1] = (total1 + wi1[numIn] * 127) * scales[i + 1];
            v[i + 2] = (total2 + wi2[numIn] * 127) * scales[i + 2];
            v[i + 3] = (total3 + wi3[numIn] * 127) * scales[i + 3];
        }
        for (; i < numOut; ++i)
        {
            ReadOnlySpan<sbyte> wi = w.Slice(i * stride, stride);
            int total = 0;
            for (int j = 0; j < numIn; ++j)
            {
                total += wi[j] * u[j];
            }
            v[i] = (total + wi[numIn] * 127) * scales[i];
        }
    }
}
