// Native differential reference for M5.1 TessBaseAPI methods on the upstream 5.5.5 LSTM build.
// Run: m51-harness <tessdata-root> <corpus-root> <reference-directory>.
#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <cstdlib>
#include <fstream>
#include <iostream>
#include <memory>
#include <sstream>
#include <string>
#include <vector>

#include <allheaders.h>
#include <tesseract/baseapi.h>
#include <tesseract/renderer.h>
#include <tesseract/resultiterator.h>

#include "params.h"
#include "simddetect.h"

using namespace tesseract;

struct PixDeleter {
  void operator()(PIX *pix) const { pixDestroy(&pix); }
};

static std::string Hex(const char *text) {
  if (text == nullptr) return "null";
  static const char digits[] = "0123456789abcdef";
  std::string out;
  for (const unsigned char *p = reinterpret_cast<const unsigned char *>(text); *p; ++p) {
    out.push_back(digits[*p >> 4]);
    out.push_back(digits[*p & 15]);
  }
  return out.empty() ? "-" : out;
}

static std::string HexBytes(const unsigned char *data, size_t size) {
  if (data == nullptr) return "null";
  static const char digits[] = "0123456789abcdef";
  std::string out;
  out.reserve(size * 2);
  for (size_t i = 0; i < size; ++i) {
    out.push_back(digits[data[i] >> 4]);
    out.push_back(digits[data[i] & 15]);
  }
  return out.empty() ? "-" : out;
}

static std::string ReadFile(const std::string &path) {
  std::ifstream file(path, std::ios::binary);
  std::ostringstream data;
  data << file.rdbuf();
  return data.str();
}

static std::string HashPix(PIX *pix) {
  if (pix == nullptr) return "null";
  uint64_t hash = 14695981039346656037ULL;
  int width = pixGetWidth(pix), height = pixGetHeight(pix), depth = pixGetDepth(pix);
  for (int y = 0; y < height; ++y) {
    for (int x = 0; x < width; ++x) {
      l_uint32 value = 0;
      pixGetPixel(pix, x, y, &value);
      for (int byte = 0; byte < 4; ++byte) {
        hash ^= static_cast<unsigned char>(value >> (8 * byte));
        hash *= 1099511628211ULL;
      }
    }
  }
  std::ostringstream out;
  out << width << 'x' << height << 'x' << depth << ':' << std::hex << hash;
  return out.str();
}

static void DumpComponents(std::ostream &out, const std::string &run, const char *name,
                           Boxa *boxes, Pixa *images, int *blockids, int *paraids) {
  int count = boxes == nullptr ? -1 : boxaGetCount(boxes);
  out << "COMP\t" << run << '\t' << name << '\t' << count;
  if (count > 0) {
    for (int i = 0; i < count; ++i) {
      BOX *box = boxaGetBox(boxes, i, L_CLONE);
      int x = 0, y = 0, w = 0, h = 0;
      boxGetGeometry(box, &x, &y, &w, &h);
      boxDestroy(&box);
      PIX *pix = images == nullptr ? nullptr : pixaGetPix(images, i, L_CLONE);
      out << '\t' << x << ',' << y << ',' << x + w << ',' << y + h << ':' << HashPix(pix);
      if (blockids != nullptr) out << ':' << blockids[i];
      if (paraids != nullptr) out << ':' << paraids[i];
      pixDestroy(&pix);
    }
  }
  out << '\n';
  boxaDestroy(&boxes);
  pixaDestroy(&images);
}

static void DumpRun(std::ostream &out, const std::string &run, TessBaseAPI &api, int rc) {
  std::unique_ptr<char[]> box(api.GetBoxText(0));
  std::unique_ptr<char[]> unlv(api.GetUNLVText());
  int offset = 0;
  float slope = 0.0f;
  bool direction = api.GetTextDirection(&offset, &slope);
  int *orientations = nullptr;
  bool *vertical = nullptr;
  api.GetBlockTextOrientations(&orientations, &vertical);
  Pixa *text_images = nullptr;
  Boxa *text_blocks = api.GetComponentImages(RIL_BLOCK, true, false, 0, &text_images, nullptr, nullptr);
  int orientation_count = text_blocks == nullptr ? 0 : boxaGetCount(text_blocks);
  boxaDestroy(&text_blocks);
  pixaDestroy(&text_images);
  int blobs = -1;
  int text_length = api.TextLength(&blobs);
  float gradient = api.GetGradient();
  uint32_t gradient_bits = 0;
  uint32_t slope_bits = 0;
  std::memcpy(&gradient_bits, &gradient, sizeof(gradient_bits));
  std::memcpy(&slope_bits, &slope, sizeof(slope_bits));
  out << "RUN\t" << run << '\t' << rc << '\t' << api.GetSourceYResolution() << '\t'
      << std::hex << gradient_bits << std::dec << '\t' << direction << ',' << offset << ',' << std::hex
      << slope_bits << std::dec << '\t' << text_length << ',' << blobs << '\t' << Hex(box.get()) << '\t'
      << Hex(unlv.get()) << '\t' << orientation_count;
  if (orientations != nullptr && vertical != nullptr) {
    for (int i = 0; i < orientation_count; ++i) out << '\t' << orientations[i] << ',' << vertical[i];
  }
  out << '\n';
  delete[] orientations;
  delete[] vertical;
}

static void DumpAllComponents(std::ostream &out, const std::string &run, TessBaseAPI &api) {
  Pixa *images = nullptr;
  int *blocks = nullptr;
  int *paras = nullptr;
  Boxa *boxes = api.GetRegions(&images);
  DumpComponents(out, run, "regions", boxes, images, nullptr, nullptr);
  images = nullptr; blocks = nullptr; paras = nullptr;
  Boxa *boxes = api.GetTextlines(false, 0, &images, &blocks, &paras);
  DumpComponents(out, run, "lines", boxes, images, blocks, paras);
  delete[] blocks; delete[] paras;
  images = nullptr; blocks = nullptr;
  boxes = api.GetStrips(&images, &blocks);
  DumpComponents(out, run, "strips", boxes, images, blocks, nullptr);
  delete[] blocks;
  images = nullptr;
  boxes = api.GetWords(&images);
  DumpComponents(out, run, "words", boxes, images, nullptr, nullptr);
  images = nullptr;
  boxes = api.GetConnectedComponents(&images);
  DumpComponents(out, run, "symbols", boxes, images, nullptr, nullptr);
  for (int level = RIL_BLOCK; level <= RIL_SYMBOL; ++level) {
    images = nullptr; blocks = nullptr; paras = nullptr;
    boxes = api.GetComponentImages(static_cast<PageIteratorLevel>(level), false, false, 0,
                                   &images, &blocks, &paras);
    std::string name = "level" + std::to_string(level);
    DumpComponents(out, run, name.c_str(), boxes, images, blocks, paras);
    delete[] blocks; delete[] paras;
  }
}

static std::string DataDirectoryName(const char *path) {
  std::string value = path == nullptr ? "" : path;
  while (!value.empty() && (value.back() == '/' || value.back() == '\\')) value.pop_back();
  size_t separator = value.find_last_of("/\\");
  return separator == std::string::npos ? value : value.substr(separator + 1);
}

static void DumpMetadata(std::ostream &out, const std::string &model, TessBaseAPI &api) {
  std::vector<std::string> loaded, available;
  api.GetLoadedLanguagesAsVector(&loaded);
  api.GetAvailableLanguagesAsVector(&available);
  out << "META\t" << model << '\t' << Hex(DataDirectoryName(api.GetDatapath()).c_str()) << '\t'
      << Hex(api.GetInitLanguagesAsString());
  for (const auto &lang : loaded) out << '\t' << Hex(lang.c_str());
  out << '\n';
  for (const auto &lang : available) out << "LANG\t" << model << '\t' << Hex(lang.c_str()) << '\n';
}

int main(int argc, char **argv) {
  if (argc != 4) {
    std::cerr << "Usage: m51-harness tessdata-root corpus-root reference-directory\n";
    return 2;
  }
  const std::vector<std::string> pages = {
      "phototest.tif", "phototest_2.tif", "eurotext.tif", "segmodeimg.tif",
      "phototestrot.tif", "8071_093.3B.tif", "8087_054.3G.tif"};
  const PageSegMode modes[] = {PSM_SINGLE_BLOCK, PSM_SINGLE_LINE, PSM_SINGLE_WORD, PSM_RAW_LINE};
  const char *qualities[] = {"fast", "best"};
  const std::string corpus = argv[2];
  const std::string refs = argv[3];
  std::ofstream out(refs + "/m51-expected.txt");
  if (!out) return 1;
  out << "HARNESS\tm51\t1\n";
  int runs = 0;
  for (const char *quality : qualities) {
    const std::string model = std::string(argv[1]) + "/tessdata_" + quality;
    TessBaseAPI api;
    std::vector<std::string> vars = {"dotproduct"};
    std::vector<std::string> vals = {"generic"};
    int init = api.Init(model.c_str(), "eng", OEM_LSTM_ONLY, nullptr, 0, &vars, &vals, false);
    SIMDDetect::Update();
    out << "INIT\t" << quality << '\t' << init << '\n';
    if (init != 0) return 1;
    DumpMetadata(out, quality, api);
    for (const auto &page : pages) {
      const std::string path = corpus + "/pages/" + page;
      for (PageSegMode mode : modes) {
        std::unique_ptr<Pix, PixDeleter> pix(pixRead(path.c_str()));
        if (!pix) return 1;
        api.SetPageSegMode(mode);
        api.SetInputName(page.c_str());
        api.SetImage(pix.get());
        int rc = api.Recognize(nullptr);
        std::string run = std::string(quality) + "/" + page + "/" + std::to_string(static_cast<int>(mode));
        api.SetSourceResolution(300);
        out << "INPUT\t" << run << '\t' << Hex(api.GetInputName()) << '\t' << HashPix(api.GetInputImage())
            << '\t' << api.GetSourceYResolution() << '\n';
        DumpRun(out, run, api, rc);
        DumpAllComponents(out, run, api);
        ++runs;
      }
    }

    // TesseractRect uses an 8-bit grayscale buffer from the first corpus page.
    {
      std::unique_ptr<Pix, PixDeleter> original(pixRead((corpus + "/pages/phototest.tif").c_str()));
      std::unique_ptr<Pix, PixDeleter> grey(pixConvertTo8(original.get(), 0));
      int width = pixGetWidth(grey.get()), height = pixGetHeight(grey.get());
      std::vector<unsigned char> bytes(static_cast<size_t>(width) * height);
      for (int y = 0; y < height; ++y) {
        for (int x = 0; x < width; ++x) {
          l_uint32 pixel = 0;
          pixGetPixel(grey.get(), x, y, &pixel);
          bytes[static_cast<size_t>(y) * width + x] = static_cast<unsigned char>(pixel);
        }
      }
      api.SetPageSegMode(PSM_SINGLE_BLOCK);
      std::unique_ptr<char[]> text(api.TesseractRect(bytes.data(), 1, width, 0, 0, width, height));
      out << "RECT\t" << quality << '\t' << Hex(text.get()) << '\n';
    }

    // Build a two-page TIFF from pinned pages and exercise ProcessPages with chained text and TSV renderers.
    const std::string multipage = refs + "/m51-multipage.tif";
    PIXA *pixa = pixaCreate(2);
    pixaAddPix(pixa, pixRead((corpus + "/pages/phototest.tif").c_str()), L_INSERT);
    pixaAddPix(pixa, pixRead((corpus + "/pages/phototest_2.tif").c_str()), L_INSERT);
    if (pixaWriteMultipageTiff(multipage.c_str(), pixa) != 0) return 1;
    pixaDestroy(&pixa);
    TessTextRenderer textRenderer((refs + "/m51-render").c_str());
    TessTsvRenderer tsvRenderer((refs + "/m51-render").c_str());
    textRenderer.insert(&tsvRenderer);
    api.SetPageSegMode(PSM_SINGLE_BLOCK);
    bool processed = api.ProcessPages(multipage.c_str(), nullptr, 0, &textRenderer);
    out << "PROCESS\t" << quality << '\t' << processed << '\t'
        << Hex(ReadFile(refs + "/m51-render.txt").c_str()) << '\t'
        << Hex(ReadFile(refs + "/m51-render.tsv").c_str()) << '\n';
  }
  out << "DONE\t" << runs << '\n';
  return 0;
}
