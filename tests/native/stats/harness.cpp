// Native reference for STATS (M3.4). Links the real upstream ccstruct/statistc.cpp.
//
// Random scenarios of construction, add / clear / set_range / smooth and every query, with many
// ties and with empty, single-bucket and negative-range histograms. Every result is written
// as a text line; doubles and floats as the hex of their bits. The C# test in
// tests/Tesseract.Managed.Tests/CCStruct/StatsDifferentialTests.cs replays the same scenarios
// (same LCG, same draw order) and compares line by line: keep both files in step.
//
// Cases that are undefined behavior upstream are not generated: cluster() on a STATS that has
// no buckets or on a single-bucket range (clusters[0] stays without buckets), top_n_modes() on
// a STATS without buckets, negative bucket counts, int overflow in smooth().
//
// Build: see the "Build stats reference" step of .github/workflows/build.yml.
// Usage: harness OUTPUT [SCENARIOS]
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <vector>

#include "statistc.h"

using tesseract::KDPairInc;
using tesseract::STATS;

namespace {

struct Rng {
  uint64_t state;
  uint32_t next() {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(state >> 33);
  }
  uint32_t r(uint32_t n) {
    return next() % n;
  }
};

FILE *out = nullptr;

void put_double(double value) {
  uint64_t bits;
  memcpy(&bits, &value, sizeof(bits));
  fprintf(out, " %016llx", static_cast<unsigned long long>(bits));
}

void put_float(float value) {
  uint32_t bits;
  memcpy(&bits, &value, sizeof(bits));
  fprintf(out, " %08x", bits);
}

const int kMins[] = {0, 0, -1, 1, -10, 7, -100, 100, -2000, 50000};
const int kWidths[] = {0, 1, 2, 3, 5, 9, 16, 40, 100, 300};
const double kFracs[] = {0.0, 0.25, 0.5, 0.75, 1.0, 0.125, 0.875, -0.5, 1.5, 1e-9};
const int kModeCounts[] = {-1, 0, 1, 2, 3, 5, 100};
const int kAddCounts[] = {0, 1, 1, 1, 2, 2, 3, 5};
const int kSmoothFactors[] = {-1, 0, 1, 2, 3, 5, 7, 12};
const float kLowers[] = {0.0f, 1.0f, 2.5f, 5.0f, 10.0f, 20.0f};
const float kUppers[] = {0.0f, 1.0f, 3.5f, 8.0f, 30.0f};
const float kMultiples[] = {1.0f, 1.5f, 2.0f, 0.5f, 3.25f, 0.9f};

void run_scenario(int scenario) {
  Rng g{static_cast<uint64_t>(scenario + 1) * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x1234567)};
  g.next();
  g.next();
  auto pick_min = [&]() {
    uint32_t k = g.r(11);
    int small = static_cast<int>(g.r(41)) - 20;
    return k < 10 ? kMins[k] : small;
  };
  auto pick_width = [&]() { return kWidths[g.r(10)]; };

  fprintf(out, "S %d\n", scenario);
  int kind = static_cast<int>(g.r(5));
  int mn = pick_min();
  int w = pick_width();
  int mx = mn + w;
  int extra = static_cast<int>(g.r(3));
  STATS *st = nullptr;
  int rmin = 0;
  int rmax = 0;
  bool has = false;
  switch (kind) {
    case 0:
      st = new STATS(mn, mx);
      rmin = mn;
      rmax = mx;
      has = true;
      break;
    case 1:
      st = new STATS();
      st->set_range(mn, mx);
      if (w != 0) {
        has = true;
      }
      rmin = mn;
      rmax = mx;
      break;
    case 2:
      st = new STATS();
      break;
    case 3:
      mx = mn - 1 - extra;
      st = new STATS(mn, mx);
      rmin = 0;
      rmax = 1;
      has = true;
      break;
    default:
      st = new STATS();
      st->set_range(mn, mn);
      rmin = mn;
      rmax = mn;
      break;
  }
  fprintf(out, "I %d %d %d\n", kind, mn, mx);

  int hotoff[4];
  for (int i = 0; i < 4; ++i) {
    hotoff[i] = static_cast<int>(g.r(1000003));
  }

  auto query = [&]() {
    fprintf(out, "H %d %d %d %d\n", st->buckets_ != nullptr ? 1 : 0, st->rangemin_, st->rangemax_,
            st->get_total());
    fprintf(out, "Q %d", st->mode());
    put_double(st->mean());
    put_double(st->sd());
    fprintf(out, " %d %d", st->min_bucket(), st->max_bucket());
    put_double(st->median());
    fprintf(out, "\n");
    double random_frac = g.r(1001) / 1000.0;
    fprintf(out, "L");
    for (double frac : kFracs) {
      put_double(st->ile(frac));
    }
    put_double(st->ile(random_frac));
    fprintf(out, "\n");
    int mid = rmin + (rmax - rmin) / 2;
    int random_value = rmin - 3 + static_cast<int>(g.r(rmax - rmin + 7));
    int values[8] = {rmin - 1, rmin, rmin + 1, mid, rmax - 1, rmax, rmax + 1, random_value};
    fprintf(out, "P");
    for (int value : values) {
      fprintf(out, " %d", st->pile_count(value));
    }
    uint32_t pile_hash = 0;
    for (int v = rmin; v <= rmax; ++v) {
      pile_hash = pile_hash * 31u + static_cast<uint32_t>(st->pile_count(v));
    }
    uint32_t min_hash = 0;
    for (int x = rmin - 1; x <= rmax + 1; ++x) {
      min_hash = min_hash * 3u + (st->local_min(x) ? 1u : 0u);
    }
    fprintf(out, " %u %u\n", pile_hash, min_hash);
    if (has) {
      for (int k : kModeCounts) {
        std::vector<KDPairInc<float, int>> modes;
        modes.push_back(KDPairInc<float, int>(1.0f, 7));
        int n = st->top_n_modes(k, modes);
        fprintf(out, "T %d %d %d", k, n, static_cast<int>(modes.size()));
        for (const auto &mode : modes) {
          put_float(mode.key());
          fprintf(out, " %d", mode.data());
        }
        fprintf(out, "\n");
      }
    }
    if (has && rmax > rmin) {
      float lower = kLowers[g.r(6)];
      float upper = kUppers[g.r(5)];
      float multiple = kMultiples[g.r(6)];
      int max_clusters = 1 + static_cast<int>(g.r(6));
      int iterations = 1 + static_cast<int>(g.r(4));
      STATS *clusters = new STATS[max_clusters + 1];
      for (int it = 0; it < iterations; ++it) {
        int ret = st->cluster(lower, upper, multiple, max_clusters, clusters);
        fprintf(out, "U %d\n", ret);
        for (int i = 0; i <= max_clusters; ++i) {
          uint32_t h = 0;
          for (int v = rmin; v <= rmax; ++v) {
            h = h * 31u + static_cast<uint32_t>(clusters[i].pile_count(v));
          }
          fprintf(out, "V %d %d %u %d", i, clusters[i].get_total(), h, clusters[i].mode());
          put_double(clusters[i].ile(0.5));
          fprintf(out, "\n");
        }
        uint32_t again = g.r(3);
        int value = rmin + static_cast<int>(g.r(rmax - rmin + 1));
        int count = 1 + static_cast<int>(g.r(3));
        if (again == 0) {
          st->add(value, count);
          fprintf(out, "A %d %d\n", value, count);
        }
      }
      delete[] clusters;
    }
  };

  int nops = 1 + static_cast<int>(g.r(25));
  for (int op = 0; op < nops; ++op) {
    uint32_t t = g.r(100);
    if (t < 55) {
      int width1 = rmax - rmin + 1;
      uint32_t sel = g.r(10);
      int hot = hotoff[g.r(4)] % width1;
      int uniform = rmin - 2 + static_cast<int>(g.r(width1 + 4));
      int below = rmin - static_cast<int>(g.r(5));
      int above = rmax + static_cast<int>(g.r(5));
      int value;
      if (sel < 6) {
        value = rmin + hot;
      } else if (sel < 8) {
        value = uniform;
      } else if (sel == 8) {
        value = below;
      } else {
        value = above;
      }
      int count = kAddCounts[g.r(8)];
      uint32_t big = g.r(30);
      int big_count = 1 + static_cast<int>(g.r(20000));
      uint32_t remove = g.r(6);
      int pile = st->pile_count(value);
      int remove_count = -static_cast<int>(g.r(pile + 1));
      if (big == 0) {
        count = big_count;
      }
      if (remove == 0) {
        count = remove_count;
      }
      st->add(value, count);
      fprintf(out, "A %d %d\n", value, count);
    } else if (t < 60) {
      st->clear();
      fprintf(out, "C\n");
    } else if (t < 67) {
      uint32_t k = g.r(4);
      int nmn = pick_min();
      int nw = pick_width();
      int ex = static_cast<int>(g.r(3));
      int nmx = nmn + nw;
      if (k == 0) {
        nmx = nmn + (rmax - rmin);
      } else if (k == 2) {
        nmx = nmn - 1 - ex;
      } else if (k == 3) {
        nmn = rmin;
        nmx = rmax;
      }
      bool ok = st->set_range(nmn, nmx);
      if (ok) {
        if (rmax - rmin != nmx - nmn) {
          has = true;
        }
        rmin = nmn;
        rmax = nmx;
      }
      fprintf(out, "R %d %d %d\n", ok ? 1 : 0, nmn, nmx);
    } else if (t < 72) {
      uint32_t k = g.r(10);
      int entry_count = rmax - rmin + 1;
      int factor = k < 8 ? kSmoothFactors[k] : (k == 8 ? entry_count : 3 * entry_count);
      bool run = factor <= 0 || static_cast<int64_t>(factor) * st->get_total() < (INT64_C(1) << 28);
      if (run) {
        st->smooth(factor);
      }
      fprintf(out, "M %d %d\n", factor, run ? 1 : 0);
    } else {
      query();
    }
  }
  query();
  delete st;
}

} // namespace

int main(int argc, char **argv) {
  if (argc < 2) {
    fprintf(stderr, "Usage: harness OUTPUT [SCENARIOS]\n");
    return 1;
  }
  int scenarios = argc > 2 ? atoi(argv[2]) : 4000;
  out = fopen(argv[1], "w");
  if (out == nullptr) {
    return 1;
  }
  for (int s = 0; s < scenarios; ++s) {
    run_scenario(s);
  }
  fprintf(out, "E %d\n", scenarios);
  fclose(out);
  return 0;
}
