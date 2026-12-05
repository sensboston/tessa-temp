// Native reference for M3.14: textord/devanagari_processing (ShiroRekhaSplitter and PixelHistogram) and
// textord/cjkpitch (compute_fixed_pitch_cjk). The harness links the unchanged upstream sources of the
// DISABLED_LEGACY_ENGINE build (tools/reference/340-m314-reference.sh) and calls the real functions. Private
// members are called directly: the build uses -fno-access-control.
//
// Usage: harness <out-dir> [<corpus-dir>]
//   <out-dir>/m314-expected.txt   every result, one record per line (the format is read by the C# test)
//   <out-dir>/cases/<name>.pbm    the Devanagari input images (binary PBM, P4, bit 1 = ink)
// With a corpus directory, devatest.png of the corpus is one more Devanagari case (when the file exists).
//
// Devanagari cases: synthetic word lines (a shiro rekha bar with glyphs hanging from it, matras, dots) and the
// corpus page. Per case: the histograms, the mode height, Split for every strategy with and without the close
// operation (pageseg and ocr paths), and for every connected component GetXheightForCC, GetShiroRekhaYExtents and
// SplitWordShiroRekha with the boxes it returns.
//
// CJK cases: synthetic pages of TO_BLOCKs with TO_ROWs of equal-size blobs (fixed pitch, fragments, leaders,
// proportional rows, mixed). The input blobs are written into the expected file (CJKBLOB lines), so the C# test
// rebuilds the same TO_BLOCK_LIST without its own generator. The output of compute_fixed_pitch_cjk is written
// for every row: the pitch decision, the float attributes by bits, the spacing and the character cells.
//
// Line formats (all integers in decimal; float values as 8 hex digits of their bits; hashes as 16 hex digits):
//   DEV <case> <global-xheight of the case>
//   HIST <case> <V|H> <hash> <length> <max-index> <max-count>
//   MODE <case> <mode-height>
//   SPLIT <case> <strategy> <close> <global-xheight> <P|O> <returned> <hash>
//   CC <case> <index> <x> <y> <w> <h> <xheight>
//   YEXT <case> <index> <top> <bottom> <ylevel>
//   SWS <case> <index> <strategy> <count> [<x> <y> <w> <h>]...
//   CJK <case> <space-size-is-variable> <blocks>
//   CJKBLOCK <case> <block> <xheight> <width> <height> <rows>
//   CJKROW <case> <block> <row> <xheight> <blobs>
//   CJKBLOB <case> <block> <row> <index> <x0> <y0> <x1> <y1> <leader 0|1>
//   CJKOUT <case> <block> <row> <pitch-decision> <fixed_pitch> <kern_size> <pr_nonsp> <body_size>
//          <space_size> <pr_space> <min_space> <max_nonspace> <space_threshold> <used_dm_model>
//          <cells> <x,x,...|->
//   END

#include <sys/stat.h>

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <string>
#include <vector>

#include "allheaders.h"
#include "blobbox.h"
#include "cjkpitch.h"
#include "devanagari_processing.h"
#include "ocrblock.h"
#include "params.h"

using namespace tesseract;

namespace {

const uint64_t kFnvBasis = 14695981039346656037ULL;
const uint64_t kFnvPrime = 1099511628211ULL;

uint64_t FnvAdd(uint64_t h, uint64_t v) {
  h ^= v;
  h *= kFnvPrime;
  return h;
}

std::string Hex16(uint64_t v) {
  char buf[32];
  snprintf(buf, sizeof(buf), "%016llx", static_cast<unsigned long long>(v));
  return buf;
}

std::string Bits(float f) {
  uint32_t u;
  memcpy(&u, &f, sizeof(u));
  char buf[16];
  snprintf(buf, sizeof(buf), "%08x", u);
  return buf;
}

// Hash of every pixel of the image, row by row, bit by bit. A null image has hash 0.
uint64_t HashPix(Pix *pix) {
  if (pix == nullptr) {
    return 0;
  }
  uint64_t h = kFnvBasis;
  int width = pixGetWidth(pix);
  int height = pixGetHeight(pix);
  int wpl = pixGetWpl(pix);
  l_uint32 *data = pixGetData(pix);
  for (int y = 0; y < height; ++y) {
    l_uint32 *line = data + y * wpl;
    for (int x = 0; x < width; ++x) {
      h = FnvAdd(h, static_cast<uint64_t>(GET_DATA_BIT(line, x)));
    }
  }
  return h;
}

// Deterministic generator (a 64-bit linear congruential generator, the high bits are used).
class Rng {
 public:
  explicit Rng(uint64_t seed) : state_(seed * 2654435761ULL + 12345ULL) {}

  uint32_t Next() {
    state_ = state_ * 6364136223846793005ULL + 1442695040888963407ULL;
    return static_cast<uint32_t>(state_ >> 33);
  }

  // A value in [lo, hi].
  int Range(int lo, int hi) {
    return lo + static_cast<int>(Next() % static_cast<uint32_t>(hi - lo + 1));
  }

 private:
  uint64_t state_;
};

// Sets the pixels of the inclusive rectangle to ink, clipped to the image.
void FillRect(Pix *pix, int x0, int y0, int x1, int y1) {
  int width = pixGetWidth(pix);
  int height = pixGetHeight(pix);
  for (int y = std::max(0, y0); y <= std::min(height - 1, y1); ++y) {
    for (int x = std::max(0, x0); x <= std::min(width - 1, x1); ++x) {
      pixSetPixel(pix, x, y, 1);
    }
  }
}

// One line of Devanagari text: a shiro rekha bar of thickness bar, with glyph stems, glyph bodies, matras (not
// touching the bar), and dots, as words separated by gaps. The bar joins the glyphs of a word into one component.
Pix *MakeWordPage(uint64_t seed, int width, int height, int xh, int bar) {
  Rng g(seed);
  Pix *pix = pixCreate(width, height, 1);
  int y = 3 + g.Range(0, 3);
  while (y + xh + bar + 4 < height) {
    int x = 2 + g.Range(0, 4);
    while (x < width - 2 * xh) {
      int word_right = std::min(width - 3, x + g.Range(xh * 2, xh * 6));
      FillRect(pix, x, y, word_right, y + bar - 1);
      int gx = x + 1;
      while (gx < word_right - 2) {
        int gw = g.Range(2, xh / 2 + 3);
        int gh = g.Range(xh / 3 + 1, xh - 2);
        int kind = g.Range(0, 9);
        if (kind < 6) {
          // A glyph body touching the bar.
          FillRect(pix, gx, y + bar, gx + gw - 1, y + bar + gh - 1);
        } else if (kind < 8) {
          // A matra separated from the bar by a gap of two pixels.
          FillRect(pix, gx, y + bar + 2, gx + gw - 1, y + bar + 2 + gh - 1);
        } else {
          // A stem touching the bar.
          FillRect(pix, gx + gw / 2, y + bar, gx + gw / 2 + 1, y + bar + gh);
        }
        gx += gw + g.Range(1, 3);
      }
      if (g.Range(0, 3) == 0) {
        // A small dot below the bar, a component that is too small to be split.
        int dx = x + g.Range(0, word_right - x);
        FillRect(pix, dx, y + bar + 1, dx + 1, y + bar + 2);
      }
      x = word_right + g.Range(6, 12);
    }
    y += xh + bar + g.Range(8, 14);
  }
  return pix;
}

// Writes the image as binary PBM (P4): the bits are packed, the first bit of every byte is the leftmost pixel.
void WritePbm(Pix *pix, const std::string &path) {
  int width = pixGetWidth(pix);
  int height = pixGetHeight(pix);
  int bytes_per_row = (width + 7) / 8;
  std::ofstream out(path, std::ios::binary);
  out << "P4\n" << width << " " << height << "\n";
  std::vector<char> row(bytes_per_row);
  for (int y = 0; y < height; ++y) {
    std::fill(row.begin(), row.end(), 0);
    l_uint32 *line = pixGetData(pix) + y * pixGetWpl(pix);
    for (int x = 0; x < width; ++x) {
      if (GET_DATA_BIT(line, x) != 0) {
        row[x / 8] = static_cast<char>(row[x / 8] | (0x80 >> (x % 8)));
      }
    }
    out.write(row.data(), bytes_per_row);
  }
}

// Devanagari records of one image. The pixel image is an ink-1 image of any size.
void RunDevanagariCase(std::ofstream &out, const std::string &name, Pix *pix, int xh) {
  out << "DEV " << name << " " << xh << "\n";

  // Histograms and the mode height.
  {
    PixelHistogram vertical;
    vertical.ConstructVerticalCountHist(Image(pix));
    int count = 0;
    int best = vertical.GetHistogramMaximum(&count);
    uint64_t h = kFnvBasis;
    for (int i = 0; i < vertical.length(); ++i) {
      h = FnvAdd(h, static_cast<uint64_t>(static_cast<uint32_t>(vertical.hist()[i])));
    }
    out << "HIST " << name << " V " << Hex16(h) << " " << vertical.length() << " " << best << " " << count
        << "\n";
  }
  {
    PixelHistogram horizontal;
    horizontal.ConstructHorizontalCountHist(Image(pix));
    int count = 0;
    int best = horizontal.GetHistogramMaximum(&count);
    uint64_t h = kFnvBasis;
    for (int i = 0; i < horizontal.length(); ++i) {
      h = FnvAdd(h, static_cast<uint64_t>(static_cast<uint32_t>(horizontal.hist()[i])));
    }
    out << "HIST " << name << " H " << Hex16(h) << " " << horizontal.length() << " " << best << " " << count
        << "\n";
  }
  out << "MODE " << name << " " << ShiroRekhaSplitter::GetModeHeight(Image(pix)) << "\n";

  // Split for every strategy, with and without the close operation, for the page segmentation path (P) and the
  // OCR path (O). The global xheight is the xheight of the case or unspecified.
  const ShiroRekhaSplitter::SplitStrategy strategies[3] = {
      ShiroRekhaSplitter::NO_SPLIT, ShiroRekhaSplitter::MINIMAL_SPLIT, ShiroRekhaSplitter::MAXIMAL_SPLIT};
  const int global_values[2] = {ShiroRekhaSplitter::kUnspecifiedXheight, xh};
  for (int s = 0; s < 3; ++s) {
    for (int close = 0; close < 2; ++close) {
      for (int gi = 0; gi < 2; ++gi) {
        int gxh = global_values[gi];
        ShiroRekhaSplitter splitter;
        splitter.set_orig_pix(Image(pix));
        splitter.set_pageseg_split_strategy(strategies[s]);
        splitter.set_ocr_split_strategy(strategies[s]);
        splitter.set_global_xheight(gxh);
        splitter.set_perform_close(close != 0);
        bool returned = splitter.Split(true, nullptr);
        out << "SPLIT " << name << " " << s << " " << close << " " << gxh << " P " << (returned ? 1 : 0) << " "
            << Hex16(HashPix(splitter.splitted_image())) << "\n";
        returned = splitter.Split(false, nullptr);
        out << "SPLIT " << name << " " << s << " " << close << " " << gxh << " O " << (returned ? 1 : 0) << " "
            << Hex16(HashPix(splitter.splitted_image())) << "\n";
      }
    }
  }

  // Per connected component: the xheight of the component, the shiro rekha extents of its clipped image, and the
  // regions of SplitWordShiroRekha for both splitting strategies. The global xheight is the xheight of the case.
  ShiroRekhaSplitter splitter;
  splitter.set_orig_pix(Image(pix));
  splitter.set_global_xheight(xh);
  Pixa *ccs = nullptr;
  Boxa *all = pixConnComp(pix, &ccs, 8);
  boxaDestroy(&all);
  int num_ccs = ccs == nullptr ? 0 : pixaGetCount(ccs);
  for (int i = 0; i < num_ccs; ++i) {
    Box *box = pixaGetBox(ccs, i, L_CLONE);
    l_int32 x = 0;
    l_int32 y = 0;
    l_int32 w = 0;
    l_int32 h = 0;
    boxGetGeometry(box, &x, &y, &w, &h);
    int cc_xheight = splitter.GetXheightForCC(box);
    out << "CC " << name << " " << i << " " << x << " " << y << " " << w << " " << h << " " << cc_xheight << "\n";

    Image word(pixClipRectangle(pix, box, nullptr));
    int top = 0;
    int bottom = 0;
    int ylevel = 0;
    ShiroRekhaSplitter::GetShiroRekhaYExtents(word, &top, &bottom, &ylevel);
    out << "YEXT " << name << " " << i << " " << top << " " << bottom << " " << ylevel << "\n";

    const ShiroRekhaSplitter::SplitStrategy split_strategies[2] = {ShiroRekhaSplitter::MINIMAL_SPLIT,
                                                                   ShiroRekhaSplitter::MAXIMAL_SPLIT};
    for (int s = 0; s < 2; ++s) {
      Boxa *regions = boxaCreate(0);
      splitter.SplitWordShiroRekha(split_strategies[s], word, xh, x, y, regions);
      int count = boxaGetCount(regions);
      out << "SWS " << name << " " << i << " " << (s + 1) << " " << count;
      for (int r = 0; r < count; ++r) {
        Box *region = boxaGetBox(regions, r, L_CLONE);
        l_int32 rx = 0;
        l_int32 ry = 0;
        l_int32 rw = 0;
        l_int32 rh = 0;
        boxGetGeometry(region, &rx, &ry, &rw, &rh);
        out << " " << rx << " " << ry << " " << rw << " " << rh;
        boxDestroy(&region);
      }
      out << "\n";
      boxaDestroy(&regions);
    }
    word.destroy();
    boxDestroy(&box);
  }
  pixaDestroy(&ccs);
}

// The CJK case: the blobs of every row, to be replayed by the C# test.
struct CjkBlob {
  int x0;
  int y0;
  int x1;
  int y1;
  int leader;
};

struct CjkRow {
  int xheight;
  std::vector<CjkBlob> blobs;
};

struct CjkBlock {
  int xheight;
  int width;
  int height;
  std::vector<CjkRow> rows;
};

struct CjkCase {
  std::string name;
  int space_variable;
  std::vector<CjkBlock> blocks;
};

// A row of characters of body size body. mode 0: fixed pitch; 1: every character in two overlapping fragments;
// 2: proportional widths and gaps; 3: fixed pitch with leaders and dots; 4: fixed rows alternate with proportional.
CjkRow MakeCjkRow(Rng &g, int chars, int body, int mode, int y0) {
  CjkRow row;
  row.xheight = body - 4;
  bool proportional = mode == 2;
  int x = 5;
  for (int i = 0; i < chars; ++i) {
    int width = proportional ? g.Range(body / 2, body) : body;
    int gap = proportional ? g.Range(0, body / 3) : 0;
    int jitter = g.Range(-1, 1);
    int cx0 = x + jitter;
    int cx1 = cx0 + width - 1;
    bool fragments = mode == 1 || (mode == 4 && i % 2 == 1);
    if (fragments) {
      int middle = cx0 + width / 2;
      row.blobs.push_back({cx0, y0, middle + 1, y0 + body - 1, 0});
      row.blobs.push_back({middle - 1, y0, cx1, y0 + body - 1, 0});
    } else {
      int leader = (mode == 3 && i % 5 == 4) ? 1 : 0;
      row.blobs.push_back({cx0, y0, cx1, y0 + body - 1, leader});
    }
    if ((mode == 3 || mode == 4) && g.Range(0, 7) == 0) {
      // A dot at the lower right corner of the character cell.
      int q = std::max(2, body / 4);
      row.blobs.push_back({cx1 - q, y0 + body - q, cx1, y0 + body - 1, 0});
    }
    // The next cell starts after this one: a fixed pitch keeps the pitch of body, a proportional row has gaps.
    if (proportional) {
      x = cx1 + 1 + gap;
    } else {
      x = x + body;
    }
  }
  return row;
}

CjkCase MakeCjkCase(const std::string &name, uint64_t seed, int space_variable, int nblocks, int nrows, int chars,
                    int body, int mode) {
  Rng g(seed);
  CjkCase c;
  c.name = name;
  c.space_variable = space_variable;
  for (int b = 0; b < nblocks; ++b) {
    CjkBlock block;
    block.xheight = body - 4;
    block.width = 5 + chars * (body + 3) + 10;
    block.height = nrows * (body + 10) + 10;
    for (int r = 0; r < nrows; ++r) {
      int row_mode = mode == 4 ? (r % 2 == 0 ? 0 : 2) : mode;
      block.rows.push_back(MakeCjkRow(g, chars - (r % 3), body, row_mode, 5 + r * (body + 10)));
    }
    c.blocks.push_back(block);
  }
  return c;
}

void WriteCjkCase(std::ofstream &out, const CjkCase &c) {
  out << "CJK " << c.name << " " << c.space_variable << " " << c.blocks.size() << "\n";
  for (size_t b = 0; b < c.blocks.size(); ++b) {
    const CjkBlock &block = c.blocks[b];
    out << "CJKBLOCK " << c.name << " " << b << " " << block.xheight << " " << block.width << " " << block.height << " "
        << block.rows.size() << "\n";
    for (size_t r = 0; r < block.rows.size(); ++r) {
      const CjkRow &row = block.rows[r];
      out << "CJKROW " << c.name << " " << b << " " << r << " " << row.xheight << " " << row.blobs.size() << "\n";
      for (size_t i = 0; i < row.blobs.size(); ++i) {
        const CjkBlob &blob = row.blobs[i];
        out << "CJKBLOB " << c.name << " " << b << " " << r << " " << i << " " << blob.x0 << " " << blob.y0 << " "
            << blob.x1 << " " << blob.y1 << " " << blob.leader << "\n";
      }
    }
  }
}

// Runs compute_fixed_pitch_cjk on the blocks of the case and writes the attributes of every row.
void RunCjkCase(std::ofstream &out, const CjkCase &c) {
  WriteCjkCase(out, c);
  ParamUtils::SetParam("textord_space_size_is_variable", c.space_variable ? "1" : "0",
                       SET_PARAM_CONSTRAINT_NONE, GlobalParams());
  TO_BLOCK_LIST blocks;
  TO_BLOCK_IT block_it(&blocks);
  int page_width = 0;
  int page_height = 0;
  for (const CjkBlock &cb : c.blocks) {
    page_width = std::max(page_width, cb.width);
    page_height = std::max(page_height, cb.height);
  }
  for (const CjkBlock &cb : c.blocks) {
    BLOCK *block = new BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(cb.width),
                             static_cast<TDimension>(cb.height));
    TO_BLOCK *to_block = new TO_BLOCK(block);
    to_block->xheight = static_cast<float>(cb.xheight);
    TO_ROW_IT row_it(to_block->get_rows());
    for (const CjkRow &cr : cb.rows) {
      TO_ROW *row = new TO_ROW();
      row->xheight = static_cast<float>(cr.xheight);
      BLOBNBOX_IT blob_it(row->blob_list());
      for (const CjkBlob &cbl : cr.blobs) {
        BLOBNBOX *blob = new BLOBNBOX();
        blob->set_bounding_box(TBOX(ICOORD(static_cast<TDimension>(cbl.x0), static_cast<TDimension>(cbl.y0)),
                                    ICOORD(static_cast<TDimension>(cbl.x1), static_cast<TDimension>(cbl.y1))));
        if (cbl.leader != 0) {
          blob->set_flow(BTFT_LEADER);
        }
        blob_it.add_to_end(blob);
      }
      row_it.add_to_end(row);
    }
    block_it.add_to_end(to_block);
  }

  compute_fixed_pitch_cjk(ICOORD(static_cast<TDimension>(page_width), static_cast<TDimension>(page_height)), &blocks);

  TO_BLOCK_IT out_block_it(&blocks);
  int b = 0;
  for (out_block_it.mark_cycle_pt(); !out_block_it.cycled_list(); out_block_it.forward(), ++b) {
    TO_BLOCK *to_block = out_block_it.data();
    TO_ROW_IT row_it(to_block->get_rows());
    int r = 0;
    for (row_it.mark_cycle_pt(); !row_it.cycled_list(); row_it.forward(), ++r) {
      TO_ROW *row = row_it.data();
      std::string cells;
      int count = 0;
      ICOORDELT_IT cell_it(&row->char_cells);
      for (cell_it.mark_cycle_pt(); !cell_it.cycled_list(); cell_it.forward()) {
        if (count > 0) {
          cells += ",";
        }
        cells += std::to_string(cell_it.data()->x());
        ++count;
      }
      if (count == 0) {
        cells = "-";
      }
      out << "CJKOUT " << c.name << " " << b << " " << r << " " << static_cast<int>(row->pitch_decision) << " "
          << Bits(row->fixed_pitch) << " " << Bits(row->kern_size) << " " << Bits(row->pr_nonsp) << " "
          << Bits(row->body_size) << " " << Bits(row->space_size) << " " << Bits(row->pr_space) << " "
          << row->min_space << " " << row->max_nonspace << " " << row->space_threshold << " "
          << (row->used_dm_model ? 1 : 0) << " " << count << " " << cells << "\n";
    }
  }
}

// The corpus page (devatest.png), binarized: a Devanagari case of the page.
bool LoadCorpusPage(const std::string &corpus_dir, Pix **page) {
  std::string path = corpus_dir + "/devatest.png";
  struct stat st;
  if (stat(path.c_str(), &st) != 0) {
    return false;
  }
  Pix *raw = pixRead(path.c_str());
  if (raw == nullptr) {
    return false;
  }
  Pix *gray = pixConvertTo8(raw, 0);
  pixDestroy(&raw);
  *page = pixThresholdToBinary(gray, 128);
  pixDestroy(&gray);
  return *page != nullptr;
}

}  // namespace

int main(int argc, char **argv) {
  if (argc < 2) {
    fprintf(stderr, "usage: %s <out-dir> [<corpus-dir>]\n", argv[0]);
    return 2;
  }
  std::string out_dir = argv[1];
  std::string cases_dir = out_dir + "/cases";
  mkdir(out_dir.c_str(), 0755);
  mkdir(cases_dir.c_str(), 0755);
  std::ofstream out(out_dir + "/m314-expected.txt");
  out << "M314 1\n";

  // Synthetic Devanagari lines: sizes of the x-height and the bar, and sizes of the page.
  struct WordSpec {
    const char *name;
    uint64_t seed;
    int width;
    int height;
    int xh;
    int bar;
  };
  const WordSpec specs[] = {
      {"dev_w1", 11, 240, 80, 10, 2}, {"dev_w2", 12, 300, 100, 14, 3}, {"dev_w3", 13, 360, 110, 18, 4},
      {"dev_w4", 14, 280, 90, 12, 2}, {"dev_w5", 15, 400, 120, 16, 3}, {"dev_w6", 16, 200, 70, 9, 2},
  };
  for (const WordSpec &spec : specs) {
    Pix *pix = MakeWordPage(spec.seed, spec.width, spec.height, spec.xh, spec.bar);
    WritePbm(pix, cases_dir + "/" + spec.name + ".pbm");
    RunDevanagariCase(out, spec.name, pix, spec.xh);
    pixDestroy(&pix);
  }

  if (argc >= 3) {
    Pix *page = nullptr;
    if (LoadCorpusPage(argv[2], &page)) {
      WritePbm(page, cases_dir + "/devatest.pbm");
      RunDevanagariCase(out, "devatest", page, 20);
      pixDestroy(&page);
    }
  }

  // Synthetic CJK pages.
  const CjkCase cjk_cases[] = {
      MakeCjkCase("cjk_fixed", 21, 0, 2, 10, 14, 30, 0),
      MakeCjkCase("cjk_fragments", 22, 0, 1, 12, 12, 24, 1),
      MakeCjkCase("cjk_prop", 23, 0, 1, 10, 16, 28, 2),
      MakeCjkCase("cjk_leaders", 24, 0, 2, 8, 14, 26, 3),
      MakeCjkCase("cjk_mixed", 25, 1, 2, 9, 13, 22, 4),
      MakeCjkCase("cjk_space_variable", 26, 1, 1, 10, 12, 30, 0),
      MakeCjkCase("cjk_one_row", 27, 0, 1, 1, 10, 20, 0),
      MakeCjkCase("cjk_two_rows", 28, 0, 1, 2, 8, 18, 0),
      MakeCjkCase("cjk_short", 29, 0, 1, 4, 3, 16, 2),
  };
  for (const CjkCase &c : cjk_cases) {
    RunCjkCase(out, c);
  }
  out << "END\n";
  return 0;
}
