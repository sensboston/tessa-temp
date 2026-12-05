// Native differential reference for M1.3 (a): lstm/weightmatrix on random matrices.
// Built against the real upstream 5.5.5 weightmatrix.cpp, arch/intsimdmatrix.cpp,
// arch/dotproduct.cpp and arch/simddetect.cpp (no copies, no reimplementations),
// with -DNDEBUG -O2 -ffp-contract=off -DFAST_FLOAT -fno-access-control. The
// last flag lets the harness read the private matrices (wf_, wi_, scales_) of the
// unchanged class to hash them as loaded. The build has no HAVE_AVX2 and similar
// macros, so SIMDDetect selects the generic functions and intSimdMatrix is null.
//
// Output lines (floats are int32 bit patterns, so the C# side compares bits only):
//   B <case> <mode I|F> <no> <ni> <hex blob>      matrix serialized by the real code
//   L <case> <ok> <int> <dim1> <dim2> <nscales> <remaining> <sha_w> <sha_s>
//                                                  real DeSerialize of that blob
//   P8 <case> <k> <bits...>                        int8 input MatrixDotVector (int mode)
//   FI <case> <sha>                                weights after InitFloatFromInt
//   PF <case> <k> <bits...>                        float input MatrixDotVector
//   PA <case> <k> <bits...>                        MultiplyAccumulate (1 x n float matrix)
//   M <id> <training> <ok> <int> <dim1> <dim2> <nscales> <remaining> <hex blob>
//                                                  mutated blobs: accept / reject and state
// The C# test regenerates the inputs of P8, PF and PA with the same LCG.
#include <algorithm>
#include <cfloat>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <iostream>
#include <memory>
#include <string>
#include <vector>

#include "dotproduct.h"
#include "helpers.h"
#include "intsimdmatrix.h"
#include "serialis.h"
#include "simddetect.h"
#include "weightmatrix.h"

using namespace tesseract;

static uint32_t Next(uint64_t &state) {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(state >> 33);
}

// Float in [-range, range] from the LCG (same formula as the M1.2 harness).
static float NextFloat(uint64_t &state, int range) {
    uint32_t r = Next(state);
    int64_t mod = static_cast<int64_t>(range) * 1000000 * 2 + 1;
    int64_t v = static_cast<int64_t>(r % static_cast<uint32_t>(mod)) - static_cast<int64_t>(range) * 1000000;
    return static_cast<float>(v) / 1000000.0f;
}

static int8_t NextInt8(uint64_t &state) {
    uint32_t r = Next(state);
    return static_cast<int8_t>(static_cast<int>(r % 255u) - 127);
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

// SHA-256 (FIPS 180-4), small and self contained, to hash the loaded weights.
struct Sha256 {
    uint32_t h[8] = {0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a,
                     0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19};
    uint8_t buf[64];
    size_t buflen = 0;
    uint64_t total = 0;
    static uint32_t Rotr(uint32_t x, int n) { return (x >> n) | (x << (32 - n)); }
    void Block(const uint8_t *p) {
        static const uint32_t k[64] = {
            0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
            0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
            0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
            0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
            0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
            0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
            0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
            0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2};
        uint32_t w[64];
        for (int i = 0; i < 16; ++i) {
            w[i] = (uint32_t(p[4 * i]) << 24) | (uint32_t(p[4 * i + 1]) << 16) |
                   (uint32_t(p[4 * i + 2]) << 8) | uint32_t(p[4 * i + 3]);
        }
        for (int i = 16; i < 64; ++i) {
            uint32_t s0 = Rotr(w[i - 15], 7) ^ Rotr(w[i - 15], 18) ^ (w[i - 15] >> 3);
            uint32_t s1 = Rotr(w[i - 2], 17) ^ Rotr(w[i - 2], 19) ^ (w[i - 2] >> 10);
            w[i] = w[i - 16] + s0 + w[i - 7] + s1;
        }
        uint32_t a = h[0], b = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], hh = h[7];
        for (int i = 0; i < 64; ++i) {
            uint32_t s1 = Rotr(e, 6) ^ Rotr(e, 11) ^ Rotr(e, 25);
            uint32_t ch = (e & f) ^ (~e & g);
            uint32_t t1 = hh + s1 + ch + k[i] + w[i];
            uint32_t s0 = Rotr(a, 2) ^ Rotr(a, 13) ^ Rotr(a, 22);
            uint32_t mj = (a & b) ^ (a & c) ^ (b & c);
            uint32_t t2 = s0 + mj;
            hh = g; g = f; f = e; e = d + t1; d = c; c = b; b = a; a = t1 + t2;
        }
        h[0] += a; h[1] += b; h[2] += c; h[3] += d; h[4] += e; h[5] += f; h[6] += g; h[7] += hh;
    }
    void Update(const void *data, size_t len) {
        const uint8_t *p = static_cast<const uint8_t *>(data);
        total += len;
        while (len > 0) {
            size_t n = std::min(len, sizeof(buf) - buflen);
            std::memcpy(buf + buflen, p, n);
            buflen += n;
            p += n;
            len -= n;
            if (buflen == sizeof(buf)) {
                Block(buf);
                buflen = 0;
            }
        }
    }
    std::string Final() {
        uint64_t bits = total * 8;
        uint8_t pad = 0x80;
        Update(&pad, 1);
        uint8_t zero = 0;
        while (buflen != 56) {
            Update(&zero, 1);
        }
        uint8_t len[8];
        for (int i = 0; i < 8; ++i) {
            len[i] = static_cast<uint8_t>(bits >> (56 - 8 * i));
        }
        Update(len, 8);
        char out[65];
        for (int i = 0; i < 8; ++i) {
            std::snprintf(out + 8 * i, 9, "%08x", h[i]);
        }
        return std::string(out, 64);
    }
};

static std::string Sha(const void *data, size_t len) {
    Sha256 sha;
    if (len > 0) {
        sha.Update(data, len);
    }
    return sha.Final();
}

static std::string Hex(const std::vector<char> &blob) {
    static const char digits[] = "0123456789abcdef";
    std::string s;
    s.reserve(blob.size() * 2);
    for (char c : blob) {
        uint8_t b = static_cast<uint8_t>(c);
        s.push_back(digits[b >> 4]);
        s.push_back(digits[b & 15]);
    }
    return s;
}

// The real code makes and serializes the matrix: InitWeightsFloat, then ConvertToInt.
static std::vector<char> MakeBlob(bool int_mode, int no, int ni, float range, uint64_t seed) {
    TRand rnd;
    rnd.set_seed(seed);
    WeightMatrix m;
    m.InitWeightsFloat(no, ni + 1, false, range, &rnd);
    if (int_mode) {
        m.ConvertToInt();
    }
    std::vector<char> blob;
    TFile fp;
    fp.OpenWrite(&blob);
    if (!m.Serialize(false, &fp)) {
        std::cerr << "Serialize failed\n";
        std::exit(1);
    }
    return blob;
}

static std::string HashWeights(const WeightMatrix &m) {
    if (m.int_mode_) {
        int n = m.wi_.num_elements();
        return Sha(n > 0 ? m.wi_[0] : nullptr, static_cast<size_t>(n));
    }
    int n = m.wf_.num_elements();
    return Sha(n > 0 ? m.wf_[0] : nullptr, static_cast<size_t>(n) * sizeof(float));
}

static std::string HashScales(const WeightMatrix &m) {
    return Sha(m.scales_.empty() ? nullptr : m.scales_.data(), m.scales_.size() * sizeof(float));
}

static void WriteState(std::ostream &out, bool ok, const WeightMatrix &m, size_t remaining) {
    out << ' ' << (ok ? 1 : 0) << ' ' << (m.int_mode_ ? 1 : 0) << ' ' << m.Dim1() << ' ' << m.Dim2() << ' '
        << m.scales_.size() << ' ' << remaining;
}

static void RunCase(std::ostream &out, int case_index, bool int_mode, int no, int ni, float range) {
    std::vector<char> blob = MakeBlob(int_mode, no, ni, range, 0x1234ULL + case_index);
    out << "B " << case_index << ' ' << (int_mode ? 'I' : 'F') << ' ' << no << ' ' << ni << ' ' << Hex(blob) << '\n';
    TFile rd;
    rd.Open(blob.data(), blob.size());
    WeightMatrix m;
    bool ok = m.DeSerialize(false, &rd);
    out << "L " << case_index;
    WriteState(out, ok, m, rd.RemainingBytes());
    out << ' ' << HashWeights(m) << ' ' << HashScales(m) << '\n';
    if (!ok) {
        return;
    }
    int dim1 = m.Dim1();
    int dim2 = m.Dim2();
    if (m.is_int_mode()) {
        for (int k = 0; k < 3; ++k) {
            uint64_t state = 0xA11CE000ULL + static_cast<uint64_t>(case_index) * 16 + k;
            std::vector<int8_t> u(dim2 - 1);
            for (auto &x : u) {
                x = NextInt8(state);
            }
            std::vector<TFloat> v(dim1);
            m.MatrixDotVector(u.data(), v.data());
            out << "P8 " << case_index << ' ' << k;
            WriteBits(out, v);
            out << '\n';
        }
        m.InitFloatFromInt();
        out << "FI " << case_index << ' ' << Sha(m.wf_[0], static_cast<size_t>(m.wf_.num_elements()) * sizeof(float))
            << '\n';
    }
    for (int k = 0; k < 3; ++k) {
        uint64_t state = 0xF10A7000ULL + static_cast<uint64_t>(case_index) * 16 + k;
        std::vector<TFloat> u(dim2 - 1);
        for (auto &x : u) {
            x = NextFloat(state, k == 2 ? 20 : 2);
        }
        std::vector<TFloat> v(dim1);
        m.MatrixDotVector(u.data(), v.data());
        out << "PF " << case_index << ' ' << k;
        WriteBits(out, v);
        out << '\n';
    }
    if (!m.is_int_mode() && dim1 == 1) {
        for (int k = 0; k < 2; ++k) {
            uint64_t state = 0xACC00000ULL + static_cast<uint64_t>(case_index) * 16 + k;
            std::vector<TFloat> v(dim2);
            std::vector<TFloat> inout(dim2);
            for (auto &x : v) {
                x = NextFloat(state, 3);
            }
            for (auto &x : inout) {
                x = NextFloat(state, 3);
            }
            m.MultiplyAccumulate(v.data(), inout.data());
            out << "PA " << case_index << ' ' << k;
            WriteBits(out, inout);
            out << '\n';
        }
    }
}

static void PutU32(std::vector<char> &blob, size_t offset, uint32_t value) {
    if (offset + 4 <= blob.size()) {
        std::memcpy(&blob[offset], &value, 4);
    }
}

static void PutDouble(std::vector<char> &blob, size_t offset, double value) {
    if (offset + 8 <= blob.size()) {
        std::memcpy(&blob[offset], &value, 8);
    }
}

static void PutDoubleBits(std::vector<char> &blob, size_t offset, uint64_t bits) {
    if (offset + 8 <= blob.size()) {
        std::memcpy(&blob[offset], &bits, 8);
    }
}

static int mutation_id = 0;

static void RunMutation(std::ostream &out, const std::vector<char> &blob) {
    for (int training = 0; training < 2; ++training) {
        TFile rd;
        rd.Open(blob.data(), blob.size());
        WeightMatrix m;
        bool ok = m.DeSerialize(training != 0, &rd);
        out << "M " << mutation_id << ' ' << training;
        WriteState(out, ok, m, rd.RemainingBytes());
        out << ' ' << Hex(blob) << '\n';
        ++mutation_id;
    }
}

static void Mutations(std::ostream &out, bool int_mode) {
    // 3 outputs, 3 inputs plus the bias column: 3 x 4.
    const std::vector<char> base = MakeBlob(int_mode, 3, 3, 1.0f, 77);
    // Offsets: mode 0, dim1 1, dim2 5, empty 9; float: weights from 17;
    // int: weights from 10, scale count at 10 + 12 = 22, scales from 26.
    const size_t first_double = int_mode ? 26 : 17;
    const size_t last_double = base.size() - 8;
    RunMutation(out, base);
    // The same matrix with trailing garbage.
    {
        std::vector<char> blob = base;
        blob.push_back(5);
        RunMutation(out, blob);
    }
    // The mode byte: old formats, flags and unknown bits.
    for (int mode : {0, 1, 2, 3, 4, 5, 6, 7, 127, 128, 129, 130, 131, 132, 133, 134, 135, 255}) {
        std::vector<char> blob = base;
        blob[0] = static_cast<char>(mode);
        RunMutation(out, blob);
    }
    // Truncations at every length.
    for (size_t len = 0; len < base.size(); ++len) {
        std::vector<char> blob(base.begin(), base.begin() + len);
        RunMutation(out, blob);
    }
    // Dimensions.
    const uint32_t dims[] = {0, 1, 2, 4, 65535, 65536, 0xFFFFFFFFu, 0x80000000u};
    for (uint32_t d : dims) {
        std::vector<char> blob = base;
        PutU32(blob, 1, d);
        RunMutation(out, blob);
        blob = base;
        PutU32(blob, 5, d);
        RunMutation(out, blob);
    }
    // Number of scales (int mode only).
    if (int_mode) {
        const uint32_t counts[] = {0, 1, 2, 3, 4, 5, 100000000u, 100000001u, 0xFFFFFFFFu};
        for (uint32_t c : counts) {
            std::vector<char> blob = base;
            PutU32(blob, 22, c);
            RunMutation(out, blob);
        }
    }
    // Weight (float mode) or scale (int mode) values at the first and the last double.
    const double values[] = {INFINITY, -INFINITY, NAN, 1e300, -1e300, 3.5e38, static_cast<double>(FLT_MAX),
                             -static_cast<double>(FLT_MAX),
                             std::nextafter(static_cast<double>(FLT_MAX), 1e300), 3.4028235677973366e38,
                             3.4028235677973362e38, 1e-300, 0.0, -0.0, 1e-46, 1.5e-45, 1.0, 127.0, -2.5};
    for (size_t offset : {first_double, last_double}) {
        for (double value : values) {
            std::vector<char> blob = base;
            PutDouble(blob, offset, value);
            RunMutation(out, blob);
        }
        for (uint64_t bits : {UINT64_C(0x7ff4000000000000), UINT64_C(0xfff4000000000000), UINT64_C(0x7ff0000000000001),
                              UINT64_C(0x7fefffffffffffff), UINT64_C(0x47efffffe0000000), UINT64_C(0x47effffffffffffe),
                              UINT64_C(0x47effffff0000000)}) {
            std::vector<char> blob = base;
            PutDoubleBits(blob, offset, bits);
            RunMutation(out, blob);
        }
    }
}

int main(int argc, char **argv) {
    if (argc != 2) {
        std::cerr << "Usage: weightmatrix-harness output-file\n";
        return 2;
    }
    // Generic selection is the reference (ARCHITECTURE 6): no SIMD macros are defined, so the
    // generic functions are installed and intSimdMatrix is null. Check it, do not assume it.
    SIMDDetect::Update();
    if (IntSimdMatrix::intSimdMatrix != nullptr) {
        std::cerr << "FAIL: a SIMD int matrix is active, the reference must be generic\n";
        return 1;
    }
    std::ofstream out(argv[1]);
    if (!out) {
        std::cerr << "Cannot write " << argv[1] << '\n';
        return 2;
    }
    int case_index = 0;
    // Edge sizes (ni is the number of inputs, the matrix has ni + 1 columns).
    const int edge[][2] = {{1, 0}, {1, 1}, {2, 1}, {1, 7}, {3, 2}, {4, 3}, {5, 4}, {8, 15}, {9, 16}, {4, 33}, {70, 100}, {1, 299}};
    for (bool int_mode : {false, true}) {
        for (const auto &e : edge) {
            RunCase(out, case_index++, int_mode, e[0], e[1], 1.0f);
        }
    }
    uint64_t size_state = 0x51CE0003ULL;
    const float ranges[] = {1.0f, 0.001f, 100.0f, 0.5f};
    for (bool int_mode : {false, true}) {
        for (int i = 0; i < 60; ++i) {
            int no = 1 + static_cast<int>(Next(size_state) % 48u);
            int ni = static_cast<int>(Next(size_state) % 300u);
            RunCase(out, case_index++, int_mode, no, ni, ranges[i % 4]);
        }
    }
    Mutations(out, false);
    Mutations(out, true);
    out.close();
    return 0;
}
