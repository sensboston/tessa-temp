// Exhaustive reference for CCUtil/GlibcMath.Logf. All hashes and corrections
// come from the actual glibc 2.39 logf implementations in the loaded libm.
// The independent SSE2 formula is diagnostic only and is checked against the
// real SSE2 function for every input, not used as the native oracle.
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <cstdlib>
#include <dlfcn.h>
#include <gnu/libc-version.h>
#include <fstream>
#include <iostream>
#include <limits>
#include <vector>
#include "sse2_reference.h"

using LogFunction = float (*)(float);
static constexpr uint64_t kFnvOffset = UINT64_C(14695981039346656037);
static constexpr uint64_t kFnvPrime = UINT64_C(1099511628211);
static constexpr uint32_t kBlockSize = 1u << 20;
static constexpr uint32_t kEnd = 0x40000000u;

// glibc e_logf.c: asuint.
static uint32_t Bits(float value) {
  uint32_t bits;
  std::memcpy(&bits, &value, sizeof(bits));
  return bits;
}

// glibc e_logf.c: asfloat.
static float Float(uint32_t bits) {
  float value;
  std::memcpy(&value, &bits, sizeof(value));
  return value;
}

// glibc multiarch/ifunc-fma.h: discover the selected real implementation.
// Separate --identify processes run with FMA/AVX2 enabled and disabled. Offsets
// relative to the same libm image are stable across ASLR and name hidden IFUNC
// targets without guessing symbol addresses or copying libc implementations.
static bool Resolve(LogFunction *selected, uintptr_t *base, uintptr_t *offset) {
  if (std::strcmp(gnu_get_libc_version(), "2.39") != 0) {
    std::cerr << "Expected reference glibc 2.39, got " << gnu_get_libc_version() << '\n';
    return false;
  }
  if (!__builtin_cpu_supports("fma") || !__builtin_cpu_supports("avx2")) {
    std::cerr << "The reference requires hardware FMA and AVX2.\n";
    return false;
  }
  void *library = dlopen("libm.so.6", RTLD_NOW | RTLD_LOCAL);
  if (library == nullptr) {
    std::cerr << "Cannot load glibc libm: " << dlerror() << '\n';
    return false;
  }
  void *address = dlsym(library, "logf");
  Dl_info info{};
  if (address == nullptr || dladdr(address, &info) == 0) {
    std::cerr << "Cannot resolve logf and its loaded image.\n";
    return false;
  }
  *selected = reinterpret_cast<LogFunction>(address);
  *base = reinterpret_cast<uintptr_t>(info.dli_fbase);
  *offset = reinterpret_cast<uintptr_t>(address) - *base;
  std::cerr << "glibc " << gnu_get_libc_version() << " logf in " << info.dli_fname
            << " at image offset " << *offset << '\n';
  return true;
}

// glibc multiarch/ifunc-fma.h: require the actual loader-selected FMA target.
static bool CheckSelection(uintptr_t selected, uintptr_t fma, uintptr_t sse2) {
  if (fma == sse2 || selected != fma) {
    std::cerr << "logf is not the glibc FMA variant, or variant discovery failed: selected="
              << selected << ", FMA=" << fma << ", SSE2=" << sse2 << '\n';
    return false;
  }
  return true;
}

struct Difference {
  uint32_t input;
  uint32_t fma;
  uint32_t sse2;
};

// e_logf.c: every positive subnormal and normal through 2, plus +0. This
// includes the complete requested [FLT_MIN,2] and recognition (expf(-20),1].
static bool Exhaustive(std::ostream &out, LogFunction selected, LogFunction sse2,
                       uintptr_t selected_offset, uintptr_t fma_offset, uintptr_t sse2_offset) {
  out << "LOGF 1 0 " << kEnd << ' ' << kBlockSize << '\n';
  out << "VARIANTS " << selected_offset << ' ' << fma_offset << ' ' << sse2_offset << '\n';
  uint64_t differences = 0;
  uint64_t recognition_differences = 0;
  uint64_t values = 0;
  uint32_t blocks = 0;
  // A function pointer prevents compile-time folding of the probability bound.
  float (*volatile native_exp)(float) = ::expf;
  uint32_t min_prob = Bits(native_exp(-20.0f));
  out << "MINPROB " << min_prob << '\n';
  for (uint32_t start = 0; start <= kEnd;) {
    uint32_t count = std::min(kBlockSize, kEnd - start + 1);
    uint64_t fma_hash = kFnvOffset;
    uint64_t sse2_hash = kFnvOffset;
    std::vector<Difference> patches;
    for (uint32_t i = 0; i < count; ++i) {
      uint32_t input = start + i;
      float x = Float(input);
      // Both indirect calls execute the real shared-library code. The chosen
      // FMA function is the default logf after the loader check above.
      uint32_t fma_bits = Bits(selected(x));
      uint32_t sse2_bits = Bits(sse2(x));
      uint32_t diagnostic_bits = Bits(LogfSse2Reference(x));
      if (diagnostic_bits != sse2_bits) {
        std::cerr << "Diagnostic SSE2 formula differs from real glibc at input 0x"
                  << std::hex << input << ": formula=" << diagnostic_bits
                  << ", native=" << sse2_bits << std::dec << '\n';
        return false;
      }
      fma_hash = (fma_hash ^ fma_bits) * kFnvPrime;
      sse2_hash = (sse2_hash ^ sse2_bits) * kFnvPrime;
      if (fma_bits != sse2_bits) {
        patches.push_back({input, fma_bits, sse2_bits});
        ++differences;
        if (input > min_prob && input <= 0x3f800000u) {
          ++recognition_differences;
        }
      }
    }
    out << "B " << start << ' ' << count << ' ' << fma_hash << ' ' << sse2_hash << '\n';
    for (const auto &patch : patches) {
      out << "D " << patch.input << ' ' << patch.fma << ' ' << patch.sse2 << '\n';
      // The first disagreement is also a numerical probe of actual logf,
      // not merely a CPU feature or implementation address check.
      if (patch.input == patches.front().input && differences == patches.size()) {
        float (*volatile native_log)(float) = ::logf;
        if (Bits(native_log(Float(patch.input))) != patch.fma) {
          std::cerr << "The public logf call did not select the FMA result.\n";
          return false;
        }
        std::cerr << "First FMA/SSE2 logf disagreement: input=0x" << std::hex
                  << patch.input << ", FMA=0x" << patch.fma << ", SSE2=0x"
                  << patch.sse2 << std::dec << '\n';
      }
    }
    values += count;
    ++blocks;
    start += count;
  }
  // NaNs include both signs, quiet/signalling payloads and the largest payload.
  const uint32_t specials[] = {
      0x00000000u, 0x80000000u, 0x00000001u, 0x00000002u, 0x007fffffu,
      0x00800000u, 0x00800001u, 0x80000001u, 0x807fffffu, 0x80800000u,
      0x3f000000u, 0x3f7fffffu, 0x3f800000u, 0x3f800001u, 0x40000000u,
      0xbf000000u, 0xbf800000u, 0xc0000000u, 0x7f7fffffu, 0xff7fffffu,
      0x7f800000u, 0xff800000u, 0x7fc00000u, 0xffc00000u, 0x7fc12345u,
      0xffc12345u, 0x7f800001u, 0xff800001u, 0x7fffffffu, 0xffffffffu,
      min_prob - 1, min_prob, min_prob + 1,
  };
  for (uint32_t input : specials) {
    uint32_t fma_bits = Bits(selected(Float(input)));
    uint32_t sse2_bits = Bits(sse2(Float(input)));
    out << "P " << input << ' ' << fma_bits << ' ' << sse2_bits << '\n';
    if (Bits(LogfSse2Reference(Float(input))) != sse2_bits) {
      std::cerr << "Diagnostic SSE2 formula differs at special input " << input << '\n';
      return false;
    }
  }
  uint32_t special_count = sizeof(specials) / sizeof(specials[0]);
  out << "END " << blocks << ' ' << values << ' ' << differences << ' '
      << recognition_differences << ' ' << special_count << '\n';
  std::cerr << "Compared actual glibc FMA/SSE2 logf: " << values << " inputs, "
            << blocks << " blocks, " << differences << " differing values ("
            << recognition_differences << " in (kMinProb,1]), " << special_count << " specials.\n";
  return static_cast<bool>(out);
}

// Standalone native reference entry point. --identify is used before any scan.
int main(int argc, char **argv) {
  LogFunction selected;
  uintptr_t base;
  uintptr_t offset;
  if (!Resolve(&selected, &base, &offset)) {
    return 2;
  }
  if (argc == 2 && std::strcmp(argv[1], "--identify") == 0) {
    std::cout << offset << '\n';
    return 0;
  }
  if (argc != 5) {
    std::cerr << "Usage: logf-harness --identify | (--probe|--scan) FMA-offset SSE2-offset output\n";
    return 3;
  }
  uintptr_t fma_offset = std::strtoull(argv[2], nullptr, 10);
  uintptr_t sse2_offset = std::strtoull(argv[3], nullptr, 10);
  if (!CheckSelection(offset, fma_offset, sse2_offset)) {
    return 4;
  }
  if (std::strcmp(argv[1], "--probe") == 0) {
    return 0;
  }
  if (std::strcmp(argv[1], "--scan") != 0) {
    return 5;
  }
  auto sse2 = reinterpret_cast<LogFunction>(base + sse2_offset);
  std::ofstream out(argv[4]);
  if (!out || !Exhaustive(out, selected, sse2, offset, fma_offset, sse2_offset)) {
    return 6;
  }
  return 0;
}
