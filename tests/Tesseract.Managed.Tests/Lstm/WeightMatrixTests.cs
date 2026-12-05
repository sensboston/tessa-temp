// Ports of the upstream 5.5.5 unit tests that need no training code:
// unittest/weightmatrix_deserialize_test.cc, weightmatrix_intdim_test.cc,
// weightmatrix_product_test.cc (the forward part), weightmatrix_range_test.cc and
// weightmatrix_scales_test.cc. The build is FAST_FLOAT, as the reference.
//
// Skipped, with reasons:
// - weightmatrix_product_test.cc: SumOuterTransposed (training), the VectorDotMatrix
//   half of TestVectorProducts (training, backward), the FMA test (the port has only the
//   generic dot product, upstream skips it without FMA support too).
// - weightmatrix_scales_test.cc AcceptsLegacyFullScales: upstream compiles it only
//   without FAST_FLOAT. RejectsLegacyFullScalesUnderFastFloat below pins the FAST_FLOAT behavior.
// - weightmatrix_intdim_test.cc RejectsZeroDim2: upstream skips it when no SIMD int backend
//   is active (the reference is generic). The check itself is unconditional in
//   WeightMatrix::DeSerialize, so RejectsZeroDim2WithGenericBackend runs it.
using System;
using Tesseract.Arch;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;
using static Tesseract.Tests.Lstm.WeightMatrixTestHelper;

namespace Tesseract.Tests.Lstm;

// weightmatrix_deserialize_test.cc.
public sealed class WeightMatrixDeSerializeTests
{
    private static byte[] MakeWeightMatrixBlob(byte mode)
    {
        // InitWeightsFloat(3, 4, false, 1.0f, nullptr) and Serialize(false, &fp).
        byte[] blob = MakeFloatWeightMatrix(3, 4, 1.0f, null);
        blob[0] = mode;
        return blob;
    }

    private static bool DeSerializeWithMode(byte mode, WeightMatrix m)
    {
        return DeserializeWeightMatrix(MakeWeightMatrixBlob(mode), m);
    }

    [Fact]
    public void AcceptsDoubleFlagMode()
    {
        var m = new WeightMatrix();
        Assert.True(DeSerializeWithMode(128, m)); // kDoubleFlag
        Assert.Equal(3, m.Dim1);
        Assert.Equal(4, m.Dim2);
    }

    [Fact]
    public void RejectsOldFormatMode()
    {
        var m = new WeightMatrix();
        Assert.False(DeSerializeWithMode(0, m));
    }

    [Fact]
    public void RejectsOldFormatModeWithFlags()
    {
        var m = new WeightMatrix();
        Assert.False(DeSerializeWithMode(1, m)); // kInt8Flag only
        Assert.False(DeSerializeWithMode(4, m)); // kAdamFlag only
        Assert.False(DeSerializeWithMode(5, m)); // kInt8Flag | kAdamFlag
    }
}

// weightmatrix_intdim_test.cc.
public sealed class WeightMatrixIntDimTests
{
    private readonly ITestOutputHelper output;

    public WeightMatrixIntDimTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void AcceptsValidIntMatrix()
    {
        var m = new WeightMatrix();
        Assert.True(DeserializeWeightMatrix(MakeIntWeightMatrix(2, 2, 2), m));
    }

    [Fact]
    public void RejectsZeroDim2()
    {
        if (IntSimdMatrix.intSimdMatrix == null)
        {
            output.WriteLine("No SIMD int backend active; the vulnerable path is unreachable (skipped, as upstream).");
            return;
        }
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeIntWeightMatrix(2, 0, 0), m));
    }

    // Extra: the dim2 check is not conditional on the backend.
    [Fact]
    public void RejectsZeroDim2WithGenericBackend()
    {
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeIntWeightMatrix(2, 0, 0), m));
    }

    [Fact]
    public void RejectsZeroDim1()
    {
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeIntWeightMatrix(0, 2, 0), m));
    }
}

// weightmatrix_range_test.cc.
public sealed class WeightMatrixRangeTests
{
    private static void PutDouble(byte[] blob, int offset, double value)
    {
        PutDoubleBits(blob, offset, unchecked((ulong)BitConverter.DoubleToInt64Bits(value)));
    }

    private static void PutDoubleBits(byte[] blob, int offset, ulong bits)
    {
        Assert.True(offset + 8 <= blob.Length);
        for (int i = 0; i < 8; ++i)
        {
            blob[offset + i] = (byte)((bits >> (8 * i)) & 0xFF);
        }
    }

    private static byte[] MakeFloatWeightMatrixWithFirst(double firstWeight)
    {
        byte[] blob = MakeFloatWeightMatrix(3, 4, 1.0f, null);
        PutDouble(blob, 1 + 4 + 4 + 8, firstWeight);
        return blob;
    }

    private static byte[] MakeIntWeightMatrixWithScale(double firstScale)
    {
        byte[] blob = MakeIntWeightMatrix(2, 2, 2);
        PutDouble(blob, 1 + 4 + 4 + 1 + 2 * 2 + 4, firstScale);
        return blob;
    }

    [Fact]
    public void AcceptsWeightsInFloatRange()
    {
        var m = new WeightMatrix();
        Assert.True(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(1.0), m));
        Assert.True(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(-1.0), m));
        Assert.True(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(0.0), m));
        Assert.True(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(float.MaxValue), m));
        Assert.True(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(-float.MaxValue), m));
        Assert.True(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(1e-300), m));
    }

    [Fact]
    public void RejectsWeightsBeyondFloatRange()
    {
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(1e300), m));
        Assert.False(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(-1e300), m));
        Assert.False(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(3.5e38), m));
        Assert.False(DeserializeWeightMatrix(
            MakeFloatWeightMatrixWithFirst(Math.BitIncrement((double)float.MaxValue)), m));
    }

    [Fact]
    public void RejectsNonFiniteWeights()
    {
        const ulong snanBits = 0x7ff4000000000000UL;
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(double.PositiveInfinity), m));
        Assert.False(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(double.NegativeInfinity), m));
        Assert.False(DeserializeWeightMatrix(MakeFloatWeightMatrixWithFirst(double.NaN), m));
        byte[] snanBlob = MakeFloatWeightMatrix(3, 4, 1.0f, null);
        PutDoubleBits(snanBlob, 1 + 4 + 4 + 8, snanBits);
        Assert.False(DeserializeWeightMatrix(snanBlob, m));
    }

    [Fact]
    public void RejectsScalesBeyondFloatRange()
    {
        var m = new WeightMatrix();
        Assert.True(DeserializeWeightMatrix(MakeIntWeightMatrixWithScale(1.0), m));
        Assert.False(DeserializeWeightMatrix(MakeIntWeightMatrixWithScale(1e300), m));
        Assert.False(DeserializeWeightMatrix(MakeIntWeightMatrixWithScale(double.PositiveInfinity), m));
        Assert.False(DeserializeWeightMatrix(MakeIntWeightMatrixWithScale(double.NaN), m));
    }
}

// weightmatrix_scales_test.cc.
public sealed class WeightMatrixScalesTests
{
    [Fact]
    public void AcceptsScalesMatchingDim1()
    {
        var m = new WeightMatrix();
        Assert.True(DeserializeWeightMatrix(MakeIntWeightMatrix(2, 2, 2), m));
    }

    [Fact]
    public void AcceptsRoundedScales()
    {
        var m = new WeightMatrix();
        Assert.True(DeserializeWeightMatrix(MakeIntWeightMatrix(2, 2, 4), m));
    }

    [Fact]
    public void RejectsNoScales()
    {
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeIntWeightMatrix(2, 2, 0), m));
    }

    [Fact]
    public void RejectsTooFewScales()
    {
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeIntWeightMatrix(2, 2, 1), m));
    }

    [Fact]
    public void RejectsLegacyShortScales()
    {
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeLegacyIntWeightMatrix(2, 2, 1), m));
    }

    // Extra: upstream AcceptsLegacyFullScales exists only without FAST_FLOAT. With FAST_FLOAT
    // the old format is rejected whatever the scales are.
    [Fact]
    public void RejectsLegacyFullScalesUnderFastFloat()
    {
        var m = new WeightMatrix();
        Assert.False(DeserializeWeightMatrix(MakeLegacyIntWeightMatrix(2, 2, 2), m));
    }
}

// weightmatrix_product_test.cc (forward products).
public sealed class WeightMatrixProductTests
{
    private const double kRelativeTolerance = 1e-5;
    private const double kAbsoluteTolerance = 1e-6;

    private readonly TRand randomizer = new TRand();

    public WeightMatrixProductTests()
    {
        randomizer.set_seed(42);
    }

    private float[] RandomVector(int size)
    {
        var v = new float[size];
        for (int i = 0; i < size; ++i)
        {
            v[i] = (float)randomizer.SignedRand(1.0);
        }
        return v;
    }

    private static void ExpectClose(double expected, double sumAbs, float actual, string what, int no, int ni, int index)
    {
        double tolerance = kRelativeTolerance * sumAbs + kAbsoluteTolerance;
        Assert.True(Math.Abs(expected - actual) <= tolerance,
            what + " for no=" + no + ", ni=" + ni + ", index=" + index + ": expected " + expected + ", got " + actual + ".");
    }

    // Stands in for InitWeightsFloat(no, ni + 1, false, 1.0f, &randomizer_).
    private WeightMatrix NewFloatMatrix(int no, int ni)
    {
        var matrix = new WeightMatrix();
        Assert.True(DeserializeWeightMatrix(MakeFloatWeightMatrix(no, ni, 1.0f, randomizer), matrix));
        return matrix;
    }

    // Tests the products with vectors for no outputs and ni inputs.
    private void TestVectorProducts(int no, int ni)
    {
        WeightMatrix matrix = NewFloatMatrix(no, ni + 1);

        // Forward: v = W u with the bias in the last column of W.
        // The extra element detects writes beyond the end of the result.
        const float kGuard = 12345;
        float[] u = RandomVector(ni);
        var v = new float[no + 1];
        Array.Fill(v, kGuard);
        matrix.MatrixDotVector(u, v);
        for (int i = 0; i < no; ++i)
        {
            ReadOnlySpan<float> w = matrix.GetWeights(i);
            double expected = w[ni];
            double sumAbs = Math.Abs((double)w[ni]);
            for (int j = 0; j < ni; ++j)
            {
                double product = (double)w[j] * u[j];
                expected += product;
                sumAbs += Math.Abs(product);
            }
            ExpectClose(expected, sumAbs, v[i], "MatrixDotVector", no, ni, i);
        }
        Assert.Equal(kGuard, v[no]);

        // Backward (VectorDotMatrix) is training code and is not ported. The random
        // vector is still drawn, so the sequence of later draws equals upstream.
        RandomVector(no);
    }

    private void TestAllVectorProducts()
    {
        // Sizes around the block sizes of the SIMD code and some sizes of real networks.
        int[] sizes = { 1, 2, 3, 4, 5, 7, 8, 9, 11, 12, 13, 16, 17, 31, 32, 33, 47, 48, 49, 63, 111 };
        foreach (int no in sizes)
        {
            foreach (int ni in sizes)
            {
                TestVectorProducts(no, ni);
            }
        }
        TestVectorProducts(192, 288);
    }

    // Tests the product of int weights with a float input, which is used for the
    // first layer of an int model, for no outputs and ni inputs.
    private void TestFloatInputForIntWeights(int no, int ni)
    {
        // Stands in for InitWeightsFloat(no, ni + 1, ...) and ConvertToInt().
        byte[] floatBlob = MakeFloatWeightMatrix(no, ni + 1, 1.0f, randomizer);
        var matrix = new WeightMatrix();
        Assert.True(DeserializeWeightMatrix(ConvertFloatBlobToInt(floatBlob, no, ni + 1), matrix));
        matrix.InitFloatFromInt();
        // The SIMD code for an int8 input reads and writes rounded sizes.
        int roundedNi = matrix.RoundInputs(ni + 1);
        int roundedNo = no;
        if (IntSimdMatrix.intSimdMatrix != null)
        {
            roundedNo = IntSimdMatrix.intSimdMatrix.RoundOutputs(no);
        }
        var intU = new sbyte[roundedNi];
        var u = new float[ni];
        var twiceU = new float[ni];
        var zeroU = new float[ni];
        for (int j = 0; j < ni; ++j)
        {
            intU[j] = (sbyte)Helpers.IntCastRounded(randomizer.SignedRand(sbyte.MaxValue));
            u[j] = (float)intU[j] / sbyte.MaxValue;
            twiceU[j] = 2 * u[j];
        }
        var intV = new float[roundedNo];
        var v = new float[no];
        var twiceV = new float[no];
        var zeroV = new float[no];
        matrix.MatrixDotVector(intU, intV);
        matrix.MatrixDotVector(u, v);
        matrix.MatrixDotVector(twiceU, twiceV);
        matrix.MatrixDotVector(zeroU, zeroV);
        // The weights and the inputs are not larger than 1.
        double tolerance = kRelativeTolerance * (ni + 1) + kAbsoluteTolerance;
        for (int i = 0; i < no; ++i)
        {
            // The same input as int8 and as float gives the same result.
            Assert.True(Math.Abs((double)intV[i] - v[i]) <= tolerance,
                "float input for no=" + no + ", ni=" + ni + ", index=" + i + ": " + intV[i] + " vs " + v[i] + ".");
            // A float input is not clipped to the range of an int8 input:
            // W (2 u) + b = 2 (W u + b) - b.
            Assert.True(Math.Abs(2.0 * v[i] - zeroV[i] - twiceV[i]) <= 4 * tolerance,
                "large float input for no=" + no + ", ni=" + ni + ", index=" + i + ".");
        }
    }

    private static void SelectDotProduct(string name)
    {
        // Like the parameter dotproduct or the environment variable DOTPRODUCT do.
        SimdDetect.dotproduct = name;
        SimdDetect.Update();
    }

    [Fact]
    public void VectorProducts()
    {
        TestAllVectorProducts();
    }

    [Fact]
    public void FloatInputForIntWeights()
    {
        int[] sizes = { 1, 2, 3, 4, 5, 8, 9, 16, 17, 33, 48 };
        foreach (int no in sizes)
        {
            foreach (int ni in sizes)
            {
                TestFloatInputForIntWeights(no, ni);
            }
        }
    }

    [Fact]
    public void Generic()
    {
        SelectDotProduct("generic");
        TestAllVectorProducts();
    }
}
