// Dense atan2f reference, produced by the real glibc libm on Ubuntu 24.04.
#include <cmath>
#include <cstdint>
#include <cstring>
#include <fstream>
#include <gnu/libc-version.h>
#include <iostream>

static uint32_t state = 0x91e10da5;
static uint32_t next() { state = state * 1664525u + 1013904223u; return state; }
static float value(uint32_t bits) { float v; std::memcpy(&v, &bits, 4); return v; }
static uint32_t bits(float v) { uint32_t u; std::memcpy(&u, &v, 4); return u; }
int main(int argc, char **argv) {
  if (argc != 2 || std::strcmp(gnu_get_libc_version(), "2.39") != 0) return 1;
  std::ofstream out(argv[1]);
  float (*volatile fn)(float, float) = &::atan2f;
  const uint32_t specials[] = {0, 0x80000000u, 0x7f800000u, 0xff800000u, 0x3f800000u, 0xbf800000u, 1u, 0x80000001u};
  for (int i = 0; i < 1000000; ++i) {
    uint32_t a = next(), b = next();
    float y, x;
    if (i < 64) {
      y = value(specials[i / 8]);
      x = value(specials[i % 8]);
    } else if (i < 250000) {
      y = static_cast<int16_t>(a >> 16);
      x = static_cast<int16_t>(b >> 16);
    } else {
      y = value((a & 0x807fffffu) | (((a >> 24) % 255u) << 23));
      x = i < 500000 ? 1.0f : value((b & 0x807fffffu) | (((b >> 24) % 255u) << 23));
    }
    out << bits(fn(y, x)) << '\n';
  }
  return out ? 0 : 1;
}
