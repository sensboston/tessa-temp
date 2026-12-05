// Native reference for textord/makerow.cpp: rows, baselines and x-height of a block of blobs.
// Everything is the real upstream code (the real TextordPage, find_components and filter_blobs
// prepare the blocks; make_rows, make_single_row and every stage function of makerow.cpp run on the
// real intermediate data).
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped. Only method 0 is used.
//   OUT_DIR       receives makerow-expected.txt and synthetic/<name>.pnm (the binary synthetic page
//                 images). The managed test reads the same image files, so no image decoder
//                 difference can matter.
//
// The stages that the port does not have yet are redirected with ld --wrap (see build.sh):
//   make_rows, make_single_row   run the real function when g_real is set, else stop the run
//                                (StageReached), so that the state before the stage can be dumped;
//   BaselineDetect (constructor) runs the real one when g_real is set (the real BaselineDetect is
//                                ported, see BaselineDetectDifferentialTests), else stops the run;
//   Textord::make_old_baselines  runs for real (oldbasel.cpp, milestone M3.9; the wrapper passes through);
//   compute_fixed_pitch          always stops the run (topitch.cpp, milestone M3.11), which is where the
//                                real TextordPage goes on after BaselineDetect for the PSMs that make words.
//
// For every image (the synthetic pages first, then the corpus pages) the harness runs:
//   tp_*   the real TextordPage up to make_rows / make_single_row (dump of the blocks as they are
//          before the stage), then the real make_rows or make_single_row on those blocks (dump of the
//          rows, blobs and block fields afterwards); several page segmentation modes and block sets;
//   full_* the real TextordPage with make_rows, BaselineDetect (with make_old_baselines) and the rest of
//          the stages that are ported passed through, up to the stop at compute_fixed_pitch (the PSMs
//          that make a single word run to the end: stage "none");
//   st_*   make_initial_textrows, compute_page_skew and the stages of cleanup_rows_making one by one
//          (fit_parallel_rows, delete_non_dropout_rows, expand_rows, the three assign_blobs_to_rows
//          passes), a dump after each;
//   ex_*   the stages that expand_rows runs before its loop (adjust_row_limits, compute_row_stats,
//          assign_blobs_to_rows pass 4, fit_parallel_rows);
//   nr_*   vigorous_noise_removal after make_rows;
//   bl_*   the baseline and x-height stages BaselineDetect runs (separate_underlines,
//          pre_associate_blobs, Textord::make_spline_rows with textord_old_baselines false,
//          Textord::compute_row_xheight, Textord::compute_block_xheight) after make_rows, with the
//          default parameters and with four other parameter sets, and make_spline_rows with
//          textord_old_baselines true (make_old_baselines runs for real).
// After the images: random synthetic configurations (rows of boxes, blocks of rows, statistics) for
// compute_height_modes, compute_xheight_from_modes, segment_baseline, linear_spline_baseline,
// make_baseline_spline, fill_heights, compute_row_descdrop, correct_row_xheight, mark_repeated_chars,
// most_overlapping_row, find_best_dropout_row, compute_occupation_threshold,
// compute_dropout_distances, compute_page_skew, cleanup_rows_making, compute_block_xheight.
//
// Output: "I <key> <w> <h>" starts an image, then sections. A section is
//   "S <name> <count> <hash>" followed by the lines of the section: all of them when there are at
//   most 40 (or when the environment variable MAKEROW_FULL is set), otherwise the first 12 and the
//   last 4. The hash covers every line. The managed test (tests/Tesseract.Managed.Tests/Textord/
//   MakerowDifferentialTests.cs) repeats every operation and must write the identical lines; the
//   operations are mirrored there: keep both files in step. Floats are written as the hex of their
//   bits (a NaN as "nan"), doubles as the hex of their bits.

#include "blobbox.h"
#include "blkocc.h"
#include "ccstruct.h"
#include "coutln.h"
#include "detlinefit.h"
#include "edgblob.h"
#include "image.h"
#include "makerow.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "params.h"
#include "pdblock.h"
#include "points.h"
#include "polyblk.h"
#include "quadratc.h"
#include "quspline.h"
#include "rect.h"
#include "sortflts.h"
#include "statistc.h"
#include "stepblob.h"
#include "textord.h"
#include "tordmain.h"
#include "tovars.h"

#include <allheaders.h>

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <sstream>
#include <string>
#include <unordered_map>
#include <vector>

using namespace tesseract;
namespace fs = std::filesystem;

namespace {
struct StageReached {
  const char *stage;
};
bool g_real = false;
} // namespace

extern "C" {
float __real__ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE(tesseract::ICOORD,
                                                                      tesseract::TO_BLOCK_LIST *);
float __real__ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE(
    bool, tesseract::TO_BLOCK *, tesseract::TO_BLOCK_LIST *);

float __wrap__ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE(tesseract::ICOORD page_tr,
                                                                      tesseract::TO_BLOCK_LIST *blocks) {
  if (g_real) {
    return __real__ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE(page_tr, blocks);
  }
  throw StageReached{"make_rows"};
}
float __wrap__ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE(
    bool allow, tesseract::TO_BLOCK *block, tesseract::TO_BLOCK_LIST *blocks) {
  if (g_real) {
    return __real__ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE(allow, block,
                                                                                    blocks);
  }
  throw StageReached{"make_single_row"};
}
void __real__ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE(
    void *, int, const tesseract::FCOORD *, tesseract::TO_BLOCK_LIST *);

void __wrap__ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE(
    void *self, int debug, const tesseract::FCOORD *skew, tesseract::TO_BLOCK_LIST *blocks) {
  if (g_real) {
    __real__ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE(self, debug, skew, blocks);
    return;
  }
  throw StageReached{"BaselineDetect"};
}
void __wrap__ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb(tesseract::ICOORD,
                                                                                 tesseract::TO_BLOCK_LIST *,
                                                                                 float, bool) {
  throw StageReached{"compute_fixed_pitch"};
}
void __real__ZN9tesseract7Textord18make_old_baselinesEPNS_8TO_BLOCKEf(tesseract::Textord *,
                                                                      tesseract::TO_BLOCK *, float);
void __wrap__ZN9tesseract7Textord18make_old_baselinesEPNS_8TO_BLOCKEf(tesseract::Textord *tx,
                                                                      tesseract::TO_BLOCK *block,
                                                                      float gradient) {
  __real__ZN9tesseract7Textord18make_old_baselinesEPNS_8TO_BLOCKEf(tx, block, gradient);
}
}

namespace {

constexpr uint64_t kBasis = UINT64_C(14695981039346656037);

bool g_full = false;

struct Rng {
  uint64_t state;
  uint32_t next() {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(state >> 33);
  }
  int ri(int n) {
    return static_cast<int>(next() % static_cast<uint32_t>(n));
  }
  int range(int lo, int hi) {
    return lo + ri(hi - lo + 1);
  }
};

void mix(uint64_t &h, int64_t v) {
  h ^= static_cast<uint64_t>(v);
  h *= UINT64_C(1099511628211);
}

uint32_t fbits(float f) {
  uint32_t v;
  std::memcpy(&v, &f, 4);
  return v;
}

uint64_t dbits(double d) {
  uint64_t v;
  std::memcpy(&v, &d, 8);
  return v;
}

std::string hex64(uint64_t v) {
  char buf[24];
  snprintf(buf, sizeof(buf), "%016llx", static_cast<unsigned long long>(v));
  return buf;
}

std::string hex32(uint32_t v) {
  char buf[16];
  snprintf(buf, sizeof(buf), "%08x", v);
  return buf;
}

std::string N(long long v) {
  return std::to_string(v);
}

std::string B(bool v) {
  return v ? "1" : "0";
}

// A float as the hex of its bits; the bits of a NaN depend on the platform, so it is just "nan".
std::string F(float f) {
  if (std::isnan(f)) {
    return "nan";
  }
  return hex32(fbits(f));
}

std::string D(double d) {
  if (std::isnan(d)) {
    return "nan";
  }
  return hex64(dbits(d));
}

typedef std::vector<std::string> Lines;

uint64_t hash_lines(const Lines &lines) {
  uint64_t h = kBasis;
  for (const std::string &s : lines) {
    for (unsigned char c : s) {
      mix(h, c);
    }
    mix(h, 10);
  }
  return h;
}

// A section: header with the count and the hash, then the lines (all, or the first 12 and last 4).
void emit(std::ostream &out, const std::string &name, const Lines &lines) {
  out << "S " << name << ' ' << lines.size() << ' ' << hex64(hash_lines(lines)) << '\n';
  if (g_full || lines.size() <= 40) {
    for (const std::string &s : lines) {
      out << s << '\n';
    }
  } else {
    for (size_t i = 0; i < 12; ++i) {
      out << lines[i] << '\n';
    }
    for (size_t i = lines.size() - 4; i < lines.size(); ++i) {
      out << lines[i] << '\n';
    }
  }
}

std::string box_text(const TBOX &b) {
  return N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());
}

TBOX mk_box(int l, int b, int r, int t) {
  return TBOX(static_cast<TDimension>(l), static_cast<TDimension>(b), static_cast<TDimension>(r),
              static_cast<TDimension>(t));
}

// ---- blobs ------------------------------------------------------------------------------------

void outline_tree_hash(C_OUTLINE *o, uint64_t &h) {
  mix(h, o->pathlength());
  mix(h, o->start_pos().x());
  mix(h, o->start_pos().y());
  TBOX b = o->bounding_box();
  mix(h, b.left());
  mix(h, b.bottom());
  mix(h, b.right());
  mix(h, b.top());
  mix(h, o->flag(COUT_INVERSE) ? 1 : 0);
  for (int i = 0; i < o->pathlength(); ++i) {
    mix(h, o->chain_code(i));
  }
  int children = 0;
  C_OUTLINE_IT it(o->child());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    ++children;
  }
  mix(h, children);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    outline_tree_hash(it.data(), h);
  }
}

uint64_t blob_hash(C_BLOB *blob) {
  uint64_t h = kBasis;
  C_OUTLINE_IT it(blob->out_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    outline_tree_hash(it.data(), h);
  }
  return h;
}

// The signature of a blob in a row: the box and the flags that makerow changes.
std::string blob_sig(BLOBNBOX *b) {
  return box_text(b->bounding_box()) + " " + B(b->joined_to_prev()) + " " + N(b->repeated_set()) +
         " " + N(static_cast<int>(b->flow())) + " " + B(b->owns_cblob_) + " " +
         (b->cblob() != nullptr ? hex64(blob_hash(b->cblob())) : std::string("-"));
}

std::vector<BLOBNBOX *> list_to_vector(BLOBNBOX_LIST *list) {
  std::vector<BLOBNBOX *> v;
  BLOBNBOX_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    v.push_back(it.data());
  }
  return v;
}

std::string blobs_text(BLOBNBOX_LIST *list) {
  Lines l;
  for (BLOBNBOX *b : list_to_vector(list)) {
    l.push_back(blob_sig(b));
  }
  return N(static_cast<long long>(l.size())) + ":" + hex64(hash_lines(l));
}

std::string spline_text(const QSPLINE &q) {
  std::ostringstream s;
  s << q.segments;
  for (int i = 0; q.segments > 0 && i <= q.segments; ++i) {
    s << (i == 0 ? ":" : ",") << q.xcoords[i];
  }
  for (int i = 0; i < q.segments; ++i) {
    s << ' ' << D(q.quadratics[i].a) << ',' << F(q.quadratics[i].b) << ',' << F(q.quadratics[i].c);
  }
  return s.str();
}

std::string stats_text(STATS &s, int lo, int hi) {
  uint64_t h = kBasis;
  for (int v = lo; v <= hi; ++v) {
    mix(h, s.pile_count(v));
  }
  return N(s.get_total()) + " " + hex64(h) + " " + N(s.mode());
}

// ---- dumps of rows and blocks ---------------------------------------------------------------------

std::string row_line(TO_ROW *r) {
  std::ostringstream s;
  std::vector<BLOBNBOX *> v = list_to_vector(r->blob_list());
  s << "TR " << blobs_text(r->blob_list()) << ' ' << B(r->merged) << B(r->all_caps)
    << B(r->used_dm_model) << ' ' << F(r->spacing) << ' ' << F(r->xheight) << ' '
    << r->xheight_evidence << ' ' << F(r->ascrise) << ' ' << F(r->descdrop) << ' ' << F(r->body_size)
    << ' ' << F(r->max_y()) << ' ' << F(r->min_y()) << ' ' << F(r->initial_min_y()) << ' '
    << F(r->line_m()) << ' ' << F(r->line_c()) << ' ' << F(r->line_error()) << ' '
    << F(r->parallel_c()) << ' ' << F(r->parallel_error()) << ' ' << F(r->believability()) << ' '
    << F(r->intercept()) << ' ' << r->num_repeated_sets() << ' ' << B(r->rep_chars_marked())
    << " bl " << spline_text(r->baseline);
  if (v.size() <= 6) {
    s << " b";
    for (BLOBNBOX *b : v) {
      s << ' ' << box_text(b->bounding_box());
    }
  }
  return s.str();
}

// The block: its fields, the sizes and hashes of its lists, then every row.
Lines block_lines(TO_BLOCK *t) {
  Lines l;
  std::ostringstream s;
  int key = -1;
  {
    TO_ROW_IT it(t->get_rows());
    int i = 0;
    for (it.mark_cycle_pt(); !it.cycled_list(); it.forward(), ++i) {
      if (it.data() == t->key_row) {
        key = i;
      }
    }
  }
  s << "TB " << F(t->line_spacing) << ' ' << F(t->line_size) << ' ' << F(t->max_blob_size) << ' '
    << F(t->baseline_offset) << ' ' << F(t->xheight) << " key " << key << " rows "
    << t->get_rows()->length() << " blobs " << blobs_text(&t->blobs) << " ul "
    << blobs_text(&t->underlines) << " nz " << blobs_text(&t->noise_blobs) << " sm "
    << blobs_text(&t->small_blobs) << " lg " << blobs_text(&t->large_blobs);
  if (t->block != nullptr) {
    s << " blk " << box_text(t->block->pdblk.bounding_box());
  }
  l.push_back(s.str());
  TO_ROW_IT it(t->get_rows());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    l.push_back(row_line(it.data()));
  }
  return l;
}

void emit_block(std::ostream &out, const std::string &name, TO_BLOCK *t) {
  emit(out, name, block_lines(t));
}

void emit_state(std::ostream &out, const std::string &name, TO_BLOCK_LIST *tbs) {
  int idx = 0;
  TO_BLOCK_IT it(tbs);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward(), ++idx) {
    emit_block(out, name + ":b" + N(idx), it.data());
  }
}

// ---- grey and threshold images ----------------------------------------------------------------

// A grey image of the same size as the page: 30 for black, 220 for white, plus a position pattern.
Pix *make_grey(Pix *bin) {
  int w = pixGetWidth(bin);
  int h = pixGetHeight(bin);
  Pix *grey = pixCreate(w, h, 8);
  for (int y = 0; y < h; ++y) {
    for (int x = 0; x < w; ++x) {
      l_uint32 bit;
      pixGetPixel(bin, x, y, &bit);
      int v = bit != 0 ? 30 : 220;
      v += ((x * 7 + y * 13 + (x ^ y) * 3) % 31) - 15;
      pixSetPixel(grey, x, y, static_cast<l_uint32>(v));
    }
  }
  return grey;
}

// Threshold image: half the size of the page (rounded up) when scale is 2, else the same size.
Pix *make_thresholds(int w, int h, int scale) {
  int tw = (w + scale - 1) / scale;
  int th = (h + scale - 1) / scale;
  Pix *thr = pixCreate(tw, th, 8);
  for (int y = 0; y < th; ++y) {
    for (int x = 0; x < tw; ++x) {
      pixSetPixel(thr, x, y, static_cast<l_uint32>(100 + (x * 5 + y * 11) % 90));
    }
  }
  return thr;
}

// The edge strengths, directions and sub-pixel positions that ComputeEdgeOffsets stored in the outlines.
void offsets_hash(C_OUTLINE_LIST *list, uint64_t &h) {
  C_OUTLINE_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    C_OUTLINE *o = it.data();
    ICOORD pos = o->start_pos();
    for (int s = 0; s < o->pathlength(); ++s) {
      mix(h, o->edge_strength_at_index(s));
      mix(h, o->direction_at_index(s));
      FCOORD f = o->sub_pixel_pos_at_index(pos, s);
      mix(h, fbits(f.x()));
      mix(h, fbits(f.y()));
      pos += o->step(s);
    }
    offsets_hash(o->child(), h);
  }
}

void offsets_of_list(BLOBNBOX_LIST *list, uint64_t &h) {
  for (BLOBNBOX *b : list_to_vector(list)) {
    if (b->cblob() != nullptr) {
      offsets_hash(b->cblob()->out_list(), h);
    }
  }
}

// ---- synthetic page images ----------------------------------------------------------------------

Pix *blank(int w, int h) {
  return pixCreate(w, h, 1);
}

void fill_rect(Pix *p, int x0, int y0, int x1, int y1, bool value) {
  int w = pixGetWidth(p);
  int h = pixGetHeight(p);
  for (int y = std::max(y0, 0); y < std::min(y1, h); ++y) {
    for (int x = std::max(x0, 0); x < std::min(x1, w); ++x) {
      pixSetPixel(p, x, y, value ? 1 : 0);
    }
  }
}

// A text-like page: rows of glyph-like shapes (solid, rings, rings with a dot, notched shapes, wide
// bars), a few touching glyphs and small noise dots. The rows are tilted by slope/1000 pixels per
// pixel; with big_gap the rows are far apart and of two sizes.
Pix *make_page(int w, int h, uint64_t seed, int slope, bool two_sizes) {
  Pix *p = blank(w, h);
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x1234567)};
  g.next();
  g.next();
  int row_h = g.range(14, 26);
  int rowno = 0;
  for (int y = 8; y + row_h + 6 < h; y += row_h + g.range(6, 12), ++rowno) {
    int x = g.range(4, 16);
    int rh = row_h;
    if (two_sizes && rowno % 2 == 1) {
      rh = row_h / 2 + 4;
    }
    while (x + 20 < w) {
      int gw = g.range(5, 14);
      int gh = g.range(rh / 2, rh);
      int ys = y + x * slope / 1000;
      int y0 = ys + (rh - gh);
      int kind = g.ri(7);
      if (kind == 0) {
        fill_rect(p, x, y0, x + gw, y0 + gh, true);
      } else if (kind == 1 && gw > 4 && gh > 4) {
        fill_rect(p, x, y0, x + gw, y0 + gh, true);
        fill_rect(p, x + 2, y0 + 2, x + gw - 2, y0 + gh - 2, false);
      } else if (kind == 2 && gw > 8 && gh > 8) {
        fill_rect(p, x, y0, x + gw, y0 + gh, true);
        fill_rect(p, x + 2, y0 + 2, x + gw - 2, y0 + gh - 2, false);
        fill_rect(p, x + gw / 2 - 1, y0 + gh / 2 - 1, x + gw / 2 + 1, y0 + gh / 2 + 1, true);
      } else if (kind == 3) {
        fill_rect(p, x, y0, x + gw, y0 + gh, true);
        fill_rect(p, x + gw / 2, y0 + gh / 3, x + gw, y0 + 2 * gh / 3, false);
      } else if (kind == 4) {
        fill_rect(p, x, y0, x + 2, y0 + gh, true);
        fill_rect(p, x, y0 + gh - 2, x + gw, y0 + gh, true);
      } else if (kind == 5) {
        // A long bar: an underline-like blob.
        int len = g.range(40, 90);
        fill_rect(p, x, y0 + gh - 2, x + len, y0 + gh, true);
        gw = len;
      } else {
        fill_rect(p, x, y0 + gh / 2, x + gw, y0 + gh / 2 + 2, true);
        fill_rect(p, x + gw / 2, y0, x + gw / 2 + 2, y0 + gh, true);
      }
      if (g.ri(9) == 0) {
        int dx = g.range(0, 3);
        int dy = g.range(0, 3);
        int dw = 1 + g.ri(2);
        fill_rect(p, x + gw + dx, y0 - 4 - dy, x + gw + dx + dw, y0 - 3 - dy, true);
      }
      x += gw + (g.ri(7) == 0 ? g.range(8, 16) : g.range(1, 4));
    }
  }
  return p;
}

// A solid rectangle with a few holes: one blob with children.
Pix *make_one_page() {
  Pix *p = blank(160, 90);
  fill_rect(p, 20, 20, 140, 70, true);
  for (int i = 0; i < 5; ++i) {
    fill_rect(p, 28 + i * 22, 30, 40 + i * 22, 58, false);
  }
  return p;
}

struct Synthetic {
  std::string name;
  Pix *bin;
};

std::vector<Synthetic> make_synthetic() {
  std::vector<Synthetic> v;
  v.push_back({"page_blank", blank(100, 60)});
  v.push_back({"page_one", make_one_page()});
  v.push_back({"page_small", make_page(120, 90, 21, 0, false)});
  v.push_back({"page_mid", make_page(300, 220, 22, 0, false)});
  v.push_back({"page_wide", make_page(640, 160, 23, 0, false)});
  v.push_back({"page_skew_up", make_page(420, 260, 24, 30, false)});
  v.push_back({"page_skew_down", make_page(420, 260, 25, -22, false)});
  v.push_back({"page_sizes", make_page(360, 300, 26, 0, true)});
  v.push_back({"page_large", make_page(900, 700, 27, 6, false)});
  return v;
}

// ---- parameters ---------------------------------------------------------------------------------

struct Setting {
  const char *name;
  const char *value;
  const char *def;
};

// Sets (or restores the defaults of) parameters by name: global ones live in GlobalParams(), the
// members in the params of the CCStruct.
void apply_settings(CCStruct &cc, const std::vector<Setting> &settings, bool set) {
  for (const Setting &s : settings) {
    if (!ParamUtils::SetParam(s.name, set ? s.value : s.def, SET_PARAM_CONSTRAINT_NONE, cc.params())) {
      std::cerr << "cannot set parameter " << s.name << '\n';
      std::exit(2);
    }
  }
}

const std::vector<Setting> kNoSettings;
const std::vector<Setting> kNoOldBaselines = {{"textord_old_baselines", "0", "1"}};
const std::vector<Setting> kVar1 = {{"textord_old_baselines", "0", "1"},
                                    {"textord_straight_baselines", "1", "0"},
                                    {"textord_lms_line_trials", "3", "12"}};
const std::vector<Setting> kVar2 = {{"textord_old_baselines", "0", "1"},
                                    {"textord_parallel_baselines", "0", "1"},
                                    {"textord_spline_medianwin", "4", "6"},
                                    {"textord_spline_minblobs", "4", "8"},
                                    {"textord_spline_shift_fraction", "0.004", "0.02"}};
const std::vector<Setting> kVar3 = {{"textord_old_baselines", "0", "1"},
                                    {"textord_fix_xheight_bug", "0", "1"},
                                    {"textord_new_initial_xheight", "0", "1"},
                                    {"textord_biased_skewcalc", "0", "1"},
                                    {"textord_interpolating_skew", "0", "1"},
                                    {"textord_single_height_mode", "1", "0"}};
const std::vector<Setting> kVar4 = {{"textord_old_baselines", "0", "1"},
                                    {"textord_min_xheight", "6", "10"},
                                    {"textord_minxh", "0.2", "0.25"},
                                    {"textord_xheight_mode_fraction", "0.3", "0.4"},
                                    {"textord_ascheight_mode_fraction", "0.05", "0.08"},
                                    {"textord_skew_ile", "0.3", "0.5"},
                                    {"textord_linespace_iqrlimit", "0.5", "0.2"},
                                    {"textord_excess_blobsize", "1.5", "1.3"},
                                    {"textord_underline_width", "1.2", "2"},
                                    {"textord_chop_width", "1", "1.5"},
                                    {"textord_max_blob_overlaps", "2", "4"},
                                    {"textord_occupancy_threshold", "0.3", "0.4"},
                                    {"textord_overlap_x", "0.3", "0.375"},
                                    {"textord_expansion_factor", "1.2", "1"},
                                    {"textord_skew_lag", "0.05", "0.02"},
                                    {"textord_skewsmooth_offset", "3", "4"},
                                    {"textord_skewsmooth_offset2", "2", "1"},
                                    {"textord_fix_makerow_bug", "0", "1"}};

// ---- the image of a scenario ----------------------------------------------------------------------

struct Pages {
  Pix *bin;
  Image img;
  int w;
  int h;
  Pix *grey;
  Pix *thr_half;
  Pix *thr_same;
};

tesseract::BLOCK *full_block(int w, int h) {
  return new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
}

// The kind of block set: 0 one block over the page, 3 two blocks side by side, 5 a text block, an
// image block and a block without a polygon.
void fill_blocks(tesseract::BLOCK_LIST *blocks, int kind, int w, int h) {
  BLOCK_IT it(blocks);
  if (kind == 3) {
    it.add_to_end(new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w / 2),
                                       static_cast<TDimension>(h)));
    it.add_to_end(new tesseract::BLOCK("", true, 0, 0, static_cast<TDimension>(w / 2), 0,
                                       static_cast<TDimension>(w), static_cast<TDimension>(h)));
    return;
  }
  if (kind == 5) {
    tesseract::BLOCK *a = new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w / 3),
                                               static_cast<TDimension>(h));
    a->pdblk.set_poly_block(new POLY_BLOCK(mk_box(0, 0, w / 3, h), PT_FLOWING_TEXT));
    tesseract::BLOCK *b = new tesseract::BLOCK("", true, 0, 0, static_cast<TDimension>(w / 3), 0,
                                               static_cast<TDimension>(2 * w / 3),
                                               static_cast<TDimension>(h));
    b->pdblk.set_poly_block(new POLY_BLOCK(mk_box(w / 3, 0, 2 * w / 3, h), PT_FLOWING_IMAGE));
    tesseract::BLOCK *c = new tesseract::BLOCK("", true, 0, 0, static_cast<TDimension>(2 * w / 3), 0,
                                               static_cast<TDimension>(w), static_cast<TDimension>(h));
    it.add_to_end(a);
    it.add_to_end(b);
    it.add_to_end(c);
    return;
  }
  it.add_to_end(full_block(w, h));
}

// The engine of a scenario and the blocks up to the first stage of makerow.
struct Prep {
  CCStruct cc;
  Textord tx;
  tesseract::BLOCK_LIST blocks;
  TO_BLOCK_LIST tbs;
  BLOBNBOX_LIST dia;
  std::string stage = "none";
  float gradient = -7.0f;
  int w = 0;
  int h = 0;
  Prep() : tx(&cc) {}
};

// The real TextordPage with the stages of makerow either stopping the run (pass_real false) or
// running (pass_real true, the run stops at compute_fixed_pitch). A prefilled set of blocks (kind not 0
// and not 1) runs find_components first, like the auto page segmentation does before.
Prep *prepare(const Pages &pg, int kind, PageSegMode psm, bool pass_real, bool use_grey = false,
              bool half = false) {
  Prep *p = new Prep;
  p->w = pg.w;
  p->h = pg.h;
  fill_blocks(&p->blocks, kind, pg.w, pg.h);
  if (kind != 0) {
    p->tx.find_components(pg.img, &p->blocks, &p->tbs);
  }
  Image grey(use_grey ? pg.grey : nullptr);
  Image thr(use_grey ? (half ? pg.thr_half : pg.thr_same) : nullptr);
  g_real = pass_real;
  try {
    p->tx.TextordPage(psm, FCOORD(1.0f, 0.0f), pg.w, pg.h, pg.img, thr, grey, false, &p->dia,
                      &p->blocks, &p->tbs, &p->gradient);
  } catch (const StageReached &s) {
    p->stage = s.stage;
  }
  g_real = false;
  return p;
}

ICOORD page_tr_of(const Prep *p) {
  return ICOORD(static_cast<TDimension>(p->w), static_cast<TDimension>(p->h));
}

void emit_prep(std::ostream &out, const std::string &name, Prep *p) {
  emit(out, name, Lines{std::string("stage ") + p->stage + " " + F(p->gradient)});
  emit_state(out, name, &p->tbs);
}

// ---- scenarios on a page ---------------------------------------------------------------------------

// The state before make_rows / make_single_row, then the real stage.
void run_tp(std::ostream &out, const std::string &name, const Pages &pg, int kind, PageSegMode psm,
            const std::vector<Setting> &settings) {
  Prep *p = prepare(pg, kind, psm, false);
  apply_settings(p->cc, settings, true);
  emit_prep(out, name + ":prep", p);
  float g;
  if (p->stage == "make_single_row") {
    TO_BLOCK_IT it(&p->tbs);
    g = __real__ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE(
        psm != PSM_RAW_LINE, it.data(), &p->tbs);
  } else {
    g = __real__ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE(page_tr_of(p), &p->tbs);
  }
  emit(out, name + ":g", Lines{F(g)});
  emit_state(out, name, &p->tbs);
  apply_settings(p->cc, settings, false);
  delete p;
}

// The real TextordPage with the stages of makerow passed through; with grey and threshold images the
// edge offsets of all the blobs are compared too.
void run_full(std::ostream &out, const std::string &name, const Pages &pg, int kind, PageSegMode psm,
              bool use_grey = false, bool half = false) {
  Prep *p = prepare(pg, kind, psm, true, use_grey, half);
  emit_prep(out, name, p);
  if (use_grey) {
    uint64_t h = kBasis;
    TO_BLOCK_IT it(&p->tbs);
    for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
      TO_BLOCK *t = it.data();
      offsets_of_list(&t->blobs, h);
      offsets_of_list(&t->noise_blobs, h);
      offsets_of_list(&t->small_blobs, h);
      offsets_of_list(&t->large_blobs, h);
      offsets_of_list(&t->underlines, h);
      TO_ROW_IT rit(t->get_rows());
      for (rit.mark_cycle_pt(); !rit.cycled_list(); rit.forward()) {
        offsets_of_list(rit.data()->blob_list(), h);
      }
    }
    emit(out, name + ":offsets", Lines{hex64(h)});
  }
  delete p;
}

void stage_dump(std::ostream &out, const std::string &name, TO_BLOCK *t) {
  emit_block(out, name, t);
}

// make_initial_textrows, compute_page_skew and the stages of cleanup_rows_making one by one.
void run_staged(std::ostream &out, const std::string &name, const Pages &pg, int kind) {
  Prep *p = prepare(pg, kind, kind == 0 ? PSM_SINGLE_BLOCK : PSM_AUTO, false);
  ICOORD page_tr = page_tr_of(p);
  FCOORD rotation(1.0f, 0.0f);
  TO_BLOCK_IT block_it(&p->tbs);
  for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward()) {
    make_initial_textrows(page_tr, block_it.data(), rotation, true);
  }
  emit_state(out, name + ":init", &p->tbs);
  float port_m;
  float port_err;
  compute_page_skew(&p->tbs, port_m, port_err);
  emit(out, name + ":skew", Lines{F(port_m) + " " + F(port_err)});
  int idx = 0;
  for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward(), ++idx) {
    TO_BLOCK *block = block_it.data();
    std::string base = name + ":b" + N(idx);
    int32_t edge = block->block->pdblk.bounding_box().left();
    fit_parallel_rows(block, port_m, rotation, edge, false);
    stage_dump(out, base + ":fpr", block);
    delete_non_dropout_rows(block, port_m, rotation, edge, false);
    stage_dump(out, base + ":dnd", block);
    expand_rows(page_tr, block, port_m, rotation, edge, true);
    stage_dump(out, base + ":exp", block);
    BLOBNBOX_IT blob_it(&block->blobs);
    TO_ROW_IT row_it(block->get_rows());
    for (row_it.mark_cycle_pt(); !row_it.cycled_list(); row_it.forward()) {
      blob_it.add_list_after(row_it.data()->blob_list());
    }
    assign_blobs_to_rows(block, &port_m, 1, false, false, false);
    stage_dump(out, base + ":as1", block);
    blob_it.set_to_list(&block->blobs);
    blob_it.add_list_after(&block->large_blobs);
    assign_blobs_to_rows(block, &port_m, 2, true, true, false);
    stage_dump(out, base + ":as2", block);
    blob_it.set_to_list(&block->blobs);
    blob_it.add_list_after(&block->noise_blobs);
    blob_it.add_list_after(&block->small_blobs);
    assign_blobs_to_rows(block, &port_m, 3, false, false, false);
    stage_dump(out, base + ":as3", block);
  }
  delete p;
}

// The stages that expand_rows runs before its loop.
void run_expand_stages(std::ostream &out, const std::string &name, const Pages &pg) {
  Prep *p = prepare(pg, 0, PSM_SINGLE_BLOCK, false);
  ICOORD page_tr = page_tr_of(p);
  FCOORD rotation(1.0f, 0.0f);
  TO_BLOCK_IT block_it(&p->tbs);
  for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward()) {
    make_initial_textrows(page_tr, block_it.data(), rotation, true);
  }
  float port_m;
  float port_err;
  compute_page_skew(&p->tbs, port_m, port_err);
  int idx = 0;
  for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward(), ++idx) {
    TO_BLOCK *block = block_it.data();
    std::string base = name + ":b" + N(idx);
    int32_t edge = block->block->pdblk.bounding_box().left();
    fit_parallel_rows(block, port_m, rotation, edge, false);
    delete_non_dropout_rows(block, port_m, rotation, edge, false);
    adjust_row_limits(block);
    stage_dump(out, base + ":adj", block);
    if (!block->get_rows()->empty()) {
      compute_row_stats(block, true);
      stage_dump(out, base + ":crs", block);
    }
    assign_blobs_to_rows(block, &port_m, 4, true, false, false);
    stage_dump(out, base + ":as4", block);
    if (!block->get_rows()->empty()) {
      fit_parallel_rows(block, port_m, rotation, edge, false);
      stage_dump(out, base + ":fpr", block);
    }
  }
  delete p;
}

// vigorous_noise_removal on the rows that make_rows made. The blobs it deletes are still in the
// list of the block they came from, so the engine is not deleted.
void run_noise(std::ostream &out, const std::string &name, const Pages &pg) {
  Prep *p = prepare(pg, 0, PSM_SINGLE_BLOCK, false);
  __real__ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE(page_tr_of(p), &p->tbs);
  TO_BLOCK_IT block_it(&p->tbs);
  int idx = 0;
  for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward(), ++idx) {
    vigorous_noise_removal(block_it.data());
    emit_block(out, name + ":b" + N(idx), block_it.data());
  }
}

// What BaselineDetect does to the rows of a block after make_rows. mode 0: the splines
// (textord_old_baselines is set by the caller), mode 1: fake splines from the row lines, mode 2:
// make_spline_rows (which runs make_old_baselines).
void run_baseline(std::ostream &out, const std::string &name, const Pages &pg, int kind, int mode,
                  bool heavy, const std::vector<Setting> &settings) {
  Prep *p = prepare(pg, kind, kind == 0 ? PSM_SINGLE_BLOCK : PSM_AUTO, false);
  apply_settings(p->cc, settings, true);
  ICOORD page_tr = page_tr_of(p);
  float g = __real__ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE(page_tr, &p->tbs);
  emit(out, name + ":g", Lines{F(g)});
  TO_BLOCK_IT block_it(&p->tbs);
  int idx = 0;
  for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward(), ++idx) {
    TO_BLOCK *block = block_it.data();
    std::string base = name + ":b" + N(idx);
    FCOORD rotation(1.0f, 0.0f);
    float gradient = mode == 1 ? 0.0f : g;
    if (heavy) {
      vigorous_noise_removal(block);
      stage_dump(out, base + ":nr", block);
    }
    separate_underlines(block, gradient, rotation, true);
    stage_dump(out, base + ":sep", block);
    pre_associate_blobs(page_tr, block, rotation, true);
    stage_dump(out, base + ":pre", block);
    if (mode == 1) {
      TBOX block_box = block->block->pdblk.bounding_box();
      TO_ROW_IT row_it(block->get_rows());
      for (row_it.mark_cycle_pt(); !row_it.cycled_list(); row_it.forward()) {
        TO_ROW *row = row_it.data();
        int32_t xstarts[2] = {block_box.left(), block_box.right()};
        double coeffs[3] = {0.0, row->line_m(), row->line_c()};
        row->baseline = QSPLINE(1, xstarts, coeffs);
        p->tx.compute_row_xheight(row, block->block->classify_rotation(), row->line_m(),
                                  block->line_size);
      }
      stage_dump(out, base + ":fake", block);
    } else {
      std::string stage = "none";
      try {
        p->tx.make_spline_rows(block, gradient, true);
      } catch (const StageReached &s) {
        stage = s.stage;
      }
      emit(out, base + ":stage", Lines{stage});
      stage_dump(out, base + ":spl", block);
      if (mode == 2) {
        continue;
      }
    }
    p->tx.compute_block_xheight(block, gradient);
    stage_dump(out, base + ":xh", block);
  }
  apply_settings(p->cc, settings, false);
  delete p;
}

void run_image(std::ostream &out, const std::string &key, Pix *bin) {
  Pages pg;
  pg.bin = bin;
  pg.img = Image(bin);
  pg.w = pixGetWidth(bin);
  pg.h = pixGetHeight(bin);
  pg.grey = make_grey(bin);
  pg.thr_half = make_thresholds(pg.w, pg.h, 2);
  pg.thr_same = make_thresholds(pg.w, pg.h, 1);
  out << "I " << key << ' ' << pg.w << ' ' << pg.h << '\n';

  run_tp(out, "tp_block", pg, 0, PSM_SINGLE_BLOCK, kNoSettings);
  run_tp(out, "tp_two", pg, 3, PSM_AUTO, kNoSettings);
  run_tp(out, "tp_three", pg, 5, PSM_AUTO, kNoSettings);
  run_tp(out, "tp_line", pg, 0, PSM_SINGLE_LINE, kNoSettings);
  run_tp(out, "tp_raw", pg, 0, PSM_RAW_LINE, kNoSettings);
  run_tp(out, "tp_word", pg, 0, PSM_SINGLE_WORD, kNoSettings);
  run_tp(out, "tp_v4", pg, 0, PSM_SINGLE_BLOCK, kVar4);
  run_full(out, "full_block", pg, 0, PSM_SINGLE_BLOCK);
  run_full(out, "full_two", pg, 3, PSM_AUTO);
  run_full(out, "full_line", pg, 0, PSM_SINGLE_LINE);
  run_full(out, "full_grey", pg, 0, PSM_SINGLE_BLOCK, true, false);
  run_full(out, "full_vert", pg, 0, PSM_SINGLE_BLOCK_VERT_TEXT, true, true);
  run_full(out, "full_char", pg, 0, PSM_SINGLE_CHAR, true, true);
  run_staged(out, "st_block", pg, 0);
  run_staged(out, "st_two", pg, 3);
  run_expand_stages(out, "ex_block", pg);
  run_noise(out, "nr_block", pg);
  run_baseline(out, "bl_def", pg, 0, 0, false, kNoOldBaselines);
  run_baseline(out, "bl_heavy", pg, 0, 0, true, kNoOldBaselines);
  run_baseline(out, "bl_two", pg, 3, 0, false, kNoOldBaselines);
  run_baseline(out, "bl_fake", pg, 0, 1, false, kNoOldBaselines);
  run_baseline(out, "bl_old", pg, 0, 2, false, kNoSettings);
  run_baseline(out, "bl_v1", pg, 0, 0, false, kVar1);
  run_baseline(out, "bl_v2", pg, 0, 0, false, kVar2);
  run_baseline(out, "bl_v3", pg, 0, 0, false, kVar3);
  run_baseline(out, "bl_v4", pg, 0, 0, false, kVar4);
  out << "ENDIMAGE\n";
}

// ---- random synthetic configurations --------------------------------------------------------------

BLOBNBOX *mk_blob(int l, int b, int r, int t) {
  BLOBNBOX *bb = new BLOBNBOX;
  bb->set_bounding_box(mk_box(l, b, r, t));
  return bb;
}

// A row of n blobs along a line (integer slope in thousandths), with the sizes of the blobs of a
// text line (x-height blobs, ascenders, descenders, small and big ones, noise in y).
TO_ROW *gen_row(Rng &g, int n, int base, int sl, int xh, int line_size, bool allow_joined, int x0) {
  TO_ROW *row = nullptr;
  int x = x0;
  for (int i = 0; i < n; ++i) {
    int w = g.range(3, 16);
    int kind = g.ri(10);
    int hgt;
    int drop = 0;
    if (kind < 5) {
      hgt = xh + g.range(-1, 1);
    } else if (kind < 7) {
      hgt = xh + xh / 2 + g.range(0, 3);
    } else if (kind < 8) {
      hgt = xh + g.range(0, 2);
      drop = xh / 3 + g.range(0, 2);
    } else if (kind < 9) {
      hgt = xh / 3 + g.range(0, 2);
    } else {
      hgt = xh * 2 + g.range(0, 5);
    }
    int noise = g.range(-2, 2);
    if (g.ri(10) == 0) {
      noise += g.range(-9, 9);
    }
    int bottom = base + x * sl / 1000 + noise - drop;
    int top = bottom + hgt;
    BLOBNBOX *b = mk_blob(x, bottom, x + w, top);
    if (allow_joined && i > 0 && g.ri(12) == 0) {
      b->joined = true;
    }
    if (row == nullptr) {
      row = new TO_ROW(b, static_cast<float>(top), static_cast<float>(bottom),
                       static_cast<float>(line_size));
    } else {
      row->add_blob(b, static_cast<float>(top), static_cast<float>(bottom),
                    static_cast<float>(line_size));
    }
    x += w + g.range(1, 7);
    if (g.ri(15) == 0) {
      x += g.range(8, 30);
    }
  }
  return row;
}

// The line of a generated row, like fit_lms_line would set it (but with chosen values).
void set_row_line(Rng &g, TO_ROW *row, int base, int sl) {
  float m = static_cast<float>(sl) / 1000.0f;
  float c = static_cast<float>(base);
  float err = static_cast<float>(g.range(0, 30)) / 10.0f;
  row->set_line(m, c, err);
  row->set_parallel_line(m, c, err);
}

struct SplineSet {
  const char *name;
  std::vector<Setting> settings;
};

void suite_height_modes(std::ostream &out) {
  Rng g{UINT64_C(0x1001)};
  Lines l;
  for (int c = 0; c < 400; ++c) {
    int mn = g.range(0, 40);
    int mx = mn + g.range(1, 50);
    STATS st(mn, mx);
    int piles = g.range(1, 25);
    for (int i = 0; i < piles; ++i) {
      int v = g.range(mn, mx);
      int cnt = g.range(1, 30);
      st.add(v, cnt);
    }
    int maxmodes = g.range(1, 12);
    int32_t modes[12];
    for (int i = 0; i < 12; ++i) {
      modes[i] = -1;
    }
    int32_t n = compute_height_modes(&st, mn, mx, modes, maxmodes);
    std::string s = N(c) + " " + N(n);
    for (int i = 0; i < maxmodes; ++i) {
      s += " " + N(modes[i]);
    }
    l.push_back(s);
  }
  emit(out, "hmodes", l);
}

void suite_xheight_modes(std::ostream &out, const std::string &name, CCStruct &cc,
                         const std::vector<Setting> &settings, uint64_t seed) {
  apply_settings(cc, settings, true);
  Rng g{seed};
  Lines l;
  for (int c = 0; c < 600; ++c) {
    int mn = g.range(2, 20);
    int mx = mn + g.range(5, 60);
    STATS h(mn, mx);
    STATS fl(mn, mx);
    int nm = g.range(1, 5);
    for (int i = 0; i < nm; ++i) {
      int v = g.range(mn, mx);
      int cnt = g.range(2, 40);
      h.add(v, cnt);
      if (g.ri(3) == 0) {
        int fc = g.range(0, cnt);
        fl.add(v, fc);
      }
      if (g.ri(2) == 0) {
        // An ascender pile at about 1.4 times the height.
        int a = v + v * g.range(25, 90) / 100;
        int acnt = g.range(1, 12);
        if (a <= mx) {
          h.add(a, acnt);
        }
      }
    }
    int noise = g.range(0, 10);
    for (int i = 0; i < noise; ++i) {
      int v = g.range(mn, mx);
      int cnt = g.range(1, 4);
      h.add(v, cnt);
    }
    bool cap_only = g.ri(4) == 0;
    float xh = (g.ri(5) == 0) ? 5.5f : 0.0f;
    float asc = (g.ri(5) == 0) ? 3.0f : 0.0f;
    int r = compute_xheight_from_modes(&h, &fl, cap_only, mn, mx, &xh, &asc);
    l.push_back(N(c) + " " + N(r) + " " + F(xh) + " " + F(asc) + " " + stats_text(h, mn, mx) + " " +
                stats_text(fl, mn, mx));
  }
  emit(out, name, l);
  apply_settings(cc, settings, false);
}

// Row-level functions on generated rows, for several settings of the spline parameters.
void suite_rows(std::ostream &out, const std::string &name, const std::vector<Setting> &settings,
                uint64_t seed, bool medianwin_ok) {
  CCStruct cc;
  Textord tx(&cc);
  apply_settings(cc, settings, true);
  Rng g{seed};
  Lines l;
  for (int c = 0; c < 160; ++c) {
    int n = g.range(1, 60);
    int base = g.range(100, 400);
    int sl = g.range(-60, 60);
    int xh = g.range(8, 30);
    int ls = g.range(10, 50);
    TO_ROW *row = gen_row(g, n, base, sl, xh, ls, true, g.range(0, 50));
    set_row_line(g, row, base, sl);
    TO_BLOCK block;
    block.line_size = static_cast<float>(ls);
    std::string tag = "c" + N(c) + " ";
    // fit_lms_line and fit_parallel_lms on the row.
    fit_lms_line(row);
    l.push_back(tag + "lms " + row_line(row));
    float gradient = static_cast<float>(g.range(-30, 30)) / 1000.0f;
    fit_parallel_lms(gradient, row);
    l.push_back(tag + "plms " + row_line(row));
    set_row_line(g, row, base, sl);
    // segment_baseline and linear_spline_baseline.
    {
      std::vector<int32_t> xs(n + 2, -1);
      int32_t segments = -1;
      bool nc = segment_baseline(row, &block, segments, xs.data());
      std::string s = tag + "seg " + B(nc) + " " + N(segments);
      for (int i = 0; i <= segments && i < n + 2; ++i) {
        s += " " + N(xs[i]);
      }
      l.push_back(s);
    }
    if (medianwin_ok) {
      std::vector<int32_t> xs(n + 2, -1);
      int32_t segments = -1;
      double *coeffs = linear_spline_baseline(row, segments, xs.data());
      std::string s = tag + "lin " + N(segments);
      for (int i = 0; i <= segments && i < n + 2; ++i) {
        s += " " + N(xs[i]);
      }
      for (int i = 0; i < segments * 3; ++i) {
        s += " " + D(coeffs[i]);
      }
      l.push_back(s);
      delete[] coeffs;
    }
    make_baseline_spline(row, &block);
    l.push_back(tag + "spl " + spline_text(row->baseline));
    // The x-height stages.
    int min_height;
    int max_height;
    get_min_max_xheight(static_cast<int>(block.line_size), &min_height, &max_height);
    STATS heights(min_height, max_height);
    STATS floating(min_height, max_height);
    fill_heights(row, gradient, min_height, max_height, &heights, &floating);
    l.push_back(tag + "fill " + N(min_height) + " " + N(max_height) + " " +
                stats_text(heights, min_height, max_height) + " " +
                stats_text(floating, min_height, max_height));
    float xheight = 0.0f;
    float ascrise = 0.0f;
    int ev = compute_xheight_from_modes(&heights, &floating, c % 5 == 0, min_height, max_height,
                                        &xheight, &ascrise);
    l.push_back(tag + "xm " + N(ev) + " " + F(xheight) + " " + F(ascrise));
    row->xheight = xheight > 0 ? xheight : static_cast<float>(xh);
    int dd = compute_row_descdrop(row, gradient, ev, &heights);
    l.push_back(tag + "dd " + N(dd) + " " + stats_text(heights, min_height, max_height));
    tx.compute_row_xheight(row, FCOORD(1.0f, 0.0f), gradient, static_cast<int>(block.line_size));
    l.push_back(tag + "rx " + row_line(row));
    float bxh = static_cast<float>(g.range(8, 28)) + 0.5f;
    float basc = static_cast<float>(g.range(4, 14)) + 0.25f;
    float bdesc = -static_cast<float>(g.range(2, 9)) - 0.75f;
    correct_row_xheight(row, bxh, basc, bdesc);
    l.push_back(tag + "crx " + row_line(row));
  }
  emit(out, name, l);
  apply_settings(cc, settings, false);
}

// correct_row_xheight and get_row_category on rows with chosen values.
void suite_correct(std::ostream &out) {
  Rng g{UINT64_C(0x2002)};
  static const float kXh[] = {0.0f, -1.0f, 12.0f, 14.5f, 20.0f, 27.3f, 17.0f};
  static const float kAsc[] = {0.0f, 8.0f, 5.0f, 6.5f};
  static const float kDesc[] = {0.0f, -4.0f, 3.0f, -2.5f};
  Lines l;
  for (int c = 0; c < 600; ++c) {
    TO_ROW row;
    row.xheight = kXh[g.ri(7)];
    row.ascrise = kAsc[g.ri(4)];
    row.descdrop = kDesc[g.ri(4)];
    float bxh = static_cast<float>(g.range(8, 28)) + 0.5f;
    float basc = static_cast<float>(g.range(4, 14)) + 0.25f;
    float bdesc = -static_cast<float>(g.range(2, 9)) - 0.75f;
    ROW_CATEGORY cat = get_row_category(&row);
    bool w1 = within_error_margin(row.xheight, bxh, 0.1f);
    bool w2 = within_error_margin(row.xheight, bxh + basc, 0.2f);
    correct_row_xheight(&row, bxh, basc, bdesc);
    l.push_back(N(c) + " " + N(cat) + B(w1) + B(w2) + " " + F(row.xheight) + " " + F(row.ascrise) +
                " " + F(row.descdrop) + " " + B(row.all_caps));
  }
  emit(out, "correct", l);
}

// compute_occupation_threshold and compute_dropout_distances on random projections.
void suite_arrays(std::ostream &out) {
  Rng g{UINT64_C(0x3003)};
  Lines l;
  for (int c = 0; c < 400; ++c) {
    int count = g.range(1, 120);
    int low = g.range(1, 30);
    int high = g.range(1, 30);
    std::vector<int32_t> occ(count);
    int cur = g.range(0, 20);
    for (int i = 0; i < count; ++i) {
      cur += g.range(-8, 8);
      if (cur < 0) {
        cur = 0;
      }
      occ[i] = cur;
    }
    std::vector<int32_t> thr(count, 0);
    compute_occupation_threshold(low, high, count, occ.data(), thr.data());
    Lines t;
    uint64_t h = kBasis;
    for (int i = 0; i < count; ++i) {
      mix(h, thr[i]);
    }
    std::string s = N(c) + " thr " + N(count) + " " + hex64(h);
    compute_dropout_distances(occ.data(), thr.data(), count);
    h = kBasis;
    for (int i = 0; i < count; ++i) {
      mix(h, thr[i]);
    }
    s += " drop " + hex64(h);
    for (int i = 0; i < std::min(count, 6); ++i) {
      s += " " + N(thr[i]);
    }
    l.push_back(s);
  }
  emit(out, "arrays", l);
}

// find_best_dropout_row: rows with chosen intercepts and believability.
void suite_dropout(std::ostream &out) {
  Rng g{UINT64_C(0x4004)};
  Lines l;
  for (int c = 0; c < 200; ++c) {
    int nrows = g.range(1, 8);
    TO_ROW_LIST rows;
    TO_ROW_IT it(&rows);
    int y = g.range(200, 400);
    std::vector<int> lines;
    for (int i = 0; i < nrows; ++i) {
      TO_ROW *r = new TO_ROW;
      int nb = g.range(0, 5);
      for (int b = 0; b < nb; ++b) {
        BLOBNBOX *bb = mk_blob(b * 10, y, b * 10 + 8, y + 10);
        BLOBNBOX_IT bit(r->blob_list());
        bit.add_to_end(bb);
      }
      float err = static_cast<float>(g.range(0, 20)) / 10.0f;
      r->set_parallel_line(0.0f, static_cast<float>(y), err);
      it.add_to_end(r);
      lines.push_back(y);
      y -= g.range(0, 30);
    }
    it.move_to_first();
    for (int i = 0; i < nrows; ++i, it.forward()) {
      int distance = g.range(-14, 14);
      float limit = static_cast<float>(g.range(2, 20));
      int line_index = static_cast<int>(std::floor(it.data()->intercept()));
      bool r = find_best_dropout_row(it.data(), distance, limit, line_index, &it, false);
      l.push_back(N(c) + " " + N(i) + " " + N(distance) + " " + F(limit) + " " + B(r));
    }
  }
  emit(out, "dropout", l);
}

// most_overlapping_row on lists of rows.
void suite_overlap(std::ostream &out) {
  Rng g{UINT64_C(0x5005)};
  Lines l;
  for (int c = 0; c < 300; ++c) {
    int nrows = g.range(1, 6);
    TO_ROW_LIST rows;
    TO_ROW_IT it(&rows);
    int top = g.range(150, 250);
    for (int i = 0; i < nrows; ++i) {
      TO_ROW *r = new TO_ROW;
      int nb = g.range(1, 3);
      int left = g.range(0, 100);
      for (int b = 0; b < nb; ++b) {
        BLOBNBOX *bb = mk_blob(left, 10, left + 5, 20);
        left += g.range(-20, 40);
        if (left < 0) {
          left = 0;
        }
        BLOBNBOX_IT bit(r->blob_list());
        bit.add_to_end(bb);
      }
      int height = g.range(8, 40);
      r->set_limits(static_cast<float>(top - height), static_cast<float>(top));
      it.add_to_end(r);
      top -= g.range(5, 45);
    }
    int pos = g.ri(nrows);
    it.move_to_first();
    for (int i = 0; i < pos; ++i) {
      it.forward();
    }
    float btop = static_cast<float>(g.range(100, 260));
    float bbottom = btop - static_cast<float>(g.range(3, 40));
    float rowsize = static_cast<float>(g.range(15, 60));
    TO_ROW *best = it.data();
    OVERLAP_STATE res = most_overlapping_row(&it, best, btop, bbottom, rowsize, false);
    int best_idx = -1;
    int cur_idx = -1;
    int idx = 0;
    TO_ROW_IT scan(&rows);
    std::string s = N(c) + " " + N(res);
    for (scan.mark_cycle_pt(); !scan.cycled_list(); scan.forward(), ++idx) {
      if (scan.data() == best) {
        best_idx = idx;
      }
      if (scan.data() == it.data()) {
        cur_idx = idx;
      }
      std::vector<BLOBNBOX *> v = list_to_vector(scan.data()->blob_list());
      std::string lefts;
      for (BLOBNBOX *b : v) {
        lefts += "," + N(b->bounding_box().left());
      }
      s += " [" + F(scan.data()->min_y()) + " " + F(scan.data()->max_y()) + lefts + "]";
    }
    s += " best " + N(best_idx) + " cur " + N(cur_idx);
    l.push_back(s);
  }
  emit(out, "overlap", l);
}

// mark_repeated_chars, then compute_row_xheight (which skips the repeated sets) on rows of blobs of
// a page with leader flags.
void suite_repeated(std::ostream &out, const std::vector<C_BLOB *> &pool) {
  CCStruct cc;
  Textord tx(&cc);
  Rng g{UINT64_C(0x6006)};
  Lines l;
  for (int c = 0; c < 200; ++c) {
    int n = g.range(2, 30);
    TO_ROW *row = nullptr;
    int x = 0;
    int run = 0;
    for (int i = 0; i < n; ++i) {
      BLOBNBOX *b;
      int pick = g.ri(static_cast<int>(pool.size()));
      bool nocblob = g.ri(12) == 0;
      if (nocblob) {
        b = mk_blob(x, 100, x + 6, 112);
      } else {
        b = new BLOBNBOX(C_BLOB::deep_copy(pool[pick]));
      }
      TBOX bx = b->bounding_box();
      int w = bx.width();
      int hh = bx.height();
      b->set_bounding_box(mk_box(x, 100, x + w, 100 + hh));
      if (run == 0 && g.ri(3) == 0) {
        run = g.range(1, 9);
      }
      if (run > 0) {
        b->set_flow(BTFT_LEADER);
        --run;
      }
      if (i > 0 && g.ri(10) == 0) {
        b->joined = true;
      }
      if (row == nullptr) {
        row = new TO_ROW(b, static_cast<float>(100 + hh), 100.0f, 20.0f);
      } else {
        row->add_blob(b, static_cast<float>(100 + hh), 100.0f, 20.0f);
      }
      x += w + g.range(1, 5);
    }
    row->set_line(0.0f, 100.0f, 0.5f);
    row->set_parallel_line(0.0f, 100.0f, 0.5f);
    TO_BLOCK block;
    block.line_size = 24.0f;
    make_baseline_spline(row, &block);
    std::string tag = N(c) + " ";
    mark_repeated_chars(row);
    l.push_back(tag + "mark " + row_line(row));
    row->clear_rep_chars_marked();
    tx.compute_row_xheight(row, FCOORD(1.0f, 0.0f), 0.0f, 24);
    l.push_back(tag + "rx " + row_line(row));
  }
  emit(out, "repeated", l);
}

// A block of generated rows (with the leftovers of the other lists), and the functions that work on
// a block of rows.
TO_BLOCK *gen_block(Rng &g, int nrows, int left, bool with_spacing) {
  int right = left + 700;
  TO_BLOCK *tb = new TO_BLOCK(new tesseract::BLOCK("", true, 0, 0, static_cast<TDimension>(left), 0,
                                                    static_cast<TDimension>(right), 500));
  int xh = g.range(10, 24);
  int spacing = xh * 2 + g.range(6, 24);
  int sl = g.range(-25, 25);
  tb->line_size = static_cast<float>(xh * 2);
  tb->line_spacing = static_cast<float>(spacing);
  tb->max_blob_size = tb->line_spacing * 1.3f;
  TO_ROW_IT row_it(tb->get_rows());
  int base = 420;
  for (int r = 0; r < nrows; ++r) {
    int n = g.range(3, 40);
    TO_ROW *row = gen_row(g, n, base, sl, xh, xh * 2, true, left + g.range(0, 30));
    float m = static_cast<float>(sl) / 1000.0f;
    float err = static_cast<float>(g.range(0, 30)) / 10.0f;
    row->set_line(m, static_cast<float>(base), err);
    row->set_parallel_line(m, static_cast<float>(base), err);
    row_it.add_to_end(row);
    base -= spacing + (with_spacing ? g.range(-3, 3) : 0);
    if (g.ri(6) == 0) {
      base -= g.range(0, 2 * spacing);
    }
  }
  // Leftover blobs in the lists of the block.
  BLOBNBOX_IT bit(&tb->blobs);
  int nb = g.range(0, 12);
  for (int i = 0; i < nb; ++i) {
    int x = left + g.range(0, 600);
    int y = g.range(60, 440);
    int w = g.range(3, 30);
    int h = g.range(3, 3 * xh);
    bit.add_to_end(mk_blob(x, y, x + w, y + h));
  }
  BLOBNBOX_IT nit(&tb->noise_blobs);
  nb = g.range(0, 6);
  for (int i = 0; i < nb; ++i) {
    int x = left + g.range(0, 600);
    int y = g.range(60, 440);
    nit.add_to_end(mk_blob(x, y, x + 2, y + 2));
  }
  BLOBNBOX_IT sit(&tb->small_blobs);
  nb = g.range(0, 6);
  for (int i = 0; i < nb; ++i) {
    int x = left + g.range(0, 600);
    int y = g.range(60, 440);
    sit.add_to_end(mk_blob(x, y, x + 4, y + 5));
  }
  BLOBNBOX_IT lit(&tb->large_blobs);
  nb = g.range(0, 4);
  for (int i = 0; i < nb; ++i) {
    int x = left + g.range(0, 500);
    int y = g.range(60, 440);
    int lw = g.range(60, 150);
    int lh = g.range(20, 90);
    lit.add_to_end(mk_blob(x, y, x + lw, y + lh));
  }
  return tb;
}

void suite_blocks(std::ostream &out) {
  CCStruct cc;
  Textord tx(&cc);
  apply_settings(cc, kNoOldBaselines, true);
  Rng g{UINT64_C(0x7007)};
  for (int c = 0; c < 80; ++c) {
    int nrows = g.range(1, 7);
    TO_BLOCK *tb = gen_block(g, nrows, g.range(0, 40), true);
    std::string name = "blk" + N(c);
    Lines l;
    float gradient = static_cast<float>(g.range(-25, 25)) / 1000.0f;
    // deskew_block_coords, compute_line_occupation, compute_occupation_threshold,
    // compute_dropout_distances.
    TBOX bb = deskew_block_coords(tb, gradient);
    l.push_back("deskew " + box_text(bb));
    int min_y = bb.bottom() - 1;
    int max_y = bb.top() + 1;
    int count = max_y - min_y + 1;
    std::vector<int32_t> occ(count);
    std::vector<int32_t> deltas(count);
    compute_line_occupation(tb, gradient, min_y, max_y, occ.data(), deltas.data());
    uint64_t h1 = kBasis;
    uint64_t h2 = kBasis;
    for (int i = 0; i < count; ++i) {
      mix(h1, occ[i]);
      mix(h2, deltas[i]);
    }
    l.push_back("occ " + N(count) + " " + hex64(h1) + " " + hex64(h2));
    compute_occupation_threshold(
        static_cast<int32_t>(std::ceil(tb->line_spacing * (CCStruct::kDescenderFraction + CCStruct::kAscenderFraction))),
        static_cast<int32_t>(std::ceil(tb->line_spacing * (CCStruct::kXHeightFraction + CCStruct::kAscenderFraction))),
        count, occ.data(), deltas.data());
    compute_dropout_distances(occ.data(), deltas.data(), count);
    h2 = kBasis;
    for (int i = 0; i < count; ++i) {
      mix(h2, deltas[i]);
    }
    l.push_back("dist " + hex64(h2));
    emit(out, name + ":pre", l);
    // compute_row_stats on a copy of the stages: adjust_row_limits first.
    adjust_row_limits(tb);
    emit_block(out, name + ":adj", tb);
    compute_row_stats(tb, true);
    emit_block(out, name + ":crs", tb);
    // The rest of cleanup_rows_making on this block.
    FCOORD rotation(1.0f, 0.0f);
    ICOORD page_tr(800, 520);
    cleanup_rows_making(page_tr, tb, gradient, rotation, tb->block->pdblk.bounding_box().left(), true);
    emit_block(out, name + ":clean", tb);
    // The x-heights.
    tx.make_spline_rows(tb, gradient, true);
    emit_block(out, name + ":spl", tb);
    tx.compute_block_xheight(tb, gradient);
    emit_block(out, name + ":xh", tb);
  }
  apply_settings(cc, kNoOldBaselines, false);
}

// compute_page_skew on several blocks, some of them not text.
void suite_skew(std::ostream &out) {
  CCStruct cc;
  Rng g{UINT64_C(0x8008)};
  Lines l;
  for (int variant = 0; variant < 3; ++variant) {
    std::vector<Setting> s;
    if (variant == 1) {
      s = {{"textord_biased_skewcalc", "0", "1"}};
    } else if (variant == 2) {
      s = {{"textord_biased_skewcalc", "0", "1"}, {"textord_min_blobs_in_row", "30", "4"},
           {"textord_skew_ile", "0.8", "0.5"}};
    }
    apply_settings(cc, s, true);
    for (int c = 0; c < 80; ++c) {
      int nblocks = g.range(1, 4);
      TO_BLOCK_LIST tbs;
      TO_BLOCK_IT it(&tbs);
      for (int b = 0; b < nblocks; ++b) {
        int nrows = g.range(0, 5);
        TO_BLOCK *tb = gen_block(g, nrows, 0, true);
        int kind = g.ri(4);
        if (kind == 1) {
          tb->block->pdblk.set_poly_block(new POLY_BLOCK(mk_box(0, 0, 700, 500), PT_FLOWING_IMAGE));
        } else if (kind == 2) {
          tb->block->pdblk.set_poly_block(new POLY_BLOCK(mk_box(0, 0, 700, 500), PT_FLOWING_TEXT));
        }
        it.add_to_end(tb);
      }
      float m;
      float e;
      compute_page_skew(&tbs, m, e);
      l.push_back(N(variant) + " " + N(c) + " " + F(m) + " " + F(e));
    }
    apply_settings(cc, s, false);
  }
  emit(out, "skew", l);
}


// find_best_dropout_row with rows of equal intercept and equal believability: the "other is more
// believable" test is on the edge.
void suite_dropout_eq(std::ostream &out) {
  Rng g{UINT64_C(0x9009)};
  Lines l;
  static const int kDist[6] = {0, 0, 1, -1, 2, -2};
  for (int c = 0; c < 80; ++c) {
    int nrows = g.range(2, 4);
    TO_ROW_LIST rows;
    TO_ROW_IT it(&rows);
    int y = g.range(100, 300);
    int nb0 = g.range(1, 3);
    float err0 = static_cast<float>(g.range(0, 4)) / 2.0f;
    for (int i = 0; i < nrows; ++i) {
      TO_ROW *r = new TO_ROW;
      int nb = nb0;
      if (g.ri(3) == 0) {
        nb = g.range(1, 3);
      }
      float err = err0;
      if (g.ri(3) == 0) {
        err = static_cast<float>(g.range(0, 4)) / 2.0f;
      }
      for (int b = 0; b < nb; ++b) {
        BLOBNBOX_IT bit(r->blob_list());
        bit.add_to_end(mk_blob(b * 10, y, b * 10 + 8, y + 10));
      }
      int yy = y;
      if (g.ri(4) == 0) {
        yy = y - 1;
      }
      r->set_parallel_line(0.0f, static_cast<float>(yy), err);
      it.add_to_end(r);
    }
    it.move_to_first();
    for (int i = 0; i < nrows; ++i, it.forward()) {
      int distance = kDist[g.ri(6)];
      int line_index = static_cast<int>(std::floor(it.data()->intercept()));
      bool r = find_best_dropout_row(it.data(), distance, 5.0f, line_index, &it, false);
      l.push_back(N(c) + " " + N(i) + " " + N(distance) + " " + B(r));
    }
  }
  emit(out, "dropout_eq", l);
}

// expand_rows on two or three rows with integer limits and intercepts, so that the limits of a
// neighbour are often exactly the limit of the row that is expanded. The rows are big enough that
// add_blob does not change them, and the blobs of a row all have the same bottom, so the fitted
// intercept is that bottom.
void suite_expand_eq(std::ostream &out) {
  CCStruct cc;
  Rng g{UINT64_C(0xA00A)};
  for (int part = 0; part < 6; ++part) {
    Lines l;
    for (int c = 0; c < 400; ++c) {
      int lq = g.range(3, 5);
      int L = 4 * lq;
      int nrows = g.range(2, 3);
      TO_BLOCK *tb = new TO_BLOCK(new tesseract::BLOCK("", true, 0, 0, 0, 0, 300, 200));
      tb->line_size = static_cast<float>(L);
      tb->line_spacing = static_cast<float>(2 * L);
      tb->max_blob_size = static_cast<float>(3 * L);
      TO_ROW_IT row_it(tb->get_rows());
      int cy = g.range(60, 100);
      int sv[3] = {0, 0, 0};
      for (int k = 0; k < nrows; ++k) {
        if (part < 4) {
          sv[k] = 4 * g.range(lq, lq + 3 + part);
        } else {
          sv[k] = 4 * g.range(lq, lq + (part == 4 ? 1 : 0));
        }
      }
      for (int k = 0; k < nrows; ++k) {
        int s = sv[k];
        int bot;
        if (part < 4) {
          bot = cy + g.range(-4, 4);
        } else if (part == 4) {
          bot = cy - g.range(0, 2);
        } else {
          bot = cy + g.range(1, 3);
        }
        TO_ROW *row = nullptr;
        for (int j = 0; j < 2; ++j) {
          int h = g.range(5, 12);
          BLOBNBOX *b = mk_blob(10 + 30 * j, bot, 20 + 30 * j, bot + h);
          if (row == nullptr) {
            row = new TO_ROW(b, static_cast<float>(bot + h), static_cast<float>(bot), static_cast<float>(L));
          } else {
            row->add_blob(b, static_cast<float>(bot + h), static_cast<float>(bot), static_cast<float>(L));
          }
        }
        row->set_limits(static_cast<float>(cy - s / 2), static_cast<float>(cy + s / 2));
        row->set_parallel_line(0.0f, static_cast<float>(cy), 0.0f);
        row_it.add_to_end(row);
        if (part < 4) {
          cy -= g.range(4, 16 + 4 * part);
        } else if (part == 4) {
          cy -= g.range(0, 2);
        } else if (k + 1 < nrows) {
          if (g.ri(2) == 0) {
            cy -= (s + 3 * sv[k + 1]) / 4;
          } else {
            cy -= g.range(4, 16);
          }
        }
      }
      expand_rows(ICOORD(300, 200), tb, 0.0f, FCOORD(1.0f, 0.0f), 0, false);
      for (const std::string &t : block_lines(tb)) {
        l.push_back(N(c) + " " + t);
      }
    }
    emit(out, "expand_eq" + N(part), l);
  }
}

// dot_of_i with a threshold height that is an integer: the heights of the outline pieces next to the
// dot are compared with it, equal or not. Rows of a few boxes, an "i" made of a blob of the page and
// a dot over it.
void suite_dot_of_i(std::ostream &out, const std::vector<C_BLOB *> &pool) {
  Rng g{UINT64_C(0xB00B)};
  Lines l;
  for (int c = 0; c < 400; ++c) {
    int pick = g.ri(static_cast<int>(pool.size()));
    int dx = g.range(-2, 6);
    int w = g.range(2, 6);
    int above = g.range(2, 4);
    std::string s = N(c);
    for (int k = 1; k <= 10; ++k) {
      BLOBNBOX *ib = new BLOBNBOX(C_BLOB::deep_copy(pool[pick]));
      TBOX ibox = ib->bounding_box();
      int dl = ibox.left() + dx;
      int db = ibox.top() + above;
      TO_BLOCK *tb = new TO_BLOCK(new tesseract::BLOCK("", true, 0, 0, 0, 0, 400, 400));
      TO_ROW *row = nullptr;
      for (int f = 0; f < 3; ++f) {
        BLOBNBOX *fb = mk_blob(f, 100, f + 8, 112);
        if (row == nullptr) {
          row = new TO_ROW(fb, 112.0f, 100.0f, 24.0f);
        } else {
          row->add_blob(fb, 112.0f, 100.0f, 24.0f);
        }
      }
      row->add_blob(ib, static_cast<float>(ibox.top()), static_cast<float>(ibox.bottom()), 24.0f);
      BLOBNBOX *dot = mk_blob(dl, db, dl + w, db + 2);
      row->add_blob(dot, static_cast<float>(db + 2), static_cast<float>(db), 24.0f);
      int t5 = std::min(db, static_cast<int>(ibox.top())) - 5 * k;
      row->set_line(0.0f, static_cast<float>(t5), 0.0f);
      TO_ROW_IT rit(tb->get_rows());
      rit.add_to_end(row);
      vigorous_noise_removal(tb);
      s += " " + N(row->blob_list()->length());
    }
    l.push_back(s);
  }
  emit(out, "doti", l);
}

void run_standalone(std::ostream &out, const std::vector<C_BLOB *> &pool) {
  CCStruct cc;
  suite_height_modes(out);
  suite_xheight_modes(out, "xmodes", cc, kNoSettings, UINT64_C(0x1101));
  suite_xheight_modes(out, "xmodes2", cc,
                      {{"textord_xheight_mode_fraction", "0.15", "0.4"},
                       {"textord_ascheight_mode_fraction", "0.03", "0.08"},
                       {"textord_ascx_ratio_min", "1.1", "1.25"},
                       {"textord_ascx_ratio_max", "2.2", "1.8"}},
                      UINT64_C(0x1102));
  suite_rows(out, "rows", kNoOldBaselines, UINT64_C(0x1201), true);
  suite_rows(out, "rows_w3", {{"textord_old_baselines", "0", "1"}, {"textord_spline_medianwin", "3", "6"},
                              {"textord_spline_minblobs", "3", "8"}}, UINT64_C(0x1202), true);
  suite_rows(out, "rows_w2", {{"textord_old_baselines", "0", "1"}, {"textord_spline_medianwin", "2", "6"},
                              {"textord_spline_minblobs", "2", "8"},
                              {"textord_spline_shift_fraction", "0.003", "0.02"}}, UINT64_C(0x1203), true);
  suite_rows(out, "rows_curve", {{"textord_old_baselines", "0", "1"}, {"textord_parallel_baselines", "0", "1"},
                                 {"textord_spline_shift_fraction", "0.005", "0.02"}}, UINT64_C(0x1204), true);
  suite_rows(out, "rows_straight", {{"textord_old_baselines", "0", "1"}, {"textord_straight_baselines", "1", "0"},
                                    {"textord_lms_line_trials", "5", "12"}}, UINT64_C(0x1205), true);
  suite_rows(out, "rows_w0", {{"textord_old_baselines", "0", "1"}, {"textord_spline_medianwin", "0", "6"}},
             UINT64_C(0x1206), false);
  suite_rows(out, "rows_nofix", {{"textord_old_baselines", "0", "1"}, {"textord_fix_xheight_bug", "0", "1"},
                                 {"textord_single_height_mode", "1", "0"}}, UINT64_C(0x1207), true);
  suite_correct(out);
  suite_arrays(out);
  suite_dropout(out);
  suite_overlap(out);
  suite_repeated(out, pool);
  suite_blocks(out);
  suite_skew(out);
  suite_dropout_eq(out);
  suite_expand_eq(out);
  suite_dot_of_i(out, pool);
}

} // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("MAKEROW_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir / "synthetic");
  std::ofstream out(out_dir / "makerow-expected.txt");

  int images = 0;
  std::vector<Synthetic> synthetic = make_synthetic();
  std::vector<C_BLOB *> pool;
  for (Synthetic &s : synthetic) {
    std::string path = (out_dir / "synthetic" / (s.name + ".pnm")).string();
    pixWrite(path.c_str(), s.bin, IFF_PNM);
    Pix *bin = pixRead(path.c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot reread synthetic image " << s.name << '\n';
      return 1;
    }
    if (s.name == "page_mid") {
      // The blobs of this page are the pool of the standalone suites.
      tesseract::BLOCK *blk = full_block(pixGetWidth(bin), pixGetHeight(bin));
      Image img(bin);
      extract_edges(img, blk);
      C_BLOB_IT it(blk->blob_list());
      for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
        pool.push_back(it.data());
      }
    }
    run_image(out, "synthetic/" + s.name + ".pnm", bin);
    ++images;
    pixDestroy(&s.bin);
  }

  std::vector<std::string> names;
  if (fs::exists(binarize)) {
    for (const auto &e : fs::directory_iterator(binarize)) {
      std::string name = e.path().filename().string();
      // One thresholding method per page: the outline reference covers the others.
      if (e.is_regular_file() && e.path().extension() == ".pnm" && name.rfind("rect__", 0) != 0 &&
          name.size() > 7 && name.compare(name.size() - 7, 7, "__0.pnm") == 0) {
        names.push_back(name);
      }
    }
  }
  std::sort(names.begin(), names.end());
  for (const std::string &name : names) {
    Pix *bin = pixRead((binarize / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    run_image(out, "binarize/" + name, bin);
    ++images;
  }

  out << "STANDALONE\n";
  run_standalone(out, pool);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
