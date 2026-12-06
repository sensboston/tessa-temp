// Port of Tesseract 5.5.5 src/arch/simddetect.h and src/arch/simddetect.cpp.
// Only the selection point is ported. The float functions are generic for
// now (M6.2). The int8 matrix kernels (IntSimdMatrix) are selected here:
// dotproduct "auto" picks the best kernel of the machine, "generic" forces the
// generic path. The CPU detection is done by the Is*Supported properties of
// System.Runtime.Intrinsics in IntSimdMatrix.AvailableKernels. CrossDotProducts
// is only used by training and is not ported.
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
    private static void SetDotProduct(bool useIntKernel)
    {
        TanhVector = TanhVectorGeneric;
        LogisticVector = LogisticVectorGeneric;
        FloatToInt8Vector = FloatToInt8VectorGeneric;
        RowDotProducts = RowDotProductsGeneric;
        DotProduct = DotProductGeneric;
        IntSimdMatrix.intSimdMatrix = useIntKernel ? IntSimdMatrix.SelectBest() : null;
    }

    // simddetect.cpp: SIMDDetect::Update.
    internal static void Update()
    {
        string dotproductMethod = "generic";
        if (dotproduct == "auto")
        {
            SetDotProduct(true);
        }
        else if (dotproduct == "generic")
        {
            SetDotProduct(false);
            dotproductMethod = "generic";
        }
        else
        {
            TessLog.TPrintf("Warning, ignoring unsupported config variable value: dotproduct=" + dotproduct + "\n");
            TessLog.TPrintf("Supported values for dotproduct: auto generic.\n");
            SetDotProduct(false);
        }
        dotproduct = dotproductMethod;
    }
}
