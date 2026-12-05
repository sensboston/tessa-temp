/* Reference harness for CoreMath.Sin, CoreMath.Cos, CoreMath.Atan2 and CoreMath.Tan.
 *
 * Links the real CORE-MATH C sources (tests/native/coremath/core-math, commit
 * e2e6db2d8dcbef1d586b0c7f10935822d0958d3e) and writes, for sets of inputs generated from a
 * fixed seed, one FNV-1a hash of the output bits per block of 256 inputs. The C# test
 * (CoreMathTests.cs) generates the same inputs with the same generator and compares the hashes.
 *
 * It also calls the system libm (glibc 2.39 on the CI reference runner) on the same inputs and
 * counts how often glibc differs from CORE-MATH (documentation only, see docs/GLIBC_MATH.md).
 *
 * Output lines:
 *   V <libm description>
 *   P <index> <bits>                      the special input values, in order
 *   H <func> <set> <block> <hash>         hash of the results for inputs [256*block, 256*block+256)
 *   N <func> <set> <count>                number of inputs of the set
 *   X <func> <in bits> <out bits>         result for each special value of sin, cos and tan
 *   G <func> <set> <count> <glibc mismatches> <max ulp difference> <nan differences>
 *   F vector_fit <count> <theta double differences> <float result differences>
 *     (CORE-MATH pipeline against the system libm pipeline for LLSQ::vector_fit)
 *
 * The set "special" of sin and cos is the list P; of atan2 it is all pairs (y = P[i / n],
 * x = P[i % n]) with n the number of special values.
 *
 * Usage: harness OUTPUT_FILE
 *        harness --dump FUNC SET BLOCK   print inputs and CORE-MATH results of one block
 *
 * NaN results are hashed as one canonical NaN: the payload and sign of a NaN produced by
 * hardware arithmetic depend on the CPU.
 */
#include <float.h>
#include <inttypes.h>
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#if defined(__GLIBC__)
#include <gnu/libc-version.h>
#endif

typedef uint64_t u64;

double cr_sin(double);
double cr_cos(double);
double cr_atan2(double, double);
double cr_tan(double);

static double (*volatile libm_sin)(double) = sin;
static double (*volatile libm_cos)(double) = cos;
static double (*volatile libm_atan2)(double, double) = atan2;
static double (*volatile libm_tan)(double) = tan;

#define BLOCK 256
#define SEED 0x5EED0C0DE2026ull

/* ---- input generator, mirrored by CoreMathTests.cs ---- */

static u64 splitmix64(u64 x) {
  x += 0x9e3779b97f4a7c15ull;
  u64 z = x;
  z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9ull;
  z = (z ^ (z >> 27)) * 0x94d049bb133111ebull;
  return z ^ (z >> 31);
}

static u64 rnd(u64 salt, u64 i, u64 k) {
  return splitmix64(SEED + salt * 0x2545f4914f6cdd1dull + i * 0xd1b54a32d192ed03ull +
                    k * 0x8cb92ba72f3d8dd7ull);
}

static double from_bits(u64 b) {
  double d;
  memcpy(&d, &b, 8);
  return d;
}

static u64 to_bits(double d) {
  u64 b;
  memcpy(&b, &d, 8);
  return b;
}

/* uniform in [lo, hi) */
static double uniform(u64 r, double lo, double hi) {
  return lo + (double)(r >> 11) * 0x1p-53 * (hi - lo);
}

/* sign from the top bit of rs, biased exponent in [b_lo, b_hi] chosen with rs, 52-bit mantissa
   from rm. A biased exponent of 0 gives zero or a subnormal. */
static double sized(u64 rs, u64 rm, u64 b_lo, u64 b_hi) {
  u64 b = b_lo + (rs & 0x7fffffffffffffffull) % (b_hi - b_lo + 1);
  return from_bits(((rs >> 63) << 63) | (b << 52) | (rm & 0xfffffffffffffull));
}

typedef struct {
  const char *name;
  u64 salt;
  u64 count;
} set_t;

static const set_t SIN_SETS[] = {
  {"bits", 1, 2000000}, {"wide4pi", 2, 2000000}, {"halfpi", 3, 1000000}, {"expsweep", 4, 1000000},
  {"special", 5, 0},
};
/* tan: salts 21-26. "small" is uniform in [-0.2, 0.2], the range of skew angles. */
static const set_t TAN_SETS[] = {
  {"bits", 21, 2000000}, {"wide4pi", 22, 1000000}, {"halfpi", 23, 1000000}, {"small", 24, 1000000},
  {"expsweep", 25, 1000000}, {"special", 26, 0},
};
static const set_t ATAN2_SETS[] = {
  {"bits", 11, 2000000}, {"coord", 12, 1000000}, {"variance", 13, 1000000},
  {"llsq", 14, 1000000}, {"ratio", 15, 500000}, {"extreme", 16, 500000},
  {"special", 17, 0},
};

#define PI 3.141592653589793

static u64 SPECIAL[2048];
static u64 NSPECIAL;

static double gen1(const set_t *s, u64 i) {
  u64 r = rnd(s->salt, i, 0);
  switch (s->salt) {
    case 1: return from_bits(r);
    case 2: return uniform(r, -4.0 * PI, 4.0 * PI);
    case 3: return uniform(r, -PI / 2.0, PI / 2.0);
    case 4: return sized(r, rnd(s->salt, i, 1), 1023 - 40, 1023 + 45);
    case 5: return from_bits(SPECIAL[i]);
    case 21: return from_bits(r);
    case 22: return uniform(r, -4.0 * PI, 4.0 * PI);
    case 23: return uniform(r, -PI / 2.0, PI / 2.0);
    case 24: return uniform(r, -0.2, 0.2);
    case 25: return sized(r, rnd(s->salt, i, 1), 1023 - 40, 1023 + 45);
    case 26: return from_bits(SPECIAL[i]);
  }
  abort();
}

/* LLSQ::add, covariance, x_variance, y_variance for 2..40 random integer points; the pair is
   (2 * covar, x_var - y_var) as in LLSQ::vector_fit. */
static void llsq_pair(u64 salt, u64 i, double *y, double *x) {
  u64 n = 2 + rnd(salt, i, 0) % 39;
  double sx = 0, sy = 0, sxx = 0, sxy = 0, syy = 0, w = 0;
  for (u64 j = 0; j < n; ++j) {
    u64 r = rnd(salt, i, 1 + j);
    double px = (double)(int)(r % 4000);
    double py = (double)(int)((r >> 32) % 4000);
    w += 1.0;
    sx += px;
    sy += py;
    sxx += px * px;
    sxy += px * py;
    syy += py * py;
  }
  double covar = (sxy - sx * sy / w) / w;
  double xvar = (sxx - sx * sx / w) / w;
  double yvar = (syy - sy * sy / w) / w;
  *y = 2.0 * covar;
  *x = xvar - yvar;
}

static void gen2(const set_t *s, u64 i, double *y, double *x) {
  u64 r0 = rnd(s->salt, i, 0), r1 = rnd(s->salt, i, 1), r2 = rnd(s->salt, i, 2);
  u64 r3 = rnd(s->salt, i, 3);
  switch (s->salt) {
    case 11:
      *y = from_bits(r0);
      *x = from_bits(r1);
      return;
    case 12:
      *y = (double)((int)(r0 % 8192) - 4096);
      *x = (double)((int)(r1 % 8192) - 4096);
      return;
    case 13:
      *y = sized(r0, r2, 1023 - 10, 1023 + 33);
      *x = sized(r1, r3, 1023 - 10, 1023 + 33);
      return;
    case 14:
      llsq_pair(s->salt, i, y, x);
      return;
    case 15: {
      /* ratio y/x spanning the fast path, the accurate path and the thresholds */
      int e = -60 + (int)(r0 % 121);
      int d = -70 + (int)(r1 % 141);
      *y = sized(r2, r3, (u64)(1023 + e), (u64)(1023 + e));
      *x = sized(rnd(s->salt, i, 4), rnd(s->salt, i, 5), (u64)(1023 + e + d), (u64)(1023 + e + d));
      return;
    }
    case 16:
      *y = sized(r0, r2, 0, 2046);
      *x = sized(r1, r3, 0, 2046);
      return;
    case 17:
      *y = from_bits(SPECIAL[i / NSPECIAL]);
      *x = from_bits(SPECIAL[i % NSPECIAL]);
      return;
  }
  abort();
}

/* ---- special values ---- */

/* Not in the list: y = 0x1.8000000000003p-51 with x = 0x1.0000000000003p+0. CORE-MATH atan2
   prints "Unexpected worst-case found" and calls exit(1) for this pair (its result lies within
   2^-152 ulp of a rounding boundary, beyond the precision of its accurate path). */
static const double SPECIAL_BASE[] = {
  0.0, 0x1p-1074, 0x0.fffffffffffffp-1022, 0x1p-1022, 0x1p-1000, 0x1p-926, 0x1p-920, 0x1p-915,
  0x1p-100, 0x1p-96, 0x1p-60, 0x1p-54, 0x1p-53, 0x1p-52, 0x1p-30, 0x1p-27, 0x1p-26, 0x1p-16,
  0x1p-10, 0.1, 0.5, 1.0, 1.5, 2.0, 3.0, 10.0, 1000.0,
  PI / 4, PI / 2, 3 * PI / 4, PI, 2 * PI, 3 * PI, 4 * PI, 10 * PI, 100 * PI,
  3 * (PI / 2), 5 * (PI / 2), 1000 * (PI / 2), 12867963.0 * (PI / 2),
  0x1p20, 0x1p30, 0x1.fffffffffffffp30, 0x1p31, 0x1p40, 0x1p52, 0x1p53, 0x1p100, 0x1p500,
  0x1p1000, 0x1p1022, 0x1p1023, DBL_MAX, 1e22,
  0x1.d12ed0af1a27fp-27, 0x1.250bfe1b082f4p-52,
  0x1.8000000000009p-23, 0x1.8000000000024p-22, 0x1.800000000009p-21, 0x1.20000000000f3p-20,
  0x1.54a9ad28f0a25p+225, 0x1.64dd7934d0fdfp+953, 0x1.0000000000003p+0,
  0x1.921fb54442d18p+0, 0x1.921fb54442d19p+0, 0x1.921fb54442d17p+0,
  0x1.0000000000001p+2, 0x1.c1ca052af2b89p+1, 0x1.ffffffffffffep+1023,
  0x1.4bp+8, 0x1.482p+11, 0x1.2p+6, 0x1.e1ap+11,
};

static void build_specials(void) {
  u64 n = 0;
  for (size_t i = 0; i < sizeof(SPECIAL_BASE) / sizeof(SPECIAL_BASE[0]); ++i) {
    u64 b = to_bits(SPECIAL_BASE[i]);
    for (int d = -2; d <= 2; ++d) {
      u64 v = b + (u64)(int64_t)d;
      if ((v >> 63) != (b >> 63) || (v & 0x7ff0000000000000ull) == 0x7ff0000000000000ull) continue;
      SPECIAL[n++] = v;
      SPECIAL[n++] = v ^ (1ull << 63);
    }
  }
  /* infinities, quiet and signaling NaNs with payloads */
  static const u64 extra[] = {
    0x7ff0000000000000ull, 0xfff0000000000000ull, 0x7ff8000000000000ull, 0xfff8000000000000ull,
    0x7ff0000000000001ull, 0xfff4000000000000ull, 0x7ff8000000000123ull, 0x7fffffffffffffffull,
  };
  for (size_t i = 0; i < sizeof(extra) / sizeof(extra[0]); ++i) SPECIAL[n++] = extra[i];
  NSPECIAL = n;
}

/* ---- hashing ---- */

static u64 canon(double d) {
  return d != d ? 0x7ff8000000000000ull : to_bits(d);
}

static u64 fnv(u64 h, u64 v) {
  h ^= v;
  return h * 0x100000001b3ull;
}

typedef struct {
  u64 total, mismatches, max_ulp, nan_diff;
} gstat_t;

static int64_t ordered(u64 x) {
  return (int64_t)x < 0 ? -(int64_t)(x & 0x7fffffffffffffffull) : (int64_t)x;
}

static void gcount(gstat_t *g, double a, double b) {
  g->total++;
  if (a != a || b != b) {
    if ((a != a) != (b != b)) {
      g->mismatches++;
      g->nan_diff++;
    }
    return;
  }
  u64 x = to_bits(a), y = to_bits(b);
  if (x != y) {
    g->mismatches++;
    int64_t sx = ordered(x), sy = ordered(y);
    u64 d = sx > sy ? (u64)(sx - sy) : (u64)(sy - sx);
    if (d > g->max_ulp) g->max_ulp = d;
  }
}

static double call1(int fn, double x) { return fn == 0 ? cr_sin(x) : fn == 1 ? cr_cos(x) : cr_tan(x); }
static double libm1(int fn, double x) { return fn == 0 ? libm_sin(x) : fn == 1 ? libm_cos(x) : libm_tan(x); }

static u64 set_count1(const set_t *s) { return (s->salt == 5 || s->salt == 26) ? NSPECIAL : s->count; }
static u64 set_count2(const set_t *s) { return s->salt == 17 ? NSPECIAL * NSPECIAL : s->count; }

static void run_set1(FILE *f, int fn, const set_t *s) {
  const char *name = fn == 0 ? "sin" : fn == 1 ? "cos" : "tan";
  u64 count = set_count1(s);
  gstat_t g = {0, 0, 0, 0};
  u64 h = 0;
  for (u64 i = 0; i < count; ++i) {
    if (i % BLOCK == 0) h = 0xcbf29ce484222325ull;
    double x = gen1(s, i);
    double r = call1(fn, x);
    h = fnv(h, canon(r));
    gcount(&g, r, libm1(fn, x));
    if (s->salt == 5 || s->salt == 26) fprintf(f, "X %s %016" PRIx64 " %016" PRIx64 "\n", name, to_bits(x), canon(r));
    if (i % BLOCK == BLOCK - 1 || i == count - 1)
      fprintf(f, "H %s %s %" PRIu64 " %016" PRIx64 "\n", name, s->name, i / BLOCK, h);
  }
  fprintf(f, "N %s %s %" PRIu64 "\n", name, s->name, count);
  fprintf(f, "G %s %s %" PRIu64 " %" PRIu64 " %" PRIu64 " %" PRIu64 "\n", name, s->name, g.total,
          g.mismatches, g.max_ulp, g.nan_diff);
}

static void run_set2(FILE *f, const set_t *s) {
  u64 count = set_count2(s);
  gstat_t g = {0, 0, 0, 0};
  u64 h = 0;
  for (u64 i = 0; i < count; ++i) {
    if (i % BLOCK == 0) h = 0xcbf29ce484222325ull;
    double y, x;
    gen2(s, i, &y, &x);
    double r = cr_atan2(y, x);
    h = fnv(h, canon(r));
    gcount(&g, r, libm_atan2(y, x));
    if (i % BLOCK == BLOCK - 1 || i == count - 1)
      fprintf(f, "H atan2 %s %" PRIu64 " %016" PRIx64 "\n", s->name, i / BLOCK, h);
  }
  fprintf(f, "N atan2 %s %" PRIu64 "\n", s->name, count);
  fprintf(f, "G atan2 %s %" PRIu64 " %" PRIu64 " %" PRIu64 " %" PRIu64 "\n", s->name, g.total,
          g.mismatches, g.max_ulp, g.nan_diff);
}

/* LLSQ::vector_fit on LLSQ-like data: FCOORD((float)cos(theta), (float)sin(theta)) with
   theta = 0.5 * atan2(2 * covar, x_var - y_var). Compares the float results computed with
   CORE-MATH against those computed with the system libm (documentation only). */
static void run_vector_fit(FILE *f) {
  const u64 n = 4000000;
  u64 theta_diff = 0, float_diff = 0;
  for (u64 i = 0; i < n; ++i) {
    double y, x;
    llsq_pair(14, i, &y, &x);
    double tc = 0.5 * cr_atan2(y, x);
    double tg = 0.5 * libm_atan2(y, x);
    if (to_bits(tc) != to_bits(tg)) theta_diff++;
    float cc = (float)cr_cos(tc), sc = (float)cr_sin(tc);
    float cg = (float)libm_cos(tg), sg = (float)libm_sin(tg);
    if (memcmp(&cc, &cg, 4) || memcmp(&sc, &sg, 4)) float_diff++;
  }
  fprintf(f, "F vector_fit %" PRIu64 " %" PRIu64 " %" PRIu64 "\n", n, theta_diff, float_diff);
}

static int dump(const char *fn, const char *set, u64 block) {
  if (strcmp(fn, "atan2") == 0) {
    for (size_t k = 0; k < sizeof(ATAN2_SETS) / sizeof(ATAN2_SETS[0]); ++k) {
      const set_t *s = &ATAN2_SETS[k];
      if (strcmp(s->name, set)) continue;
      u64 count = set_count2(s);
      for (u64 i = block * BLOCK; i < (block + 1) * BLOCK && i < count; ++i) {
        double y, x;
        gen2(s, i, &y, &x);
        printf("%" PRIu64 " %016" PRIx64 " %016" PRIx64 " %016" PRIx64 "\n", i, to_bits(y), to_bits(x),
               canon(cr_atan2(y, x)));
      }
      return 0;
    }
  } else {
    int f = strcmp(fn, "sin") == 0 ? 0 : strcmp(fn, "cos") == 0 ? 1 : 2;
    const set_t *sets = f == 2 ? TAN_SETS : SIN_SETS;
    size_t nsets = f == 2 ? sizeof(TAN_SETS) / sizeof(TAN_SETS[0]) : sizeof(SIN_SETS) / sizeof(SIN_SETS[0]);
    for (size_t k = 0; k < nsets; ++k) {
      const set_t *s = &sets[k];
      if (strcmp(s->name, set)) continue;
      u64 count = set_count1(s);
      for (u64 i = block * BLOCK; i < (block + 1) * BLOCK && i < count; ++i) {
        double x = gen1(s, i);
        printf("%" PRIu64 " %016" PRIx64 " %016" PRIx64 "\n", i, to_bits(x), canon(call1(f, x)));
      }
      return 0;
    }
  }
  fprintf(stderr, "unknown function or set\n");
  return 1;
}

int main(int argc, char **argv) {
  build_specials();
  if (argc == 5 && strcmp(argv[1], "--dump") == 0)
    return dump(argv[2], argv[3], strtoull(argv[4], 0, 10));
  if (argc != 2) {
    fprintf(stderr, "usage: harness OUTPUT_FILE | --dump FUNC SET BLOCK\n");
    return 2;
  }
  FILE *f = fopen(argv[1], "w");
  if (!f) {
    perror("open");
    return 1;
  }
#if defined(__GLIBC__)
  fprintf(f, "V glibc %s\n", gnu_get_libc_version());
#else
  fprintf(f, "V non-glibc libm\n");
#endif
  for (u64 i = 0; i < NSPECIAL; ++i) fprintf(f, "P %" PRIu64 " %016" PRIx64 "\n", i, SPECIAL[i]);
  for (int fn = 0; fn < 2; ++fn)
    for (size_t k = 0; k < sizeof(SIN_SETS) / sizeof(SIN_SETS[0]); ++k) run_set1(f, fn, &SIN_SETS[k]);
  for (size_t k = 0; k < sizeof(TAN_SETS) / sizeof(TAN_SETS[0]); ++k) run_set1(f, 2, &TAN_SETS[k]);
  for (size_t k = 0; k < sizeof(ATAN2_SETS) / sizeof(ATAN2_SETS[0]); ++k) run_set2(f, &ATAN2_SETS[k]);
  run_vector_fit(f);
  fclose(f);
  return 0;
}
