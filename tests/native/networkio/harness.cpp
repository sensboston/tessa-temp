// M1.4 differential harness. Calls the real pinned 5.5.5 sources, never copies them.
// Every operation is followed by the full logical matrix, float as signed int32 bits.
#include "networkio.h"
#include "simddetect.h"
#include "functions.h"
#include "allheaders.h"
#include <fstream>
#include <iostream>
#include <cstring>
#include <cstdint>
#include <cstdlib>
#include <cmath>
#include <vector>
using namespace tesseract;

static std::ofstream out;

// Same LCG as TRand and the M1.2 harness.
static uint32_t Next(uint64_t &state) {
  state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
  return static_cast<uint32_t>(state >> 33);
}

static int32_t Bits(float x) {
  int32_t b;
  std::memcpy(&b, &x, sizeof(b));
  return b;
}

static void Dump(const NetworkIO &io) {
  out << "D " << io.int_mode() << ' ' << io.Width() << ' ' << io.NumFeatures();
  for (int t = 0; t < io.Width(); ++t) {
    for (int f = 0; f < io.NumFeatures(); ++f) {
      out << ' ' << (io.int_mode() ? static_cast<int>(io.i(t)[f]) : Bits(io.f(t)[f]));
    }
  }
  out << '\n';
}

static void IndexValues(const StrideMap::Index &index) {
  out << ' ' << index.t() << ' ' << index.IsValid();
  for (int d = 0; d < FD_DIMSIZE; ++d) {
    auto dim = static_cast<FlexDimensions>(d);
    out << ' ' << index.index(dim) << ' ' << index.MaxIndexOfDim(dim) << ' ' << index.IsLast(dim);
    for (int delta : {-11, -1, 0, 1, 11}) {
      auto copy = index;
      bool valid = copy.AddOffset(delta, dim);
      out << ' ' << valid << ' ' << copy.t();
    }
  }
}

static void DumpMap(const StrideMap &map) {
  out << "V " << map.Width();
  for (int d = 0; d < FD_DIMSIZE; ++d) {
    out << ' ' << map.Size(static_cast<FlexDimensions>(d));
  }
  StrideMap::Index index(map);
  do {
    IndexValues(index);
  } while (index.Increment());
  index.InitToLast();
  do {
    IndexValues(index);
  } while (index.Decrement());
  out << '\n';
}

static void Values(const std::vector<float> &values) {
  out << "F " << values.size();
  for (float value : values) {
    out << ' ' << Bits(value);
  }
  out << '\n';
}

static void Scenario(int scenario, bool mode) {
  uint64_t state = scenario + 1;
  std::vector<std::pair<int,int>> sizes;
  int batches = 1 + Next(state) % 4;
  out << "M " << batches;
  for (int b = 0; b < batches; ++b) {
    int h = 2 + Next(state) % 5;
    int w = 2 + Next(state) % 6;
    sizes.emplace_back(h, w);
    out << ' ' << h << ' ' << w;
  }
  out << '\n';
  StrideMap map;
  map.SetStride(sizes);
  DumpMap(map);
  StrideMap transformed = map;
  out << "MS 2 1\n";
  transformed.ScaleXY(2, 1);
  DumpMap(transformed);
  out << "MT\n";
  transformed.TransposeXY();
  DumpMap(transformed);
  out << "MR\n";
  transformed.ReduceWidthTo1();
  DumpMap(transformed);
  // Appending is intentional upstream SetStride behavior; the max dimensions
  // are recomputed from the newly supplied pairs only.
  out << "MA 1 4 5\n";
  transformed.SetStride({{4,5}});
  DumpMap(transformed);
  int features = 2 + Next(state) % 13;
  NetworkIO a, b, c;
  out << "R " << mode << ' ' << features << '\n';
  a.ResizeToMap(mode, map, features);
  a.Zero();
  Dump(a);
  std::vector<float> line(features);
  for (int t = 0; t < a.Width(); ++t) {
    out << "W " << t;
    for (float &v : line) {
      v = (static_cast<int>(Next(state) % 8000001) - 4000000) / 1000000.0f;
      out << ' ' << Bits(v);
    }
    out << '\n';
    a.WriteTimeStep(t, line.data());
    Dump(a);
  }
  out << "ZI\n";
  a.ZeroInvalidElements();
  Dump(a);
  TRand randomizer;
  randomizer.set_seed(scenario + 1);
  out << "RAND " << scenario + 1 << '\n';
  a.Randomize(0, 1, features - 1, &randomizer);
  Dump(a);
  out << "PIX\n";
  a.SetPixel(0, 0, 17, 2.5f, 91.75f);
  Dump(a);
  out << "PART\n";
  a.WriteTimeStepPart(1, 1, features - 1, line.data());
  Dump(a);
  out << "COPY\n";
  a.CopyTimeStepGeneral(0, 1, features - 1, a, 1, 0);
  Dump(a);
  out << "READ\n";
  a.ReadTimeStep(0, line.data());
  Values(line);
  out << "ADD\n";
  a.AddTimeStep(1, line.data());
  a.AddTimeStepPart(0, 1, features - 1, line.data());
  Values(line);
  out << "Y\n";
  b.CopyWithYReversal(a);
  Dump(b);
  out << "X\n";
  b.CopyWithXReversal(a);
  Dump(b);
  out << "T\n";
  b.CopyWithXYTranspose(a);
  Dump(b);
  out << "SCALED\n";
  b.ResizeScaled(a, 2, 1, features);
  b.Zero();
  Dump(b);
  out << "X1\n";
  b.ResizeXTo1(a, features);
  b.Zero();
  Dump(b);
  out << "PACK\n";
  b.Resize(a, features * 2);
  b.Zero();
  b.CopyPacking(a, 0);
  b.CopyPacking(a, features);
  Dump(b);
  out << "UNPACK\n";
  c.CopyUnpacking(b, 1, features);
  Dump(c);
  out << "POOL\n";
  c.CopyTimeStepFrom(0, a, 0);
  std::vector<int> maxes(features, -1);
  c.MaxpoolTimeStep(0, a, 1, maxes.data());
  Dump(c);
  out << "I " << features;
  for (int v : maxes) {
    out << ' ' << v;
  }
  out << '\n';
  out << "MAX\nF 2 " << Bits(a.Max()) << ' ' << Bits(a.MinOfMaxes()) << '\n';
  out << "ZERO\n";
  c.ZeroTimeStep(0);
  Dump(c);
  out << "ALL\n";
  c.CopyAll(a);
  Dump(c);
  if (!mode) {
    out << "NORM\n";
    c.CopyWithNormalization(a, b);
    Dump(c);
    out << "SCALE\n";
    c.ScaleFloatBy(0.75f);
    Dump(c);
    out << "SUM\n";
    c.AddAllToFloat(a);
    Dump(c);
    out << "SUB\n";
    c.SubtractAllFromFloat(a);
    Dump(c);
    out << "CLIP\n";
    c.ClipVector(0, 0.5f);
    Dump(c);
    out << "FUNC\n";
    c.FuncMultiply<HFunc>(a, 0, line.data());
    Values(line);
    out << "TRANSPOSE\n";
    TransposedArray ta;
    a.Transpose(&ta);
    std::vector<float> flat;
    for (int r = 0; r < ta.dim1(); ++r) {
      for (int f = 0; f < ta.dim2(); ++f) {
        flat.push_back(ta(r, f));
      }
    }
    Values(flat);
    out << "ACT\n";
    for (int t = 0; t < a.Width(); ++t) {
      a.SetActivations(t, t % features, 0.75f);
      a.EnsureBestLabel(t, (t + 1) % features);
      a.EnsureBestLabel(t, (t + 1) % features);
    }
    Dump(a);
    out << "SCORES\n";
    std::vector<float> scores;
    for (int t = 0; t < a.Width(); ++t) {
      float score;
      scores.push_back(a.BestLabel(t, 0, features - 1, &score));
      scores.push_back(score);
    }
    for (int end = 1; end <= a.Width(); ++end) {
      float rating, certainty;
      a.ScoresOverRange(0, end, 0, features - 1, &rating, &certainty);
      scores.push_back(rating);
      scores.push_back(certainty);
      scores.push_back(a.BestChoiceOverRange(0, end, -1, features - 1, &rating, &certainty));
      scores.push_back(rating);
      scores.push_back(certainty);
    }
    std::vector<int> labels = {0, 1};
    scores.push_back(a.PositionOfBestMatch(labels, 0, a.Width()));
    scores.push_back(a.ScoreOfLabels(labels, 0));
    Values(scores);
  }
  out << "RFLOAT\n";
  b.ResizeFloat(a, features);
  b.Zero();
  Dump(b);
  out << "COMBINE\n";
  b.Resize(a, features + 1);
  TRand combine_random;
  combine_random.set_seed(84);
  for (int t = 0; t < b.Width(); ++t) {
    b.Randomize(t, 0, features + 1, &combine_random);
  }
  c.CombineOutputs(a, b);
  Dump(c);
  // A 2-D buffer has no stride map, unlike ResizeToMap.
  out << "R2\n";
  c.Resize2d(mode, 3, features);
  c.Zero();
  Dump(c);
}

static void ImageScenario(Pix *pix, int id, bool mode, int variant) {
  out << "IMAGE " << id << ' ' << mode << ' ' << variant << '\n';
  StaticShape shape;
  int width = pixGetWidth(pix);
  int height = pixGetHeight(pix);
  bool color = pixGetDepth(pix) == 32;
  shape.SetShape(1, variant == 2 ? 1 : (variant == 1 ? height + 2 : 0),
                 variant == 0 ? 0 : width + 3, variant == 2 ? height : (color ? 3 : 1));
  NetworkIO io;
  io.set_int_mode(mode);
  TRand randomizer;
  randomizer.set_seed(42);
  io.FromPix(shape, pix, &randomizer);
  Dump(io);
}

static Pix *Synthetic(int id) {
    int width = id == 3 ? 1 : (id == 4 ? 2 : 3 + id * 3);
    int height = 3 + id;
    bool color = id >= 12;
    Pix *pix = pixCreate(width, height, color ? 32 : 8);
    for (int y = 0; y < height; ++y) {
      for (int x = 0; x < width; ++x) {
        uint32_t pixel = (x * 37 + y * 19 + id * 11) % 256;
        if (id == 5) {
          pixel = 73;
        }
        if (color) {
          pixel = (pixel << 24) | ((255 - pixel) << 16) | ((pixel / 2) << 8);
        }
        pixSetPixel(pix, x, y, pixel);
      }
    }
    return pix;
}

int main(int argc, char **argv) {
  if (argc != 3) {
    return 2;
  }
  out.open(argv[1]);
  if (!out) {
    return 3;
  }
  for (int scenario = 0; scenario < 64; ++scenario) {
    for (bool mode : {false, true}) {
      Scenario(scenario, mode);
    }
  }
  // Sample all logf exponent bins, dense mantissas, and certainty boundaries.
  uint64_t state = 2026;
  for (int n = 0; n < 100000; ++n) {
    uint32_t bits = 1 + Next(state) % 0x7f7fffff;
    float x;
    std::memcpy(&x, &bits, 4);
    out << "LOG " << Bits(x) << ' ' << Bits(std::log(x)) << '\n';
  }
  for (int bits : {0, 1, 0x310da432, 0x310da433, 0x3f800000, 0x7f800000}) {
    float x;
    std::memcpy(&x, &bits, 4);
    out << "CERT " << bits << ' ' << Bits(NetworkIO::ProbToCertainty(x)) << '\n';
  }
  // Corpus images are converted exactly as Input::PreparePixInput (1-bit -> 8-bit).
  const char *files[] = {"blocks/HelloGoogle.tif", "blocks/devatest.png", "pages/phototest.tif"};
  for (int id = 0; id < 3; ++id) {
    std::string path = std::string(argv[2]) + "/" + files[id];
    Pix *src = pixRead(path.c_str());
    if (!src) {
      return 4;
    }
    Pix *grey = pixConvertTo8(src, false);
    pixDestroy(&src);
    for (bool mode : {false, true}) {
      for (int variant = 0; variant < 3; ++variant) {
        ImageScenario(grey, id, mode, variant);
      }
    }
    pixDestroy(&grey);
  }
  for (int id = 3; id < 15; ++id) {
    Pix *pix = Synthetic(id);
    bool color = pixGetDepth(pix) == 32;
    for (bool mode : {false, true}) {
      for (int variant = 0; variant < (color ? 2 : 3); ++variant) {
        ImageScenario(pix, id, mode, variant);
      }
    }
    pixDestroy(&pix);
  }
  for (bool mode : {false, true}) {
    out << "BATCH " << mode << '\n';
    Pix *p = Synthetic(6);
    Pix *q = Synthetic(7);
    StaticShape shape;
    shape.SetShape(2, 0, 0, 1);
    NetworkIO io;
    io.set_int_mode(mode);
    TRand randomizer;
    randomizer.set_seed(42);
    io.FromPixes(shape, {Image(p), Image(q)}, &randomizer);
    Dump(io);
    pixDestroy(&p);
    pixDestroy(&q);
  }
  out << "END\n";
  return out ? 0 : 5;
}
