// Port of Tesseract 5.5.5 src/arch/simddetect.h and src/arch/simddetect.cpp.
// Only the selection point is ported. The float dot product kernels
// (FloatSimdKernels) and the int8 matrix kernels (IntSimdMatrix) are selected
// here: dotproduct "auto" picks the best kernels of the machine, "generic"
// forces the generic float sum and the generic int8 path. The CPU detection is
// done by the Is*Supported properties of System.Runtime.Intrinsics in
// IntSimdMatrix.AvailableKernels and FloatSimdKernels.AvailableKernels.
// CrossDotProducts is only used by training and is not ported.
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

    // True if DotProduct is one of the SIMD kernels, false for the generic sequential sum.
    // The batched LSTM float path (a split sum) is only valid for the kernels.
    internal static bool DotProductIsKernel;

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

    // simddetect.cpp: SetDotProduct. A null kernel is the generic float path.
    private static void SetDotProduct(FloatSimdKernels.Kernel? kernel, bool useIntKernel)
    {
        TanhVector = TanhVectorGeneric;
        LogisticVector = LogisticVectorGeneric;
        FloatToInt8Vector = FloatToInt8VectorGeneric;
        RowDotProducts = RowDotProductsGeneric;
        DotProduct = kernel != null ? kernel.Function : DotProductGeneric;
        DotProductIsKernel = kernel != null;
        IntSimdMatrix.intSimdMatrix = useIntKernel ? IntSimdMatrix.SelectBest() : null;
    }

    // The values of dotproduct that this machine supports, for the warning.
    private static string SupportedValues()
    {
        string text = "auto generic native";
        foreach (FloatSimdKernels.Kernel k in FloatSimdKernels.AvailableKernels)
        {
            text += " " + k.Name;
        }
        return text + " std::inner_product";
    }

    // simddetect.cpp: SIMDDetect::Update. dotproduct is set to the method that is in use:
    // for "auto" the name of the kernel (generic if the environment variable
    // TESSERACT_MANAGED_DOTPRODUCT asks for it). "generic", "native" and "std::inner_product"
    // are the exact sequential sum of DotProductGeneric and switch the int8 SIMD kernels off,
    // so the whole forward pass is the reference path. An unsupported value is ignored with
    // a warning and gives the generic path.
    internal static void Update()
    {
        string dotproductMethod = "generic";
        if (dotproduct == "auto")
        {
            FloatSimdKernels.Kernel? best = FloatSimdKernels.SelectBest();
            SetDotProduct(best, true);
            if (best != null)
            {
                dotproductMethod = best.Name;
            }
        }
        else if (dotproduct == "generic")
        {
            SetDotProduct(null, false);
        }
        else if (dotproduct == "native")
        {
            // DotProductNative has the loop of DotProductGeneric.
            SetDotProduct(null, true);
            dotproductMethod = "native";
        }
        else if (dotproduct == "std::inner_product")
        {
            // std::inner_product adds in the order of the elements, like DotProductGeneric.
            SetDotProduct(null, true);
            dotproductMethod = "std::inner_product";
        }
        else
        {
            FloatSimdKernels.Kernel? named = FloatSimdKernels.Find(dotproduct);
            if (named != null)
            {
                SetDotProduct(named, true);
                dotproductMethod = named.Name;
            }
            else
            {
                TessLog.TPrintf("Warning, ignoring unsupported config variable value: dotproduct=" + dotproduct + "\n");
                TessLog.TPrintf("Supported values for dotproduct: " + SupportedValues() + ".\n");
                SetDotProduct(null, false);
            }
        }
        dotproduct = dotproductMethod;
    }
}
