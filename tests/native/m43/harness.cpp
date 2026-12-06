// Native M4.3 line-finding smoke reference. Built against the pinned Tesseract 5.5.5 source.
#include "image.h"
#include "linefind.h"
#include "tabvector.h"
#include <allheaders.h>
#include <cstdint>
#include <fstream>
#include <iostream>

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
  for (int thickness = 1; thickness <= 10; ++thickness) {
    Pix *pix = pixCreate(640, 480, 1);
    pixRenderLine(pix, 30, 80, 610, 80, thickness, L_SET_PIXELS);
    pixRenderLine(pix, 210, 30, 210, 450, thickness, L_SET_PIXELS);
    int vx = 0;
    int vy = 0;
    TabVector_LIST vertical;
    TabVector_LIST horizontal;
    Image image(pix);
    LineFinder::FindAndRemoveLines(300, false, image, &vx, &vy, nullptr, &vertical, &horizontal);
    out << thickness << ' ' << std::hex << Hash(pix) << std::dec << ' ' << vx << ' ' << vy << '\n';
    pixDestroy(&pix);
  }
  out << "END 10\n";
  return out ? 0 : 1;
}
