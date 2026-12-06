// Native reference harness for M4.3/M4.4. The implementation files are included by build.sh so
// their file-local pixel helpers can be exercised directly; they are the pinned upstream sources.
#include "tabvector.cpp"
#include "linefind.cpp"
#include "imagefind.cpp"

#include <allheaders.h>
#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>
#include <vector>

namespace fs = std::filesystem;
using namespace tesseract;

static constexpr uint64_t kBasis = 14695981039346656037ULL;
static void Mix(uint64_t *h, uint64_t v) {
  *h ^= v;
  *h *= 1099511628211ULL;
}

static uint64_t HashPix(Pix *pix) {
  uint64_t h = kBasis;
  if (pix == nullptr) {
    Mix(&h, 0);
    return h;
  }
  int w = pixGetWidth(pix);
  int ht = pixGetHeight(pix);
  Mix(&h, w);
  Mix(&h, ht);
  Mix(&h, pixGetDepth(pix));
  for (int y = 0; y < ht; ++y) {
    for (int x = 0; x < w; ++x) {
      Mix(&h, Image::getDataBit(pixGetData(pix) + y * pixGetWpl(pix), x));
    }
  }
  return h;
}

static std::string Hex(uint64_t value) {
  char text[32];
  std::snprintf(text, sizeof(text), "%016llx", static_cast<unsigned long long>(value));
  return text;
}

static void EmitPix(std::ofstream &out, const std::string &name, Pix *pix) {
  out << "P " << name << " " << (pix == nullptr ? 0 : pixGetWidth(pix)) << " "
      << (pix == nullptr ? 0 : pixGetHeight(pix)) << " " << Hex(HashPix(pix)) << '\n';
}

static Pix *MakeSynthetic(int id) {
  Pix *pix = pixCreate(1000, 800, 1);
  if (id == 0) {
    pixRasterop(pix, 100, 80, 800, 3, PIX_SET, nullptr, 0, 0);
    pixRasterop(pix, 200, 100, 4, 600, PIX_SET, nullptr, 0, 0);
  } else if (id == 1) {
    for (int i = 0; i < 8; ++i) {
      pixRasterop(pix, 80 + i * 100, 50, 2 + i, 690, PIX_SET, nullptr, 0, 0);
      pixRasterop(pix, 60, 100 + i * 75, 850, 2 + i, PIX_SET, nullptr, 0, 0);
    }
  } else if (id == 2) {
    pixRasterop(pix, 40, 40, 900, 6, PIX_SET, nullptr, 0, 0);
    pixRasterop(pix, 40, 750, 900, 6, PIX_SET, nullptr, 0, 0);
    pixRasterop(pix, 40, 40, 6, 716, PIX_SET, nullptr, 0, 0);
    pixRasterop(pix, 934, 40, 6, 716, PIX_SET, nullptr, 0, 0);
  }
  return pix;
}

static void RunImage(std::ofstream &out, const std::string &name, Pix *pix, int resolution) {
  std::cerr << "M43 begin " << name << " " << pixGetWidth(pix) << "x" << pixGetHeight(pix) << std::endl;
  out << "I " << name << " " << pixGetWidth(pix) << " " << pixGetHeight(pix) << '\n';
  Image vline = nullptr;
  Image non_vline = nullptr;
  Image hline = nullptr;
  Image non_hline = nullptr;
  Image intersections = nullptr;
  Image music = nullptr;
  std::cerr << "M43 line masks" << std::endl;
  GetLineMasks(resolution, Image(pix), &vline, &non_vline, &hline, &non_hline,
               &intersections, &music, nullptr);
  EmitPix(out, "vline_mask", vline);
  EmitPix(out, "non_vline_mask", non_vline);
  EmitPix(out, "hline_mask", hline);
  EmitPix(out, "non_hline_mask", non_hline);
  EmitPix(out, "intersection_mask", intersections);
  EmitPix(out, "mask_music", music);
  vline.destroy();
  non_vline.destroy();
  hline.destroy();
  non_hline.destroy();
  intersections.destroy();
  music.destroy();

  std::cerr << "M43 find images" << std::endl;
  Image image_mask = ImageFind::FindImages(Image(pix), nullptr);
  EmitPix(out, "images", image_mask);
  image_mask.destroy();

  // The upstream rectangularizer assumes its component-level scan never
  // returns a zero-area rectangle. Corpus pages contain many degenerate
  // one-pixel components that violate that assumption (pixCreate(0, n), then
  // a null dereference). Exercise it only on the controlled synthetic cases.
  if (name.rfind("synthetic/", 0) == 0) {
    std::cerr << "M43 rectangularize" << std::endl;
    Boxa *boxes = nullptr;
    Pixa *components = nullptr;
    Boxa *mask_boxes = nullptr;
    Pixa *mask_components = nullptr;
    ConnCompAndRectangularize(Image(pix), nullptr, &boxes, &components, &mask_boxes, &mask_components);
    out << "CC " << boxaGetCount(boxes) << " " << pixaGetCount(components) << " "
        << boxaGetCount(mask_boxes) << " " << pixaGetCount(mask_components) << '\n';
    for (int i = 0; i < pixaGetCount(components); ++i) {
      Pix *component = pixaGetPix(components, i, L_CLONE);
      int xs, ys, xe, ye;
      bool rectangular = pixNearlyRectangular(Image(component), kMinRectangularFraction,
                                               kMaxRectangularFraction, kMaxRectangularGradient,
                                               &xs, &ys, &xe, &ye);
      out << "R " << i << " " << rectangular << " " << xs << " " << ys << " " << xe << " " << ye
          << " " << Hex(HashPix(component)) << '\n';
      pixDestroy(&component);
    }
    boxaDestroy(&boxes);
    pixaDestroy(&components);
    boxaDestroy(&mask_boxes);
    pixaDestroy(&mask_components);
  }

  uint8_t c1[4] = {0, 0, 0, 255};
  uint8_t c2[4] = {10, 0, 0, 255};
  uint8_t cp[4] = {0, 10, 0, 255};
  out << "D " << ImageFind::ColorDistanceFromLine(c1, c2, cp) << '\n';
  TBOX im_box(0, 0, 1000, 800);
  TBOX count_box(100, 100, 200, 200);
  out << "C " << ImageFind::CountPixelsInRotatedBox(count_box, im_box, FCOORD(1.0f, 0.0f),
                                                   Image(pix)) << '\n';

  std::cerr << "M43 bounds and line removal" << std::endl;
  int x0 = 0;
  int y0 = 0;
  int x1 = pixGetWidth(pix);
  int y1 = pixGetHeight(pix);
  bool bounds = ImageFind::BoundsWithinRect(Image(pix), &x0, &y0, &x1, &y1);
  out << "B " << bounds << " " << x0 << " " << y0 << " " << x1 << " " << y1 << '\n';

  Pix *working = pixCopy(nullptr, pix);
  Image work_image(working);
  Image music_mask = nullptr;
  int vertical_x = 0;
  int vertical_y = 1;
  TabVector_LIST verticals;
  TabVector_LIST horizontals;
  LineFinder::FindAndRemoveLines(resolution, false, work_image, &vertical_x, &vertical_y,
                                 &music_mask, &verticals, &horizontals);
  EmitPix(out, "lines_removed", working);
  EmitPix(out, "music_mask", music_mask);
  out << "V " << vertical_x << " " << vertical_y << " " << verticals.length();
  TabVector_IT vit(&verticals);
  for (vit.mark_cycle_pt(); !vit.cycled_list(); vit.forward()) {
    TabVector *vector = vit.data();
    out << " " << vector->startpt().x() << "," << vector->startpt().y() << ","
        << vector->endpt().x() << "," << vector->endpt().y() << "," << vector->sort_key();
  }
  out << '\n';
  out << "H " << horizontals.length();
  TabVector_IT hit(&horizontals);
  for (hit.mark_cycle_pt(); !hit.cycled_list(); hit.forward()) {
    TabVector *vector = hit.data();
    out << " " << vector->startpt().x() << "," << vector->startpt().y() << ","
        << vector->endpt().x() << "," << vector->endpt().y() << "," << vector->sort_key();
  }
  out << '\n';
  pixDestroy(&working);
  music_mask.destroy();
  out << "ENDIMAGE\n";
}

static void RunTabVector(std::ofstream &out) {
  TabVector vector;
  vector.set_startpt(ICOORD(0, 0));
  vector.set_endpt(ICOORD(100, 100));
  out << "T " << vector.XAtY(50) << " " << vector.VOverlap(90, 10) << " ";
  vector.XYFlip();
  out << vector.startpt().x() << " " << vector.startpt().y() << '\n';
  auto *left = new TabVector();
  auto *right = new TabVector();
  left->set_startpt(ICOORD(100, 0));
  left->set_endpt(ICOORD(100, 100));
  right->set_startpt(ICOORD(104, 0));
  right->set_endpt(ICOORD(104, 100));
  TabVector_LIST vectors;
  TabVector_IT it(&vectors);
  it.add_to_end(left);
  it.add_to_end(right);
  TabVector::MergeSimilarTabVectors(ICOORD(0, 100), &vectors, nullptr);
  out << "M " << vectors.length() << '\n';
  TabVector *merged = it.extract();
  delete merged;
}

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir);
  std::ofstream out(out_dir / "m43-expected.txt");
  RunTabVector(out);
  int images = 0;
  for (int id = 0; id < 3; ++id) {
    Pix *pix = MakeSynthetic(id);
    RunImage(out, "synthetic/" + std::to_string(id), pix, 300);
    pixDestroy(&pix);
    ++images;
  }
  std::vector<std::string> names;
  if (fs::exists(binarize)) {
    for (const auto &entry : fs::directory_iterator(binarize)) {
      std::string name = entry.path().filename().string();
      if (entry.is_regular_file() && entry.path().extension() == ".pnm" &&
          name.size() > 7 && name.compare(name.size() - 7, 7, "__0.pnm") == 0 &&
          name.rfind("rect__", 0) != 0) {
        names.push_back(name);
      }
    }
  }
  std::sort(names.begin(), names.end());
  for (const std::string &name : names) {
    Pix *pix = pixRead((binarize / name).string().c_str());
    if (pix == nullptr || pixGetDepth(pix) != 1) {
      std::cerr << "cannot read binary image " << name << '\n';
      return 1;
    }
    RunImage(out, "binarize/" + name, pix, 300);
    pixDestroy(&pix);
    ++images;
  }
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
