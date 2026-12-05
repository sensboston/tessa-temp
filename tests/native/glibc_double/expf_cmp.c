// Throwaway research harness (not product code): exhaustive comparison of glibc expf with the
// Arm optimized-routines expf (arm_expf, built with and without FMA contraction) over all
// 2^32 float bit patterns. Build: see run_expf.sh.
#include <math.h>
#include <omp.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

float arm_expf_fma(float), arm_expf_nofma(float);

static float fl(uint32_t b) { float f; memcpy(&f, &b, 4); return f; }
static uint32_t bi(float f) { uint32_t b; memcpy(&b, &f, 4); return b; }
static float g_expf(float x) { return expf(x); }

int main(void) {
  float (*cand[2])(float) = {arm_expf_fma, arm_expf_nofma};
  const char *name[2] = {"arm-expf built -mfma -mavx2 (-ffp-contract=fast)", "arm-expf built without FMA"};
  for (int c = 0; c < 2; ++c) {
    uint64_t mism = 0, nanonly = 0;
    uint32_t ex[8]; int nex = 0;
#pragma omp parallel for schedule(static) reduction(+ : mism, nanonly)
    for (int64_t i = 0; i < (1ll << 32); ++i) {
      float x = fl((uint32_t)i);
      float a = g_expf(x), b = cand[c](x);
      if (bi(a) != bi(b)) {
        if (isnan(a) && isnan(b)) { ++nanonly; continue; }
        ++mism;
#pragma omp critical
        if (nex < 8) ex[nex++] = (uint32_t)i;
      }
    }
    printf("%s: 2^32 inputs, mismatches=%llu nan_payload_only=%llu\n", name[c],
           (unsigned long long)mism, (unsigned long long)nanonly);
    for (int k = 0; k < nex; ++k)
      printf("    x=0x%08x (%.9g) glibc=0x%08x arm=0x%08x\n", ex[k], fl(ex[k]), bi(g_expf(fl(ex[k]))), bi(cand[c](fl(ex[k]))));
  }
  return 0;
}
