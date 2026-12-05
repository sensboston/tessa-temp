// Throwaway research harness (not product code): compares glibc double sin, cos, atan2, sincos
// with candidate implementations bit by bit. Build and run: see run.sh.
// Candidates are linked under other names (cr_* CORE-MATH, fb_* FreeBSD msun, arm_* Arm).
#define _GNU_SOURCE
#include <math.h>
#include <omp.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

double cr_sin(double), cr_cos(double), cr_atan2(double, double);
double fb_sin(double), fb_cos(double), fb_atan2(double, double);
double arm_atan2(double, double);

static uint64_t mix(uint64_t z) {
  z += 0x9e3779b97f4a7c15ull;
  z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9ull;
  z = (z ^ (z >> 27)) * 0x94d049bb133111ebull;
  return z ^ (z >> 31);
}
static double bitsd(uint64_t b) { double d; memcpy(&d, &b, 8); return d; }
static uint64_t dbits(double d) { uint64_t b; memcpy(&b, &d, 8); return b; }
static double unit(uint64_t r) { return (double)(r >> 11) * 0x1p-53; }  // [0,1)

typedef struct { double a, b; } In;
typedef In (*Gen)(uint64_t i);

// Generators. Index i, fully deterministic, no state.
static In g_bits1(uint64_t i) { In r = {bitsd(mix(i * 2 + 1)), 0}; return r; }
static In g_bits2(uint64_t i) { In r = {bitsd(mix(i * 2 + 1)), bitsd(mix(i * 2 + 2))}; return r; }
static In g_4pi(uint64_t i) { In r = {(unit(mix(i + 77)) * 2 - 1) * 4 * M_PI, 0}; return r; }
// theta = 0.5 * atan2(...) range, as LLSQ::vector_fit feeds sin and cos.
static In g_halfpi(uint64_t i) { In r = {(unit(mix(i + 99)) * 2 - 1) * M_PI / 2, 0}; return r; }
// Coordinate-sized: integer-valued y, x in [-4096, 4095].
static In g_coord(uint64_t i) {
  uint64_t r = mix(i + 5);
  In v = {(double)((int)(r & 0x1fff) - 4096), (double)((int)((r >> 20) & 0x1fff) - 4096)};
  return v;
}
// Variance-sized: log-uniform magnitude 1e-3 .. 1e10, random sign, independent y and x.
static double logu(uint64_t r) {
  double e = unit(r) * 13 - 3;
  double m = exp10(e);
  return (r & 1) ? -m : m;
}
static In g_var(uint64_t i) { In v = {logu(mix(i * 2 + 11)), logu(mix(i * 2 + 12))}; return v; }
// LLSQ-like: 2..40 integer points in a 4000x4000 page, the arguments of vector_fit:
// atan2(2 * covar, x_var - y_var).
static In g_llsq(uint64_t i) {
  uint64_t s = mix(i + 31);
  int n = 2 + (int)(s % 39);
  double sx = 0, sy = 0, sxx = 0, sxy = 0, syy = 0;
  for (int k = 0; k < n; ++k) {
    uint64_t r = mix(s + 1000 + (uint64_t)k);
    double x = (double)(r % 4000), y = (double)((r >> 20) % 4000);
    sx += x; sy += y; sxx += x * x; sxy += x * y; syy += y * y;
  }
  double mx = sx / n, my = sy / n;
  double xv = sxx / n - mx * mx, yv = syy / n - my * my, cov = sxy / n - mx * my;
  In r = {2.0 * cov, xv - yv};
  return r;
}

static const uint64_t special_bits[] = {
    0x0000000000000000ull, 0x8000000000000000ull, 0x0000000000000001ull, 0x8000000000000001ull,
    0x000fffffffffffffull, 0x0010000000000000ull, 0x3e40000000000000ull, 0x3e3fffffffffffffull,
    0x3e50000000000000ull, 0x3fd0000000000000ull, 0x3fe0000000000000ull, 0x3fe921fb54442d18ull,
    0x3ff0000000000000ull, 0xbff0000000000000ull, 0x3ff921fb54442d18ull, 0x400921fb54442d18ull,
    0x401921fb54442d18ull, 0x4002d97c7f3321d2ull, 0x4005bf0a8b145769ull, 0x4024000000000000ull,
    0x4130000000000000ull, 0x4190000000000000ull, 0x41d0000000000000ull, 0x4330000000000000ull,
    0x7fe0000000000000ull, 0x7fefffffffffffffull, 0xffefffffffffffffull, 0x7ff0000000000000ull,
    0xfff0000000000000ull, 0x7ff8000000000000ull, 0xfff8000000000000ull, 0x7ff0000000000001ull,
    0x3c90000000000000ull, 0x3ca0000000000000ull, 0x3fe6a09e667f3bcdull, 0x3ff8000000000000ull,
    0x4010000000000000ull, 0x3e0fffffffffffffull, 0x3f20000000000000ull, 0x3f30000000000000ull};
#define NSPECIAL (sizeof special_bits / sizeof special_bits[0])
static In g_special1(uint64_t i) {
  In r = {bitsd(special_bits[i % NSPECIAL]), 0};
  return r;
}
static In g_special2(uint64_t i) {
  In r = {bitsd(special_bits[i % NSPECIAL]), bitsd(special_bits[(i / NSPECIAL) % NSPECIAL])};
  return r;
}
// Neighbours of the special values: +-1 ulp, to hit branch thresholds.
static In g_special1n(uint64_t i) {
  uint64_t b = special_bits[(i / 5) % NSPECIAL] + (uint64_t)((int)(i % 5) - 2);
  In r = {bitsd(b), 0};
  return r;
}

typedef struct {
  const char *fn, *cand, *test;
  uint64_t n, mism, nanonly;
  In ex[4];
  double exref[4], excand[4];
} Res;

static const char *only = 0;
static void run1(const char *fn, const char *cand, const char *test, Gen g, uint64_t n, int two,
                 double (*ref1)(double), double (*c1)(double),
                 double (*ref2)(double, double), double (*c2)(double, double)) {
  if (only && strcmp(only, fn)) return;
  uint64_t mism = 0, nanonly = 0, maxd = 0;
  int nex = 0;
  In ex[4]; double er[4], ec[4];
#pragma omp parallel for schedule(static) reduction(+ : mism, nanonly) reduction(max : maxd)
  for (uint64_t i = 0; i < n; ++i) {
    In v = g(i);
    double r, c;
    if (two) { r = ref2(v.a, v.b); c = c2(v.a, v.b); } else { r = ref1(v.a); c = c1(v.a); }
    uint64_t rb = dbits(r), cb = dbits(c);
    if (rb != cb) {
      if (isnan(r) && isnan(c)) { ++nanonly; continue; }
      ++mism;
      { uint64_t d = (rb >> 63) == (cb >> 63) ? ((rb > cb) ? rb - cb : cb - rb) : 1000000; if (d > maxd) maxd = d; }
#pragma omp critical
      if (nex < 4) { ex[nex] = v; er[nex] = r; ec[nex] = c; ++nex; }
    }
  }
  printf("%-6s %-10s %-22s n=%llu mismatches=%llu nan_payload_only=%llu max_ulp_distance=%llu\n", fn, cand, test,
         (unsigned long long)n, (unsigned long long)mism, (unsigned long long)nanonly, (unsigned long long)maxd);
  for (int k = 0; k < nex; ++k) {
    if (two)
      printf("    e.g. y=%a x=%a glibc=%a (%.17g) cand=%a (%.17g)\n", ex[k].a, ex[k].b, er[k], er[k], ec[k], ec[k]);
    else
      printf("    e.g. x=%a (%.17g) glibc=%a (%.17g) cand=%a (%.17g)\n", ex[k].a, ex[k].a, er[k], er[k], ec[k], ec[k]);
  }
  fflush(stdout);
}

static double s_sin(double x) { return sin(x); }
static double s_cos(double x) { return cos(x); }
static double s_atan2(double y, double x) { return atan2(y, x); }
// sincos as the compiler emits it for vector_fit: both results from one call.
static double sc_sin(double x) { double s, c; sincos(x, &s, &c); return s; }
static double sc_cos(double x) { double s, c; sincos(x, &s, &c); return c; }

// What LLSQ::vector_fit returns: FCOORD((float)cos(theta), (float)sin(theta)) with
// theta = 0.5 * atan2(2 * covar, x_var - y_var). Counts differing float results.
static void pipeline(const char *cand, double (*a2)(double, double), double (*sn)(double),
                     double (*cs)(double), uint64_t n) {
  uint64_t mism = 0, theta_mism = 0;
#pragma omp parallel for schedule(static) reduction(+ : mism, theta_mism)
  for (uint64_t i = 0; i < n; ++i) {
    In v = g_llsq(i);
    double tr = 0.5 * atan2(v.a, v.b), tc = 0.5 * a2(v.a, v.b);
    if (dbits(tr) != dbits(tc)) ++theta_mism;
    double sr, cr_;
    sincos(tr, &sr, &cr_);
    float fr_c = (float)cr_, fr_s = (float)sr;
    float fc_c = (float)cs(tc), fc_s = (float)sn(tc);
    uint32_t b1, b2, b3, b4;
    memcpy(&b1, &fr_c, 4); memcpy(&b2, &fc_c, 4); memcpy(&b3, &fr_s, 4); memcpy(&b4, &fc_s, 4);
    if (b1 != b2 || b3 != b4) ++mism;
  }
  printf("pipeline %-10s n=%llu theta_double_mismatches=%llu float_result_mismatches=%llu\n", cand,
         (unsigned long long)n, (unsigned long long)theta_mism, (unsigned long long)mism);
  fflush(stdout);
}

// FCOORD::from_direction: all 256 directions, (float)cos and (float)sin of
// direction * pi / 128 - pi.
static void from_direction(const char *cand, double (*sn)(double), double (*cs)(double)) {
  int mism = 0;
  for (int d = 0; d < 256; ++d) {
    double rad = d * M_PI / 128.0 - M_PI;
    float a = (float)cos(rad), b = (float)cs(rad), c = (float)sin(rad), e = (float)sn(rad);
    if (memcmp(&a, &b, 4) || memcmp(&c, &e, 4)) ++mism;
  }
  printf("from_direction %-10s 256 inputs, float mismatches=%d\n", cand, mism);
}

int main(int argc, char **argv) {
  uint64_t N = argc > 1 ? strtoull(argv[1], 0, 10) : 100000000ull;
  uint64_t cand_mask = argc > 2 ? strtoull(argv[2], 0, 10) : 7;  // 1 cr, 2 fb, 4 arm
  if (argc > 3) only = argv[3];
  volatile double (*vs)(double) = 0; (void)vs;
  printf("threads=%d N=%llu\n", omp_get_max_threads(), (unsigned long long)N);
  struct { const char *name; double (*f)(double); } c1[] = {{"cr", 0}, {"fb", 0}};
  (void)c1;
  // sin
  for (int pass = 0; pass < 2; ++pass) {
    const char *fn = pass ? "cos" : "sin";
    double (*ref)(double) = pass ? s_cos : s_sin;
    double (*cr)(double) = pass ? cr_cos : cr_sin;
    double (*fb)(double) = pass ? fb_cos : fb_sin;
    struct { const char *n; double (*f)(double); int bit; } cands[] = {
        {"corem", cr, 1}, {"freebsd", fb, 2}, {"glibc-sincos", pass ? sc_cos : sc_sin, 8}};
    struct { const char *n; Gen g; uint64_t cnt; } tests[] = {
        {"a:random-bits", g_bits1, N}, {"b:[-4pi,4pi]", g_4pi, N}, {"b:[-pi/2,pi/2]", g_halfpi, N},
        {"c:special", g_special1, NSPECIAL * 5}, {"c:special+-2ulp", g_special1n, NSPECIAL * 5}};
    for (int c = 0; c < 3; ++c) {
      if (!((cand_mask | 8) & cands[c].bit)) continue;
      for (int t = 0; t < 5; ++t)
        run1(fn, cands[c].n, tests[t].n, tests[t].g, tests[t].cnt, 0, ref, cands[c].f, 0, 0);
    }
  }
  {
    struct { const char *n; double (*f)(double, double); int bit; } cands[] = {
        {"corem", cr_atan2, 1}, {"freebsd", fb_atan2, 2}, {"arm-pa", arm_atan2, 4}};
    struct { const char *n; Gen g; uint64_t cnt; } tests[] = {
        {"a:random-bits", g_bits2, N}, {"b:coord-int", g_coord, N}, {"b:variance-logu", g_var, N},
        {"b:llsq-like", g_llsq, N}, {"c:special-pairs", g_special2, NSPECIAL * NSPECIAL}};
    for (int c = 0; c < 3; ++c) {
      if (!(cand_mask & cands[c].bit)) continue;
      for (int t = 0; t < 5; ++t)
        run1("atan2", cands[c].n, tests[t].n, tests[t].g, tests[t].cnt, 1, 0, 0, s_atan2, cands[c].f);
    }
  }
  if (!only || !strcmp(only, "pipeline")) {
    pipeline("corem", cr_atan2, cr_sin, cr_cos, N);
    pipeline("freebsd", fb_atan2, fb_sin, fb_cos, N);
    pipeline("glibc", atan2, sin, cos, N);
    from_direction("corem", cr_sin, cr_cos);
    from_direction("freebsd", fb_sin, fb_cos);
  }
  return 0;
}
