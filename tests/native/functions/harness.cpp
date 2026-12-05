// Native differential reference for M1.2: lstm/functions, arch/dotproduct,
// arch/intsimdmatrix and the generic selection in arch/simddetect.
// Built with -DNDEBUG -O2 -ffp-contract=off -std=c++17 -DFAST_FLOAT.
// Float values are written as int32 bit patterns, so the C# side can compare
// with BitConverter.SingleToInt32Bits and no tolerance.
#include "functions.h"
#include "dotproduct.h"
#include "intsimdmatrix.h"
#include "simddetect.h"
#include "matrix.h"

#include <cstdint>
#include <cstdio>
#include <cstring>
#include <cmath>
#include <iostream>
#include <vector>

using namespace tesseract;

static uint32_t Next(uint64_t &state) {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(state >> 33);
}

// Float in [-range, range] from the LCG. The C# side does not regenerate
// vectors and scalars (their inputs are in the file). It regenerates only
// DotProduct and IntSimdMatrix, with the helpers below.
static float NextFloat(uint64_t &state, int range) {
    uint32_t r = Next(state);
    int64_t mod = static_cast<int64_t>(range) * 1000000 * 2 + 1;
    int64_t v = static_cast<int64_t>(r % static_cast<uint32_t>(mod)) - static_cast<int64_t>(range) * 1000000;
    return static_cast<float>(v) / 1000000.0f;
}

// DotProduct inputs: float in [-4, 4]. The C# test regenerates the same
// values with the same LCG and the same formula.
static float NextFloatDot(uint64_t &state) {
    uint32_t r = Next(state);
    int v = static_cast<int>(r % 8000001u) - 4000000;
    return static_cast<float>(v) / 1000000.0f;
}

// IntSimdMatrix inputs. The C# test regenerates the same values.
static int8_t NextInt8(uint64_t &state) {
    uint32_t r = Next(state);
    return static_cast<int8_t>(static_cast<int>(r % 255u) - 127);
}

static float NextScale(uint64_t &state) {
    uint32_t r = Next(state);
    int v = static_cast<int>(r % 2000u) + 1;
    return static_cast<float>(v) / 100000.0f;
}

static int32_t Bits(float value) {
    uint32_t bits = 0;
    std::memcpy(&bits, &value, sizeof(bits));
    return static_cast<int32_t>(bits);
}

static void WriteBits(std::ostream &out, const std::vector<float> &values) {
    for (float value : values) {
        out << ' ' << Bits(value);
    }
}

static void WriteBits(const float *values, int count, std::ostream &out) {
    for (int i = 0; i < count; ++i) {
        out << ' ' << Bits(values[i]);
    }
}

static void Tables(std::ostream &out) {
    for (int i = 0; i < kTableSize; ++i) {
        out << "T " << i << ' ' << Bits(TanhTable[i]) << ' ' << Bits(LogisticTable[i]) << '\n';
    }
}

static void Scalars(std::ostream &out) {
    std::vector<float> values;
    const float specials[] = {0.0f, -0.0f, 1e-30f, -1e-30f, 0.5f / 256.0f, 1.0f, -1.0f,
                              15.99f, -15.99f, 4095.0f / 256.0f, -4095.0f / 256.0f, 16.0f, -16.0f,
                              1e30f, -1e30f, 3e38f, -3e38f, 1e3f, -1e3f, 1e6f, -1e6f,
                              1e10f, -1e10f, 1e16f, -1e16f, 1e20f, -1e20f, 100.0f, -100.0f,
                              15.99609375f, -15.99609375f, 0.00390625f, -0.00390625f};
    for (float value : specials) {
        values.push_back(value);
    }
    values.push_back(std::nextafter(15.99609375f, 100.0f));
    values.push_back(std::nextafter(15.99609375f, -100.0f));
    values.push_back(std::nextafter(-15.99609375f, 100.0f));
    values.push_back(std::nextafter(-15.99609375f, -100.0f));
    for (int i = -4100; i <= 4100; i += 7) {
        float value = static_cast<float>(i) / 256.0f;
        values.push_back(value);
        values.push_back(std::nextafter(value, 100.0f));
        values.push_back(std::nextafter(value, -100.0f));
    }
    for (int i = -260; i <= 260; ++i) {
        float value = static_cast<float>(i) / 254.0f;
        values.push_back(value);
        values.push_back(std::nextafter(value, 100.0f));
        values.push_back(std::nextafter(value, -100.0f));
    }
    uint64_t state = 1;
    for (int i = 0; i < 4000; ++i) {
        values.push_back(NextFloat(state, 20));
    }
    FFunc ffunc;
    GFunc gfunc;
    HFunc hfunc;
    ClipFFunc clipf;
    ClipGFunc clipg;
    Relu relu;
    for (float value : values) {
        out << "S " << Bits(value) << ' ' << Bits(Tanh(value)) << ' ' << Bits(Logistic(value)) << ' '
            << Bits(ffunc(value)) << ' ' << Bits(gfunc(value)) << ' ' << Bits(hfunc(value)) << ' '
            << Bits(clipf(value)) << ' ' << Bits(clipg(value)) << ' ' << Bits(relu(value)) << '\n';
    }
}

static std::vector<float> RandomVector(uint64_t &state, int length, int range) {
    std::vector<float> values(length);
    for (int i = 0; i < length; ++i) {
        values[i] = NextFloat(state, range);
    }
    return values;
}

static void VectorUnary(std::ostream &out, int helper, const std::vector<float> &input,
                        const std::vector<float> &output) {
    out << "V " << helper << ' ' << input.size();
    WriteBits(out, input);
    WriteBits(out, output);
    out << '\n';
}

static void Vectors(std::ostream &out) {
    const int lengths[] = {0, 1, 2, 3, 4, 5, 7, 8, 9, 15, 16, 17, 31, 32, 33, 63, 64, 65, 100, 255, 256, 257};
    uint64_t state = 0x5EED1234ULL;
    for (int length : lengths) {
        std::vector<float> input = RandomVector(state, length, 4);
        {
            std::vector<float> work = input;
            FuncInplace<ClipFFunc>(length, work.data());
            VectorUnary(out, 0, input, work);
        }
        {
            std::vector<float> work = input;
            FuncInplace<ClipGFunc>(length, work.data());
            VectorUnary(out, 1, input, work);
        }
        {
            std::vector<float> work = input;
            FuncInplace<Relu>(length, work.data());
            VectorUnary(out, 2, input, work);
        }
        {
            std::vector<float> work = input;
            FuncInplace<FFunc>(length, work.data());
            VectorUnary(out, 3, input, work);
        }
        {
            std::vector<float> work = input;
            FuncInplace<GFunc>(length, work.data());
            VectorUnary(out, 4, input, work);
        }
        {
            std::vector<float> work = input;
            FuncInplace<HFunc>(length, work.data());
            VectorUnary(out, 5, input, work);
        }
        {
            std::vector<float> u = RandomVector(state, length, 4);
            std::vector<float> v = RandomVector(state, length, 4);
            std::vector<float> work(length);
            FuncMultiply<Relu>(u.data(), v.data(), length, work.data());
            out << "V 6 " << length;
            WriteBits(out, u);
            WriteBits(out, v);
            WriteBits(out, work);
            out << '\n';
        }
        {
            std::vector<float> u = RandomVector(state, length, 4);
            std::vector<float> v = RandomVector(state, length, 4);
            std::vector<float> work(length);
            FuncMultiply<HFunc>(u.data(), v.data(), length, work.data());
            out << "V 7 " << length;
            WriteBits(out, u);
            WriteBits(out, v);
            WriteBits(out, work);
            out << '\n';
        }
        {
            std::vector<float> u = RandomVector(state, length, 4);
            std::vector<float> v = RandomVector(state, length, 4);
            std::vector<float> work = v;
            FuncMultiply<HFunc>(u.data(), work.data(), length, work.data());
            out << "V 8 " << length;
            WriteBits(out, u);
            WriteBits(out, v);
            WriteBits(out, work);
            out << '\n';
        }
        {
            std::vector<float> work = input;
            SoftmaxInPlace(length, work.data());
            VectorUnary(out, 9, input, work);
        }
        {
            std::vector<float> work(length, 12345.0f);
            CopyVector(length, input.data(), work.data());
            VectorUnary(out, 10, input, work);
        }
        {
            std::vector<float> src = RandomVector(state, length, 4);
            std::vector<float> work = input;
            MultiplyVectorsInPlace(length, src.data(), work.data());
            out << "V 11 " << length;
            WriteBits(out, src);
            WriteBits(out, input);
            WriteBits(out, work);
            out << '\n';
        }
        {
            std::vector<float> u = RandomVector(state, length, 4);
            std::vector<float> v = RandomVector(state, length, 4);
            std::vector<float> work = RandomVector(state, length, 4);
            std::vector<float> initial = work;
            MultiplyAccumulate(length, u.data(), v.data(), work.data());
            out << "V 12 " << length;
            WriteBits(out, u);
            WriteBits(out, v);
            WriteBits(out, initial);
            WriteBits(out, work);
            out << '\n';
        }
        {
            std::vector<float> work(length, 12345.0f);
            ZeroVector<TFloat>(length, work.data());
            out << "V 13 " << length;
            WriteBits(out, work);
            out << '\n';
        }
        {
            std::vector<int8_t> work(length, 99);
            ZeroVector<int8_t>(length, work.data());
            out << "V 14 " << length;
            for (int i = 0; i < length; ++i) {
                out << ' ' << static_cast<int>(work[i]);
            }
            out << '\n';
        }
        {
            std::vector<float> work = RandomVector(state, length, 200);
            std::vector<float> initial = work;
            ClipVector<TFloat>(length, -100.0f, 100.0f, work.data());
            out << "V 15 " << length << ' ' << Bits(-100.0f) << ' ' << Bits(100.0f);
            WriteBits(out, initial);
            WriteBits(out, work);
            out << '\n';
        }
        {
            std::vector<float> work = input;
            int nf = length >= 4 ? 4 : length;
            CodeInBinary(length, nf, work.data());
            out << "V 16 " << length << ' ' << nf;
            WriteBits(out, input);
            WriteBits(out, work);
            out << '\n';
        }
        {
            std::vector<float> work(length);
            TanhVector(length, input.data(), work.data());
            VectorUnary(out, 17, input, work);
        }
        {
            std::vector<float> work = input;
            TanhVector(length, work.data(), work.data());
            VectorUnary(out, 18, input, work);
        }
        {
            std::vector<float> work(length);
            LogisticVector(length, input.data(), work.data());
            VectorUnary(out, 19, input, work);
        }
        {
            std::vector<float> work = input;
            LogisticVector(length, work.data(), work.data());
            VectorUnary(out, 20, input, work);
        }
        {
            std::vector<int8_t> work(length);
            FloatToInt8Vector(length, input.data(), work.data());
            out << "V 21 " << length;
            WriteBits(out, input);
            for (int i = 0; i < length; ++i) {
                out << ' ' << static_cast<int>(work[i]);
            }
            out << '\n';
        }
    }
    // Softmax edge vectors with large offsets.
    const std::vector<std::vector<float>> softmax_edges = {
        {0.0f}, {1000.0f, 1000.0f}, {-1000.0f, -1000.0f}, {86.0f, 0.0f, -86.0f},
        {100.0f, 0.0f, -100.0f}, {1000.0f, 1001.0f, 999.0f}, {-0.0f, 0.0f}};
    for (const auto &edge : softmax_edges) {
        std::vector<float> work = edge;
        SoftmaxInPlace(static_cast<int>(work.size()), work.data());
        VectorUnary(out, 9, edge, work);
    }
    // CodeInBinary edges: nf <= 0 and nf > n leave the vector unchanged.
    for (int nf : {-1, 0, 6, 100}) {
        std::vector<float> input = RandomVector(state, 5, 4);
        std::vector<float> work = input;
        CodeInBinary(5, nf, work.data());
        out << "V 16 5 " << nf;
        WriteBits(out, input);
        WriteBits(out, work);
        out << '\n';
    }
    // ClipVector with other bounds.
    const float clip_bounds[][2] = {{-1.0f, 1.0f}, {-1.5f, 1.5f}, {0.0f, 1.0f}, {-1.0f, 0.0f}};
    for (const auto &bounds : clip_bounds) {
        std::vector<float> initial = RandomVector(state, 100, 4);
        std::vector<float> work = initial;
        ClipVector<TFloat>(100, bounds[0], bounds[1], work.data());
        out << "V 15 100 " << Bits(bounds[0]) << ' ' << Bits(bounds[1]);
        WriteBits(out, initial);
        WriteBits(out, work);
        out << '\n';
    }
    // RowDotProducts with small sizes and padded strides.
    const int row_cases[][3] = {{0, 0, 0}, {1, 1, 1}, {2, 5, 3}, {3, 4, 4}, {4, 8, 5},
                                {5, 16, 16}, {8, 33, 33}, {10, 53, 50}, {1, 7, 4}, {7, 9, 9}};
    for (const auto &row_case : row_cases) {
        int num_rows = row_case[0];
        int w_stride = row_case[1];
        int n = row_case[2];
        std::vector<float> w(num_rows * w_stride);
        for (auto &value : w) {
            value = NextFloat(state, 4);
        }
        std::vector<float> u = RandomVector(state, n, 4);
        std::vector<float> v(num_rows);
        RowDotProducts(w.data(), w_stride, num_rows, u.data(), n, v.data());
        out << "V 22 " << num_rows << ' ' << w_stride << ' ' << n;
        WriteBits(out, w);
        WriteBits(out, u);
        WriteBits(out, v);
        out << '\n';
    }
}

static void DotProducts(std::ostream &out) {
    for (int n = 0; n <= 1100; ++n) {
        uint64_t state = 0xC0FFEEULL + static_cast<uint64_t>(n);
        std::vector<float> u(n);
        std::vector<float> v(n);
        for (int i = 0; i < n; ++i) {
            u[i] = NextFloatDot(state);
        }
        for (int i = 0; i < n; ++i) {
            v[i] = NextFloatDot(state);
        }
        float result = DotProduct(u.data(), v.data(), n);
        out << "D " << n << ' ' << Bits(result) << '\n';
    }
}

static void IntMatrices(std::ostream &out) {
    // Edge sizes for the tail mod 4, then random sizes.
    const int edge_sizes[][2] = {{1, 1}, {1, 600}, {2, 1}, {3, 2}, {4, 3}, {5, 4}, {6, 5},
                                 {7, 6}, {8, 7}, {9, 8}, {69, 599}, {70, 600}, {70, 1}, {1, 599}};
    int case_index = 0;
    auto run_case = [&](int num_out, int num_in) {
        uint64_t state = 0xBADC0DEULL + static_cast<uint64_t>(case_index);
        GENERIC_2D_ARRAY<int8_t> w(num_out, num_in + 1, 0);
        for (int i = 0; i < num_out; ++i) {
            for (int j = 0; j < num_in + 1; ++j) {
                w(i, j) = NextInt8(state);
            }
        }
        std::vector<int8_t> u(num_in);
        for (int i = 0; i < num_in; ++i) {
            u[i] = NextInt8(state);
        }
        std::vector<TFloat> scales(num_out);
        for (int i = 0; i < num_out; ++i) {
            scales[i] = NextScale(state);
        }
        std::vector<TFloat> v(num_out);
        IntSimdMatrix::MatrixDotVector(w, scales, u.data(), v.data());
        out << "M " << case_index << ' ' << num_out << ' ' << num_in;
        for (float value : v) {
            out << ' ' << Bits(value);
        }
        out << '\n';
        ++case_index;
    };
    for (const auto &edge : edge_sizes) {
        run_case(edge[0], edge[1]);
    }
    uint64_t size_state = 0x51CEULL;
    for (int i = 0; i < 286; ++i) {
        int num_out = 1 + static_cast<int>(Next(size_state) % 70u);
        int num_in = 1 + static_cast<int>(Next(size_state) % 600u);
        run_case(num_out, num_in);
    }
    // Extreme weights and inputs: the largest products, to catch overflow.
    const int8_t extremes[] = {INT8_MIN, INT8_MAX};
    const int extreme_out[] = {1, 7, 8, 9, 33};
    const int extreme_in[] = {1, 15, 16, 17, 100};
    for (int8_t weight : extremes) {
        for (int8_t input : extremes) {
            for (int num_out : extreme_out) {
                for (int num_in : extreme_in) {
                    GENERIC_2D_ARRAY<int8_t> w(num_out, num_in + 1, weight);
                    std::vector<int8_t> u(num_in, input);
                    std::vector<TFloat> scales(num_out, 1.0f);
                    std::vector<TFloat> v(num_out);
                    IntSimdMatrix::MatrixDotVector(w, scales, u.data(), v.data());
                    out << "X " << static_cast<int>(weight) << ' ' << static_cast<int>(input) << ' '
                        << num_out << ' ' << num_in;
                    for (float value : v) {
                        out << ' ' << Bits(value);
                    }
                    out << '\n';
                }
            }
        }
    }
}

// glibc dispatches expf to a -mfma -mavx2 build on CPUs with FMA and AVX2 and
// to a plain SSE2 build otherwise. Over [-104, 89] the two variants disagree on
// exactly two floats, 0x4202422f and 0xc27c65d9 (the second inside the range
// softmax can feed), so the reference is only meaningful on the FMA variant.
// Probe expf itself: a CPU-feature test would pass on a machine where the
// dynamic loader picked the other variant anyway.
// The inputs are volatile so that the compiler cannot fold expf at compile time
// with its own correctly rounded constant folder (GCC does that with MPFR, and
// the folded value happens to match the SSE2 variant on the first input).
static const char *ExpfReferenceProblem() {
    static volatile uint32_t inputs[2] = {0xc27c65d9u, 0x4202422fu};
    const uint32_t expected[2] = {0x11fa2993u, 0x56fc9f1cu};
    for (int i = 0; i < 2; ++i) {
        uint32_t input = inputs[i];
        float x;
        std::memcpy(&x, &input, sizeof(x));
        float y = expf(x);
        uint32_t bits;
        std::memcpy(&bits, &y, sizeof(bits));
        if (bits != expected[i]) {
            return "expf is not the glibc FMA variant: the reference needs a CPU with FMA and AVX2.";
        }
    }
    return nullptr;
}

// glibc e_expf.c: exhaustive block hashes for every float bit pattern in the
// real input range, plus the special values. Softmax feeds exp Clipped to
// [-86, 0], which sits inside [-104, 89]. Floats are enumerated as uint32
// bit patterns: positives 0x00000000..0x42B20000 (0 .. 89) and negatives
// 0x80000000..0xC2D00000 (-0 .. -104). Each block hashes 2^20 patterns with
// 64-bit FNV-1a; the C# test recomputes the same blocks.
static void ExhaustiveExpf(std::ostream &out) {
    // Every float the harness can feed to expf, with the same bits as on the x86_64
    // reference. x86 sets the quiet bit of a signalling NaN in a float operation;
    // C# addition on other CPUs may quiet it differently, so the port does this
    // explicitly and the specials below cover the payload cases.
    const uint32_t kBlockMask = 0xFFFFFu;
    const uint32_t kBlocks[2][2] = {{0x00000000u, 0x42B20000u}, {0x80000000u, 0xC2D00000u}};
    for (const auto &range : kBlocks) {
        uint32_t start = range[0];
        uint32_t end = range[1];
        uint32_t blockStart = start;
        uint64_t hash = UINT64_C(14695981039346656037);
        for (uint32_t bits = start;; ++bits) {
            float x;
            std::memcpy(&x, &bits, sizeof(x));
            float y = expf(x);
            uint32_t yBits;
            std::memcpy(&yBits, &y, sizeof(yBits));
            hash ^= yBits;
            hash *= UINT64_C(1099511628211);
            if ((bits & kBlockMask) == kBlockMask || bits == end) {
                out << "E " << blockStart << ' ' << (bits - blockStart + 1) << ' ' << hash << '\n';
                hash = UINT64_C(14695981039346656037);
                blockStart = bits + 1;
            }
            if (bits == end) {
                break;
            }
        }
    }
    // Special values: exact input and output bit patterns, no hashing.
    const uint32_t kSpecials[] = {
        0x00000000u, 0x80000000u, 0x7f800000u, 0xff800000u, 0x7fc00000u,
        0xffc00000u, 0x7fc12345u, 0x7f800001u, 0x7f7fffffu, 0x00000001u,
        0x80000001u, 0x3f800000u, 0xbf800000u, 0x42b20000u, 0xc2d00000u,
        0x42b00000u, 0xc2b00000u, 0x42b17217u, 0x42b17218u, 0xc2cff1b4u,
        0xc2cff1b5u, 0xc2cff1b3u, 0x4cbebc20u,
    };
    for (uint32_t bits : kSpecials) {
        float x;
        std::memcpy(&x, &bits, sizeof(x));
        float y = expf(x);
        uint32_t yBits;
        std::memcpy(&yBits, &y, sizeof(yBits));
        out << "P " << bits << ' ' << yBits << '\n';
    }
}

int main(int argc, char **argv) {
    if (argc != 2) {
        std::cerr << "Usage: functions-harness output-file\n";
        return 2;
    }
    if (const char *problem = ExpfReferenceProblem()) {
        std::cerr << problem << '\n';
        return 3;
    }
    std::freopen(argv[1], "w", stdout);
    Tables(std::cout);
    Scalars(std::cout);
    Vectors(std::cout);
    DotProducts(std::cout);
    IntMatrices(std::cout);
    ExhaustiveExpf(std::cout);
    std::cout.flush();
    return std::cout ? 0 : 1;
}
