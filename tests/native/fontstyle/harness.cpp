// Native differential reference for M5.4: the font style estimation (src/ccmain/fontstyle.cpp, parameter
// lstm_font_attributes) and the functions of src/ccmain/output.cpp of the real upstream Tesseract 5.5.5 library
// (tools/reference/390-fontstyle-reference.sh).
//
// The harness links the unchanged library sources of the DISABLED_LEGACY_ENGINE build and writes one row per fact.
// Rows are tab separated, floats are written as their bits (8 hex digits), text is hex encoded ("-" is empty).
//
// Part 1, synthetic input without a model (the generators use the xorshift Rng below, and the managed test makes
// the same input with the same calls in the same order):
//   SHAPE   <i> <ret> <slant> <has_slant> <stroke_width>   MeasureTextShape on a generated binary image
//   WEIGHTS <i> <n> <weight>,...                           SetWordWeights on generated words of several lines
//   UNDER   <i> <flags>                                    FindUnderlinedWords on a generated text line
//   NAMELESS <bold><italic> <properties> <universal_id> <name is null>
//   NEWLINE <i> <value>                                    determine_newline_type on generated words and blocks
// Part 2, strings with the unicharset of eng (fast):
//   NUMSTR  <i> <hex of the string> <result>               Tesseract::acceptable_number_string
// Part 3, the API with lstm_font_attributes = 1 (and 0 for the control runs). A run is: Init (OEM_LSTM_ONLY,
// dotproduct=generic, Devanagari split strategies NO_SPLIT), a page segmentation mode, SetImage, Recognize.
//   RUN     <run> <rc>
//   W       <run> <i> <text> <l,t,r,b> <bold,italic,underlined,monospace,serif,smallcaps> <pointsize> <font_id> <named>
//           <line>                                       WordFontAttributes of every word of a ResultIterator
//   HOCR    <run> <strong> <em> <u>                       the number of the style elements of the hOCR output
//   ALTO    <run> <STYLE values>                         the STYLE attributes of the ALTO output, hex, in order
//   WORDFN  <run> <i> <alphas> <alphanums> <rep chars>   count_alphas, count_alphanums and get_rep_char of every word
//                                                        when the first k characters are rejected, k = 0 .. length
// The runs are
//   <case>/<variant>   for the line images of the tessclass reference (the quality, language and image of the case;
//                      the edge-case images are used only if they are real lines, see UsedImage):
//                      psm7 for every case, and for the first three cases of every (quality, language) also psm13,
//                      psm6, psm7_off (lstm_font_attributes = 0) and, for the first case, the page of three lines
//                      (page: a regular line, a bold line from pixDilateBrick, a sheared and underlined line) and
//                      page_inv (the same inverted), both with PSM 6;
//   photo/<step>       phototest.tif with PSM 6 as the API tests do: the page, then line 3 sheared and line 5 dilated,
//                      then a line below line 3, then the page inverted. The text lines are those of the first run.
//
// Usage: fontstyle-harness <tessdata-root> <cases.tsv> <image-dir> <phototest.tif> <output-file>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <iostream>
#include <map>
#include <memory>
#include <sstream>
#include <string>
#include <utility>
#include <vector>

#include <allheaders.h>

#include <tesseract/baseapi.h>
#include <tesseract/resultiterator.h>

#include "fontinfo.h"
#include "fontstyle.h"
#include "ocrblock.h"
#include "output.h"
#include "pageres.h"
#include "stepblob.h"
#include "tesseractclass.h"
#include "werd.h"

using namespace tesseract;

namespace {

// The angle of the shear of the test lines: atan(0.25) as a float constant, the same in the managed test.
const float kShearAngle = 0.24497867f;

std::string Hex(const std::string &value) {
  static const char *digits = "0123456789abcdef";
  std::string result;
  for (unsigned char byte : value) {
    result += digits[byte >> 4];
    result += digits[byte & 15];
  }
  return result.empty() ? "-" : result;
}

std::string Bits(float value) {
  std::uint32_t bits;
  std::memcpy(&bits, &value, sizeof(bits));
  char text[16];
  std::snprintf(text, sizeof(text), "%08x", bits);
  return text;
}

// The generator of the synthetic input.
struct Rng {
  std::uint32_t state;
  explicit Rng(std::uint32_t seed) : state(seed * 2654435761u + 12345u) {}
  std::uint32_t Next() {
    state ^= state << 13;
    state ^= state >> 17;
    state ^= state << 5;
    return state;
  }
  // A number from lo to hi, both included.
  int Range(int lo, int hi) {
    return lo + static_cast<int>(Next() % static_cast<std::uint32_t>(hi - lo + 1));
  }
};

void SetBit(Pix *pix, int x, int y) {
  if (x >= 0 && y >= 0 && x < static_cast<int>(pixGetWidth(pix)) && y < static_cast<int>(pixGetHeight(pix))) {
    pixSetPixel(pix, x, y, 1);
  }
}

// ---- part 1 ----------------------------------------------------------------------------------------------------

void DumpShapes(std::ostream &out) {
  for (int i = 0; i < 240; ++i) {
    Rng r(1000 + i);
    const int w = r.Range(30, 160);
    const int h = r.Range(10, 70);
    Pix *pix = pixCreate(w, h, 1);
    const int bars = r.Range(0, 6);
    const int sw = r.Range(1, 7);
    const float slant = r.Range(-45, 45) / 100.0f;
    const int gap = r.Range(sw + 3, 30);
    const int x0 = r.Range(5, 20);
    for (int y = 0; y < h; ++y) {
      const int shift = static_cast<int>(std::lround(slant * (h - 1 - y)));
      for (int b = 0; b < bars; ++b) {
        for (int x = 0; x < sw; ++x) {
          SetBit(pix, x0 + b * gap + shift + x, y);
        }
      }
    }
    const int specks = r.Range(0, 3) * 10;
    for (int k = 0; k < specks; ++k) {
      const int x = r.Range(0, w - 1);
      const int y = r.Range(0, h - 1);
      SetBit(pix, x, y);
    }
    TextShape shape;
    shape.slant = 7.0f;
    shape.stroke_width = 9.0f;
    Image image = pix;
    const bool ok = MeasureTextShape(image, &shape);
    out << "SHAPE\t" << i << '\t' << ok << '\t' << Bits(shape.slant) << '\t' << shape.has_slant << '\t'
        << Bits(shape.stroke_width) << '\n';
    pixDestroy(&pix);
  }
}

void DumpWeights(std::ostream &out) {
  for (int i = 0; i < 240; ++i) {
    Rng r(2000 + i);
    std::vector<WordStrokes> words;
    const int num_rows = r.Range(1, 8);
    for (int row = 0; row < num_rows; ++row) {
      const int num_words = r.Range(1, 10);
      const int base_whole = r.Range(8, 30);
      const bool base_half = r.Range(0, 1) != 0;
      const float base_x = base_whole + (base_half ? 0.5f : 0.0f);
      const float base_stroke = r.Range(8, 24) / 4.0f;
      for (int k = 0; k < num_words; ++k) {
        WordStrokes word;
        word.row = row;
        word.x_height = base_x + (r.Range(0, 3) == 0 ? r.Range(-2, 2) : 0);
        word.stroke = base_stroke + (r.Range(0, 5) == 0 ? r.Range(0, 12) / 4.0f : 0.0f);
        word.height = word.x_height * (1.0f + r.Range(0, 12) / 10.0f);
        word.has_lower = r.Range(0, 9) < 7;
        word.capitals_only = !word.has_lower && r.Range(0, 1) != 0;
        word.reliable = r.Range(0, 9) < 8;
        word.italic = r.Range(0, 9) < 2;
        words.push_back(word);
      }
    }
    SetWordWeights(&words);
    out << "WEIGHTS\t" << i << '\t' << words.size() << '\t';
    for (size_t k = 0; k < words.size(); ++k) {
      out << (k == 0 ? "" : ",") << Bits(words[k].weight);
    }
    out << '\n';
  }
}

void DumpUnderlines(std::ostream &out) {
  for (int i = 0; i < 160; ++i) {
    Rng r(3000 + i);
    const int width = r.Range(200, 500);
    const int height = r.Range(60, 120);
    const int x_height_whole = r.Range(10, 24);
    const bool x_height_half = r.Range(0, 1) != 0;
    const float x_height = x_height_whole + (x_height_half ? 0.5f : 0.0f);
    const int rise = r.Range(0, 20);
    const int base = r.Range(35, 50);
    Pix *pix = pixCreate(width, height, 1);
    std::vector<float> baseline(width);
    for (int x = 0; x < width; ++x) {
      baseline[x] = base - static_cast<float>(rise) * x / (width - 1);
    }
    auto row_of = [&](int x) { return static_cast<int>(std::floor(baseline[x] + 0.5f)); };
    std::vector<std::pair<int, int>> words;
    const int num_words = r.Range(1, 5);
    int left = r.Range(10, 30);
    const int stem_height = static_cast<int>(x_height);
    for (int w = 0; w < num_words; ++w) {
      const int right = left + r.Range(20, 90);
      for (int stem = left; stem + 3 <= right + 1; stem += 9) {
        for (int x = stem; x < stem + 3 && x < width; ++x) {
          for (int y = row_of(x) - stem_height; y < row_of(x); ++y) {
            SetBit(pix, x, y);
          }
        }
      }
      words.emplace_back(left, right);
      left = right + r.Range(12, 30);
    }
    const int num_lines = r.Range(0, 3);
    for (int k = 0; k < num_lines; ++k) {
      const int first = words[r.Range(0, num_words - 1)].first;
      const int last = words[r.Range(0, num_words - 1)].second;
      const int extra = r.Range(0, 1) != 0 ? r.Range(0, 40) : 0;
      const int offset = r.Range(-3, 8);
      const int thickness = r.Range(1, 4);
      for (int x = first; x <= last + extra && x < width; ++x) {
        for (int y = row_of(x) + offset; y < row_of(x) + offset + thickness; ++y) {
          SetBit(pix, x, y);
        }
      }
    }
    const int specks = r.Range(0, 2) * 8;
    for (int k = 0; k < specks; ++k) {
      const int x = r.Range(0, width - 1);
      const int y = r.Range(0, height - 1);
      SetBit(pix, x, y);
    }
    Image image = pix;
    const std::vector<bool> flags = FindUnderlinedWords(image, baseline, x_height, words);
    out << "UNDER\t" << i << '\t';
    for (bool flag : flags) {
      out << (flag ? '1' : '0');
    }
    out << '\n';
    pixDestroy(&pix);
  }
}

void DumpNameless(std::ostream &out) {
  for (int bold = 0; bold < 2; ++bold) {
    for (int italic = 0; italic < 2; ++italic) {
      const FontInfo *font = NamelessFont(bold != 0, italic != 0);
      out << "NAMELESS\t" << bold << italic << '\t' << font->properties << '\t' << font->universal_id << '\t'
          << (font->name == nullptr) << '\n';
    }
  }
}

void DumpNewlines(std::ostream &out) {
  for (int i = 0; i < 96; ++i) {
    Rng r(4000 + i);
    const int block_space = r.Range(-5, 20);
    const int block_right = r.Range(100, 300);
    const int block_top = r.Range(50, 120);
    tesseract::BLOCK block("block", true, 0, static_cast<int16_t>(block_space), 0, 0, static_cast<int16_t>(block_right),
                static_cast<int16_t>(block_top));
    tesseract::BLOCK other("other", true, 0, 3, 0, 0, 100, 50);
    C_BLOB_LIST blobs;
    C_BLOB_IT blob_it(&blobs);
    const int left = r.Range(0, 200);
    const int bottom = r.Range(0, 50);
    const int blob_width = r.Range(5, 60);
    const int blob_height = r.Range(5, 30);
    blob_it.add_after_then_move(C_BLOB::FakeBlob(TBOX(left, bottom, left + blob_width, bottom + blob_height)));
    const int blanks = r.Range(0, 3);
    const bool end_of_line = r.Range(0, 3) != 0;
    WERD word(&blobs, static_cast<uint8_t>(blanks), nullptr);
    word.set_flag(W_EOL, end_of_line);
    C_BLOB_LIST next_blobs;
    C_BLOB_IT next_blob_it(&next_blobs);
    const int next_left = r.Range(0, 250);
    const int next_bottom = r.Range(0, 50);
    const int next_width = r.Range(5, 90);
    const int next_height = r.Range(5, 30);
    next_blob_it.add_after_then_move(
        C_BLOB::FakeBlob(TBOX(next_left, next_bottom, next_left + next_width, next_bottom + next_height)));
    const int next_blanks = r.Range(0, 2);
    WERD next_word(&next_blobs, static_cast<uint8_t>(next_blanks), nullptr);
    const int mode = r.Range(0, 3);
    WERD *next_word_ptr = mode == 0 ? nullptr : &next_word;
    tesseract::BLOCK *next_block_ptr = mode == 1 ? nullptr : (mode == 2 ? &other : &block);
    const char value = determine_newline_type(&word, &block, next_word_ptr, next_block_ptr);
    out << "NEWLINE\t" << i << '\t' << static_cast<int>(value) << '\n';
  }
}

// ---- part 2 and 3 ----------------------------------------------------------------------------------------------

struct Case {
  std::string id;
  std::string quality;
  std::string lang;
  std::string image;
};

// Reads the cases (id, quality, language, image file) of the tessclass reference.
bool ReadCases(const std::string &path, std::vector<Case> &cases) {
  std::ifstream in(path);
  if (!in) {
    return false;
  }
  std::string line;
  while (std::getline(in, line)) {
    if (line.empty() || line[0] == '#') {
      continue;
    }
    std::istringstream fields(line);
    Case c;
    if (!std::getline(fields, c.id, '\t') || !std::getline(fields, c.quality, '\t') ||
        !std::getline(fields, c.lang, '\t') || !std::getline(fields, c.image, '\t')) {
      return false;
    }
    if (c.id == "id") {
      continue;
    }
    cases.push_back(c);
  }
  return true;
}

// The edge-case images of the tessclass reference are used only when they are real lines: the tiny, flat and noise
// images have no text, and the layout analysis of PSM 6 and 7 is not what this reference is about.
bool UsedImage(const std::string &image) {
  if (image.compare(0, 5, "edge_") != 0) {
    return true;
  }
  for (const char *name : {"edge_inverted.png", "edge_rgb.png", "edge_1bit.png", "edge_1bit_inverted.png",
                           "edge_wide.png"}) {
    if (image == name) {
      return true;
    }
  }
  return false;
}

// Starts an API for the model.
bool StartApi(TessBaseAPI &api, const std::string &models, const std::string &quality, const std::string &lang,
              bool attributes) {
  const std::string datapath = models + "/tessdata_" + quality;
  std::vector<std::string> vars = {"dotproduct", "ocr_devanagari_split_strategy",
                                   "pageseg_devanagari_split_strategy", "lstm_font_attributes"};
  std::vector<std::string> vals = {"generic", "0", "0", attributes ? "1" : "0"};
  return api.Init(datapath.c_str(), lang.c_str(), OEM_LSTM_ONLY, nullptr, 0, &vars, &vals, false) == 0;
}

// The numbers and strings for acceptable_number_string with the unicharset of the model.
void DumpNumberStrings(std::ostream &out, TessBaseAPI &api) {
  std::vector<std::string> strings = {"$1,234.56", "(12%)", "12%", "12)", "(12", "-", "", "+1", "1.", "50%)", "(%)",
                                      "$", "1-2-3", "1,5", ".5", "12.5%)", "%", "))", "(", "+-1", "a1", "1a"};
  Rng r(5000);
  const std::string alphabet = "0123456789012345678901234567890123456789$.,-+()%a";
  for (int i = 0; i < 300; ++i) {
    std::string s;
    const int length = r.Range(1, 8);
    for (int k = 0; k < length; ++k) {
      s += alphabet[r.Range(0, static_cast<int>(alphabet.size()) - 1)];
    }
    strings.push_back(s);
  }
  // Characters of several bytes: the euro sign and an Arabic-Indic digit.
  strings.push_back("\xe2\x82\xac" "5");
  strings.push_back("5\xe2\x82\xac");
  int index = 0;
  for (const std::string &s : strings) {
    std::string lengths;
    for (size_t k = 0; k < s.size();) {
      const unsigned char c = s[k];
      const size_t n = c < 0x80 ? 1 : (c < 0xe0 ? 2 : (c < 0xf0 ? 3 : 4));
      lengths += static_cast<char>(n);
      k += n;
    }
    const bool ok = api.tesseract_->acceptable_number_string(s.c_str(), lengths.c_str());
    out << "NUMSTR\t" << index++ << '\t' << Hex(s) << '\t' << ok << '\n';
  }
}

// The values that follow the text of the style attribute of the ALTO output, hex, in the order of the output.
std::string AltoStyles(const std::string &alto) {
  std::string result;
  const std::string key = " STYLE=\"";
  for (size_t pos = alto.find(key); pos != std::string::npos; pos = alto.find(key, pos + 1)) {
    const size_t end = alto.find('"', pos + key.size());
    result += (result.empty() ? "" : "|") + alto.substr(pos + key.size(), end - pos - key.size());
  }
  return Hex(result);
}

int Count(const std::string &text, const std::string &part) {
  int count = 0;
  for (size_t pos = text.find(part); pos != std::string::npos; pos = text.find(part, pos + 1)) {
    ++count;
  }
  return count;
}

// Recognizes the image set in the API and dumps the words. line_boxes: the boxes of the text lines of the first run
// (filled by this call if it is empty and not null). function_rows: also dump WORDFN.
void DumpRun(std::ostream &out, const std::string &run, TessBaseAPI &api, std::vector<std::vector<int>> *line_boxes,
             bool function_rows) {
  const int rc = api.Recognize(nullptr);
  out << "RUN\t" << run << '\t' << rc << '\n';
  if (rc != 0) {
    return;
  }
  const bool first = line_boxes != nullptr && line_boxes->empty();
  std::unique_ptr<ResultIterator> it(api.GetIterator());
  if (it != nullptr) {
    int index = 0;
    do {
      std::vector<int> box(4);
      if (first && it->IsAtBeginningOf(RIL_TEXTLINE)) {
        it->BoundingBox(RIL_TEXTLINE, &box[0], &box[1], &box[2], &box[3]);
        line_boxes->push_back(box);
      }
      std::unique_ptr<char[]> text(it->GetUTF8Text(RIL_WORD));
      it->BoundingBox(RIL_WORD, &box[0], &box[1], &box[2], &box[3]);
      int line = -1;
      if (line_boxes != nullptr) {
        const int y = (box[1] + box[3]) / 2;
        for (size_t k = 0; k < line_boxes->size(); ++k) {
          if ((*line_boxes)[k][1] <= y && y <= (*line_boxes)[k][3]) {
            line = static_cast<int>(k);
          }
        }
      }
      bool bold, italic, underlined, monospace, serif, smallcaps;
      int pointsize, font_id;
      const char *name = it->WordFontAttributes(&bold, &italic, &underlined, &monospace, &serif, &smallcaps,
                                                &pointsize, &font_id);
      out << "W\t" << run << '\t' << index++ << '\t' << Hex(text ? text.get() : "") << '\t' << box[0] << ','
          << box[1] << ',' << box[2] << ',' << box[3] << '\t' << bold << ',' << italic << ',' << underlined << ','
          << monospace << ',' << serif << ',' << smallcaps << '\t' << pointsize << '\t' << font_id << '\t'
          << (name != nullptr) << '\t' << line << '\n';
    } while (it->Next(RIL_WORD));
  }
  std::unique_ptr<char[]> hocr(api.GetHOCRText(0));
  const std::string hocr_text = hocr ? hocr.get() : "";
  out << "HOCR\t" << run << '\t' << Count(hocr_text, "<strong>") << '\t' << Count(hocr_text, "<em>") << '\t'
      << Count(hocr_text, "<u>") << '\n';
  std::unique_ptr<char[]> alto(api.GetAltoText(0));
  out << "ALTO\t" << run << '\t' << AltoStyles(alto ? alto.get() : "") << '\n';
  if (function_rows && api.page_res_ != nullptr) {
    PAGE_RES_IT page_res_it(api.page_res_);
    int index = 0;
    for (page_res_it.restart_page(); page_res_it.word() != nullptr; page_res_it.forward()) {
      WERD_RES *word = page_res_it.word();
      if (word->best_choice == nullptr) {
        continue;
      }
      out << "WORDFN\t" << run << '\t' << index++ << '\t' << api.tesseract_->count_alphas(*word->best_choice) << '\t'
          << api.tesseract_->count_alphanums(*word->best_choice) << '\t';
      const unsigned length = word->reject_map.length();
      for (unsigned k = 0; k <= length; ++k) {
        word->reject_map.initialise(length);
        for (unsigned j = 0; j < k && j < length; ++j) {
          word->reject_map[j].setrej_tess_failure();
        }
        out << (k == 0 ? "" : ",") << api.tesseract_->get_rep_char(word);
      }
      out << '\n';
    }
  }
}

// One line of the page: the image of the case as a binary image with a white border.
Pix *LineImage(Pix *pix) {
  Pix *binary = pixConvertTo1(pix, 128);
  Pix *bordered = pixAddBorder(binary, 6, 0);
  pixDestroy(&binary);
  return bordered;
}

// The page of three lines with PSM 6: a regular line, a bold line and a sheared and underlined line.
Pix *ComposePage(const std::vector<Pix *> &pixs) {
  std::vector<Pix *> lines;
  for (size_t i = 0; i < pixs.size(); ++i) {
    Pix *line = LineImage(pixs[i]);
    if (i == 1) {
      Pix *dilated = pixDilateBrick(nullptr, line, 3, 3);
      pixDestroy(&line);
      line = dilated;
    } else if (i == 2) {
      Pix *sheared = pixHShear(nullptr, line, pixGetHeight(line) / 2, kShearAngle, L_BRING_IN_WHITE);
      pixDestroy(&line);
      line = sheared;
      for (int y = pixGetHeight(line) - 4; y < pixGetHeight(line) - 2; ++y) {
        for (int x = 8; x < static_cast<int>(pixGetWidth(line)) - 8; ++x) {
          SetBit(line, x, y);
        }
      }
    }
    lines.push_back(line);
  }
  int width = 0;
  int height = 20;
  for (Pix *line : lines) {
    width = std::max<int>(width, pixGetWidth(line));
    height += pixGetHeight(line) + 30;
  }
  Pix *page = pixCreate(width + 40, height, 1);
  int y = 20;
  for (Pix *line : lines) {
    pixRasterop(page, 10, y, pixGetWidth(line), pixGetHeight(line), PIX_SRC, line, 0, 0);
    y += pixGetHeight(line) + 30;
    pixDestroy(&line);
  }
  return page;
}

void ChangeLine(Pix *pix, const std::vector<int> &box, int kind) {
  const int kPadding = 2;
  const int top = box[1] - kPadding;
  const int height = box[3] - box[1] + 2 * kPadding;
  Box *clip = boxCreate(0, top, pixGetWidth(pix), height);
  Pix *line = pixClipRectangle(pix, clip, nullptr);
  boxDestroy(&clip);
  Pix *changed;
  if (kind == 0) {
    changed = pixHShear(nullptr, line, pixGetHeight(line) / 2, kShearAngle, L_BRING_IN_WHITE);
  } else {
    changed = pixDilateBrick(nullptr, line, 3, 3);
  }
  pixRasterop(pix, 0, top, pixGetWidth(pix), height, PIX_SRC, changed, 0, 0);
  pixDestroy(&changed);
  pixDestroy(&line);
}

bool DumpPhoto(std::ostream &out, const std::string &models, const std::string &photo) {
  Pix *pix = pixRead(photo.c_str());
  if (pix == nullptr) {
    std::cerr << "FAIL: cannot read " << photo << "\n";
    return false;
  }
  TessBaseAPI api;
  if (!StartApi(api, models, "fast", "eng", true)) {
    std::cerr << "FAIL: Init for the phototest run\n";
    return false;
  }
  api.SetPageSegMode(PSM_SINGLE_BLOCK);
  std::vector<std::vector<int>> line_boxes;
  api.SetImage(pix);
  DumpRun(out, "photo/page", api, &line_boxes, true);
  if (line_boxes.size() > 5) {
    ChangeLine(pix, line_boxes[3], 0);
    ChangeLine(pix, line_boxes[5], 1);
    api.SetImage(pix);
    DumpRun(out, "photo/styled", api, &line_boxes, false);
    const std::vector<int> &box = line_boxes[3];
    for (int y = box[3] - 4; y < box[3] - 1; ++y) {
      for (int x = box[0]; x < box[2]; ++x) {
        SetBit(pix, x, y);
      }
    }
    api.SetImage(pix);
    DumpRun(out, "photo/underlined", api, &line_boxes, false);
    pixInvert(pix, pix);
    api.SetImage(pix);
    DumpRun(out, "photo/inverted", api, &line_boxes, false);
  }
  api.End();
  pixDestroy(&pix);
  return true;
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 6) {
    std::cerr << "Usage: fontstyle-harness tessdata-root cases.tsv image-dir phototest.tif output-file\n";
    return 2;
  }
  const std::string models = argv[1];
  const std::string image_dir = argv[3];
  std::vector<Case> cases;
  if (!ReadCases(argv[2], cases) || cases.empty()) {
    std::cerr << "FAIL: cannot read the cases of " << argv[2] << "\n";
    return 1;
  }
  std::ofstream out(argv[5]);
  if (!out) {
    std::cerr << "FAIL: cannot write " << argv[5] << "\n";
    return 1;
  }
  out << "HARNESS\tfontstyle\t1\n";
  out << "VERSION\t" << TessBaseAPI::Version() << "\n";

  DumpShapes(out);
  DumpWeights(out);
  DumpUnderlines(out);
  DumpNameless(out);
  DumpNewlines(out);

  {
    TessBaseAPI api;
    if (!StartApi(api, models, "fast", "eng", false)) {
      std::cerr << "FAIL: Init for the strings\n";
      return 1;
    }
    DumpNumberStrings(out, api);
    api.End();
  }

  std::map<std::string, int> seen_per_model;
  std::map<std::string, std::vector<Pix *>> first_images;
  int runs = 0;
  for (const Case &c : cases) {
    if (!UsedImage(c.image)) {
      continue;
    }
    const std::string model = c.quality + "|" + c.lang;
    const int index = seen_per_model[model]++;
    if (c.quality == "best" && index >= 3) {
      continue;
    }
    Pix *pix = pixRead((image_dir + "/" + c.image).c_str());
    if (pix == nullptr) {
      std::cerr << "FAIL: cannot read " << c.image << "\n";
      return 1;
    }
    struct Variant {
      const char *name;
      int psm;
      bool attributes;
    };
    std::vector<Variant> variants = {{"psm7", PSM_SINGLE_LINE, true}};
    if (index < 3) {
      variants.push_back({"psm13", PSM_RAW_LINE, true});
      variants.push_back({"psm6", PSM_SINGLE_BLOCK, true});
      variants.push_back({"psm7_off", PSM_SINGLE_LINE, false});
    }
    for (const Variant &v : variants) {
      TessBaseAPI api;
      if (!StartApi(api, models, c.quality, c.lang, v.attributes)) {
        std::cerr << "FAIL: Init for " << c.id << "\n";
        return 1;
      }
      api.SetPageSegMode(static_cast<PageSegMode>(v.psm));
      api.SetImage(pix);
      DumpRun(out, c.id + "/" + v.name, api, nullptr, index < 3 && std::strcmp(v.name, "psm7") == 0);
      api.End();
      ++runs;
    }
    if (index < 3 && c.quality == "fast") {
      first_images[c.lang].push_back(pix);
    } else {
      pixDestroy(&pix);
    }
  }
  for (auto &entry : first_images) {
    if (entry.second.size() < 3) {
      continue;
    }
    // The case of the page is named after the language: the three lines are the first three cases of the model.
    for (int inverted = 0; inverted < 2; ++inverted) {
      Pix *page = ComposePage(entry.second);
      if (inverted != 0) {
        pixInvert(page, page);
      }
      TessBaseAPI api;
      if (!StartApi(api, models, "fast", entry.first, true)) {
        std::cerr << "FAIL: Init for the page of " << entry.first << "\n";
        return 1;
      }
      api.SetPageSegMode(PSM_SINGLE_BLOCK);
      api.SetImage(page);
      DumpRun(out, "page/" + entry.first + (inverted != 0 ? "/inv" : "/page"), api, nullptr, false);
      api.End();
      pixDestroy(&page);
      ++runs;
    }
    for (Pix *pix : entry.second) {
      pixDestroy(&pix);
    }
  }
  if (!DumpPhoto(out, models, argv[4])) {
    return 1;
  }
  out << "DONE\t" << runs << "\n";
  out.close();
  if (!out) {
    std::cerr << "FAIL: cannot finish " << argv[5] << "\n";
    return 1;
  }
  std::cout << "Font style references written: " << runs << " runs\n";
  return 0;
}
