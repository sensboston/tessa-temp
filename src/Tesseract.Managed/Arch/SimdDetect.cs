// Port of Tesseract 5.5.5 src/arch/simddetect.h and src/arch/simddetect.cpp.
// Only the selection point is ported. There is one generic implementation
// for now. The CPU detection (IsAVXAvailable and the other Is*Available
// methods), the SIMD variants and CrossDotProducts are not ported.
// CrossDotProducts is only used by training. The SIMD variants are M6.
using System;
using System.Diagnostics;
using Tesseract.CCUtil;
using Tesseract.Lstm;

namespace Tesseract.Arch;

/// <summary>Selection point for the dot product and vector functions.</summary>
internal static class SimdDetect
{
    // simddetect.h: DotProductFunction.
    internal delegate float DotProductFunction(ReadOnlySpan<float> u, ReadOnlySpan<float> v);

    // simddetect.h: VectorFunction.
    internal delegate void VectorFunction(ReadOnlySpan<float> input, Span<float> output);

    // simddetect.h: FloatToInt8Function.
    internal delegate void FloatToInt8Function(ReadOnlySpan<float> input, Span<sbyte> output);

    // simddetect.h: RowDotProductsFunction.
    internal delegate void RowDotProductsFunction(ReadOnlySpan<float> w, int wStride, int numRows, ReadOnlySpan<float> u, Span<float> v);

    // simddetect.cpp: dotproduct (STRING_VAR).
    internal static string dotproduct = "auto";

    // simddetect.h: DotProduct.
    internal static DotProductFunction DotProduct = DotProductGeneric;

    // simddetect.h: TanhVector.
    internal static VectorFunction TanhVector = TanhVectorGeneric;

    // simddetect.h: LogisticVector.
    internal static VectorFunction LogisticVector = LogisticVectorGeneric;

    // simddetect.h: FloatToInt8Vector.
    internal static FloatToInt8Function FloatToInt8Vector = FloatToInt8VectorGeneric;

    // simddetect.h: RowDotProducts.
    internal static RowDotProductsFunction RowDotProducts = RowDotProductsGeneric;

    // simddetect.cpp: DotProductGeneric.
    private static float DotProductGeneric(ReadOnlySpan<float> u, ReadOnlySpan<float> v)
    {
        return global::Tesseract.Arch.DotProduct.DotProductGeneric(u, v);
    }

    // simddetect.cpp: TanhVectorGeneric.
    private static void TanhVectorGeneric(ReadOnlySpan<float> input, Span<float> output)
    {
        Debug.Assert(input.Length == output.Length);
        for (int i = 0; i < output.Length; ++i)
        {
            output[i] = Functions.Tanh(input[i]);
        }
    }

    // simddetect.cpp: LogisticVectorGeneric.
    private static void LogisticVectorGeneric(ReadOnlySpan<float> input, Span<float> output)
    {
        Debug.Assert(input.Length == output.Length);
        for (int i = 0; i < output.Length; ++i)
        {
            output[i] = Functions.Logistic(input[i]);
        }
    }

    // simddetect.cpp: FloatToInt8VectorGeneric.
    private static void FloatToInt8VectorGeneric(ReadOnlySpan<float> input, Span<sbyte> output)
    {
        Debug.Assert(input.Length == output.Length);
        for (int i = 0; i < output.Length; ++i)
        {
            output[i] = (sbyte)Helpers.IntCastRounded(Helpers.ClipToRange(input[i] * 127f, -127f, 127f));
        }
    }

    // simddetect.cpp: RowDotProductsGeneric.
    private static void RowDotProductsGeneric(ReadOnlySpan<float> w, int wStride, int numRows, ReadOnlySpan<float> u, Span<float> v)
    {
        Debug.Assert(v.Length >= numRows);
        for (int i = 0; i < numRows; ++i)
        {
            v[i] = DotProduct(w.Slice(i * wStride, u.Length), u);
        }
    }

    // simddetect.cpp: SetDotProduct.
    private static void SetDotProduct()
    {
        TanhVector = TanhVectorGeneric;
        LogisticVector = LogisticVectorGeneric;
        FloatToInt8Vector = FloatToInt8VectorGeneric;
        RowDotProducts = RowDotProductsGeneric;
        DotProduct = DotProductGeneric;
        IntSimdMatrix.intSimdMatrix = null;
    }

    // simddetect.cpp: SIMDDetect::Update.
    internal static void Update()
    {
        string dotproductMethod = "generic";
        if (dotproduct == "auto")
        {
            SetDotProduct();
        }
        else if (dotproduct == "generic")
        {
            SetDotProduct();
            dotproductMethod = "generic";
        }
        else
        {
            TessLog.TPrintf("Warning, ignoring unsupported config variable value: dotproduct=" + dotproduct + "\n");
            TessLog.TPrintf("Supported values for dotproduct: auto generic.\n");
            SetDotProduct();
        }
        dotproduct = dotproductMethod;
    }
}
