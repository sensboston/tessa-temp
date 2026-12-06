// Native M4.3 line-finding smoke reference. Built against the pinned Tesseract 5.5.5 source.
#include "image.h"
#include "imagefind.h"
#include "linefind.h"
#include "tabvector.h"
#include <allheaders.h>
#include <algorithm>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>
#include <vector>

using namespace tesseract;

static uint64_t Hash(Pix *pix) {
  uint64_t h = 14695981039346656037ULL;
  const uint32_t *data = pixGetData(pix);
  for (int i = 0; i < pixGetWpl(pix) * pixGetHeight(pix); ++i) {
    h ^= data[i];
    h *= 1099511628211ULL;
  }
  return h;
}

int main(int argc, char **argv) {
  if (argc != 3) return 2;
  std::ofstream out(std::string(argv[2]) + "/m43-expected.txt");
  int cases = 0;
  for (int thickness = 1; thickness <= 10; ++thickness) {
    Pix *pix = pixCreate(640, 480, 1);
    pixRenderLine(pix, 30, 80, 610, 80, thickness, L_SET_PIXELS);
    pixRenderLine(pix, 210, 30, 210, 450, thickness, L_SET_PIXELS);
    Pix *mask_source = pixCopy(nullptr, pix);
    Image mask = ImageFind::FindImages(Image(mask_source), nullptr);
    out << "I " << thickness << ' ' << std::hex << Hash(mask.pix_) << std::dec << '\n';
    int vx = 0;
    int vy = 0;
    TabVector_LIST vertical;
    TabVector_LIST horizontal;
    Image image(pix);
    LineFinder::FindAndRemoveLines(300, false, image, &vx, &vy, nullptr, &vertical, &horizontal);
    out << "T " << thickness << ' ' << std::hex << Hash(pix) << std::dec << ' ' << vx << ' ' << vy << '\n';
    pixDestroy(&pix);
    ++cases;
  }
  std::vector<std::string> names;
  for (const auto &entry : std::filesystem::directory_iterator(argv[1])) {
    const std::string name = entry.path().filename().string();
    if (entry.is_regular_file() && entry.path().extension() == ".pnm" &&
        name.rfind("rect__", 0) != 0 && name.size() > 7 &&
        name.compare(name.size() - 7, 7, "__0.pnm") == 0) names.push_back(name);
  }
  std::sort(names.begin(), names.end());
  for (const std::string &name : names) {
    Pix *pix = pixRead((std::string(argv[1]) + "/" + name).c_str());
    if (pix == nullptr || pixGetDepth(pix) != 1) return 3;
    Pix *mask_source = pixCopy(nullptr, pix);
    Image mask = ImageFind::FindImages(Image(mask_source), nullptr);
    out << "I " << name << ' ' << std::hex << Hash(mask.pix_) << std::dec << '\n';
    int vx = 0;
    int vy = 0;
    TabVector_LIST vertical;
    TabVector_LIST horizontal;
    Image image(pix);
    LineFinder::FindAndRemoveLines(300, false, image, &vx, &vy, nullptr, &vertical, &horizontal);
    out << "P " << name << ' ' << std::hex << Hash(pix) << std::dec << ' ' << vx << ' ' << vy << '\n';
    pixDestroy(&pix);
    ++cases;
  }
  out << "END " << cases << '\n';
  return out ? 0 : 1;
}
