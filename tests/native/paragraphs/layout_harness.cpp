// Public TessBaseAPI paragraph output oracle: PSM 6 and 13 on a fixed multi-paragraph page.
// Dumps UTF-8, hOCR, and TSV as byte-exact hex, including paragraph separators and TSV level 3 rows.
#include <cstdio>
#include <iostream>
#include <memory>
#include <string>
#include <vector>

#include <allheaders.h>
#include <tesseract/baseapi.h>

#include "simddetect.h"

using namespace tesseract;

namespace {
std::string Hex(const char *text) {
  if (text == nullptr) {
    return "null";
  }
  static const char digits[] = "0123456789abcdef";
  std::string result;
  for (const unsigned char *p = reinterpret_cast<const unsigned char *>(text); *p != 0; ++p) {
    result += digits[*p >> 4];
    result += digits[*p & 15];
  }
  return result.empty() ? "-" : result;
}

int CountToken(const std::string &text, const std::string &token) {
  int count = 0;
  for (size_t at = 0; (at = text.find(token, at)) != std::string::npos; at += token.size()) {
    ++count;
  }
  return count;
}

int CountTsvLevel3(const std::string &tsv) {
  int count = 0;
  size_t start = 0;
  while (start < tsv.size()) {
    size_t end = tsv.find('\n', start);
    std::string row = tsv.substr(start, end == std::string::npos ? end : end - start);
    if (row.rfind("3\t", 0) == 0) {
      ++count;
    }
    if (end == std::string::npos) {
      break;
    }
    start = end + 1;
  }
  return count;
}

void Dump(TessBaseAPI &api, int psm, Pix *image) {
  api.SetPageSegMode(static_cast<PageSegMode>(psm));
  api.SetImage(image);
  int recognize = api.Recognize(nullptr);
  std::unique_ptr<char[]> utf8(api.GetUTF8Text());
  std::unique_ptr<char[]> hocr(api.GetHOCRText(0));
  std::unique_ptr<char[]> tsv(api.GetTSVText(0));
  std::string utf8_text = utf8 ? utf8.get() : "";
  std::string hocr_text = hocr ? hocr.get() : "";
  std::string tsv_text = tsv ? tsv.get() : "";
  std::cout << "CASE\t" << psm << "\t" << recognize << '\n';
  std::cout << "UTF8\t" << psm << '\t' << Hex(utf8.get()) << '\n';
  std::cout << "HOCR\t" << psm << '\t' << Hex(hocr.get()) << '\n';
  std::cout << "TSV\t" << psm << '\t' << Hex(tsv.get()) << '\n';
  std::cout << "METRICS\t" << psm << '\t' << CountToken(utf8_text, "\n\n") << '\t'
            << CountToken(hocr_text, "class='ocr_par'") << '\t' << CountTsvLevel3(tsv_text) << '\n';
  api.Clear();
}
}  // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: paragraphs-layout-harness <tessdata-root> <image>\n";
    return 2;
  }
  TessBaseAPI api;
  std::string datapath = std::string(argv[1]) + "/tessdata_fast";
  std::vector<std::string> variable_names = {"dotproduct"};
  std::vector<std::string> variable_values = {"generic"};
  if (api.Init(datapath.c_str(), "eng", OEM_LSTM_ONLY, nullptr, 0, &variable_names, &variable_values, false) != 0) {
    return 3;
  }
  SIMDDetect::Update();
  Pix *image = pixRead(argv[2]);
  if (image == nullptr) {
    return 4;
  }
  std::cout << "HARNESS\tparagraph-layout\t1\n";
  Dump(api, PSM_SINGLE_BLOCK, image);
  Dump(api, PSM_RAW_LINE, image);
  pixDestroy(&image);
  api.End();
  std::cout << "DONE\t2\n";
  return 0;
}
