// Native reference for textord/oldbasel.cpp (milestone M3.9): Textord::make_old_baselines and the
// functions it calls (correlate_lines, correlate_neighbours, correlate_with_stats, find_textlines,
// partition_line, make_first_xheight, pick_x_height, ...), run on the real blocks of the real
// TextordPage, make_rows and the stages that make_spline_rows runs before make_old_baselines.
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are skipped, only method 0 is used.
//   OUT_DIR       receives oldbasel-expected.txt and synthetic/<name>.pnm (the synthetic page
//                 images; the managed test reads the same files).
//
// The stages before the call come from tests/native/makerow/harness.cpp (the same code, so the
// managed test mirrors one prefix): make_rows runs for real, separate_underlines and
// pre_associate_blobs run for real. The call under test is made directly, so build.sh does not wrap
// Textord::make_old_baselines (ld --wrap would catch the call of this harness too).
//
// For every block of every image, with the default parameters, with the variant settings of
// makerow (kVar1, kVar3) and with the two x-height variants of oldbasel.cpp (kOldXh:
// textord_old_xheight, kReallyOld: textord_really_old_xheight, on one block and on two blocks):
//   ob:<name>:b<N>:in   the block before make_old_baselines
//   ob:<name>:b<N>:out  the block after make_old_baselines (rows, baselines, x-heights, flags, blobs)
// Output format: the same as makerow-expected.txt ("I key w h", sections "S name count hash"
// followed by the lines, and "END images" at the end). Floats are the hex of their bits.
//
// After the images, the section SUITES: the functions choose_partition, partition_line, get_ydiffs,
// merge_oldbl_parts, segment_spline, make_first_xheight and old_first_xheight on LCG sets (run_suites).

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
void __wrap__ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE(
    void *, int, const tesseract::FCOORD *, tesseract::TO_BLOCK_LIST *) {
  throw StageReached{"BaselineDetect"};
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
// running (pass_real true, the run stops at BaselineDetect). A prefilled set of blocks (kind not 0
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

} // namespace

namespace {

// The x-height variants of oldbasel.cpp (textord_old_xheight is read in makerow.cpp too).
// Setting is {name, value to set, default to restore}.
const std::vector<Setting> kOldXh = {{"textord_old_xheight", "1", "0"}};
const std::vector<Setting> kReallyOld = {{"textord_really_old_xheight", "1", "0"}};

// The blocks of a page after make_rows, with the stages of make_spline_rows that come before
// make_old_baselines (separate_underlines, pre_associate_blobs, the empty rows removed and the
// baseline splines made), then the call under test.
void run_oldbl(std::ostream &out, const std::string &name, const Pages &pg, int kind,
               const std::vector<Setting> &settings) {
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
    separate_underlines(block, g, rotation, true);
    pre_associate_blobs(page_tr, block, rotation, true);
    // The first loop of Textord::make_spline_rows: empty rows go, the others get a spline.
    TO_ROW_IT row_it(block->get_rows());
    row_it.move_to_first();
    for (row_it.mark_cycle_pt(); !row_it.cycled_list(); row_it.forward()) {
      if (row_it.data()->blob_list()->empty()) {
        delete row_it.extract();
      } else {
        make_baseline_spline(row_it.data(), block);
      }
    }
    stage_dump(out, base + ":in", block);
    p->tx.make_old_baselines(block, g);
    stage_dump(out, base + ":out", block);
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
  run_oldbl(out, "ob_block", pg, 0, kNoSettings);
  run_oldbl(out, "ob_two", pg, 3, kNoSettings);
  run_oldbl(out, "ob_v1", pg, 0, kVar1);
  run_oldbl(out, "ob_v3", pg, 0, kVar3);
  out << "ENDIMAGE\n";
}

// The x-height variants run in their own pass, after every default scenario of every image, so the
// settings cannot reach the default results.
void run_image_xh(std::ostream &out, const std::string &key, Pix *bin) {
  Pages pg;
  pg.bin = bin;
  pg.img = Image(bin);
  pg.w = pixGetWidth(bin);
  pg.h = pixGetHeight(bin);
  pg.grey = make_grey(bin);
  pg.thr_half = make_thresholds(pg.w, pg.h, 2);
  pg.thr_same = make_thresholds(pg.w, pg.h, 1);
  out << "I " << key << ' ' << pg.w << ' ' << pg.h << '\n';
  run_oldbl(out, "ob_xh", pg, 0, kOldXh);
  run_oldbl(out, "ob_xh_two", pg, 3, kOldXh);
  run_oldbl(out, "ob_rxh", pg, 0, kReallyOld);
  run_oldbl(out, "ob_rxh_two", pg, 3, kReallyOld);
  out << "ENDIMAGE\n";
}

} // namespace

// ---- standalone functions of oldbasel.cpp on LCG sets ---------------------------------------------
// The functions are free functions of namespace tesseract (not static). The sets are small integers
// divided by powers of two, so every float and double of a set is exact and the managed port reads
// the same values. Every argument is drawn in its own statement: the order of evaluation of the
// arguments of a call is not defined in C++.
namespace tesseract {
int choose_partition(float diff, float partdiffs[], int lastpart, float jumplimit, float *drift,
                     float *lastdelta, int *partcount);
int partition_line(TBOX blobcoords[], int blobcount, int *numparts, char partids[], int partsizes[],
                   QSPLINE *spline, float jumplimit, float ydiffs[]);
int get_ydiffs(TBOX blobcoords[], int blobcount, QSPLINE *spline, float ydiffs[]);
int segment_spline(int xcoords[], int ycoords[], int degree, int pointcount, int xstarts[]);
void merge_oldbl_parts(TBOX blobcoords[], int blobcount, char partids[], int partsizes[],
                       int biggestpart, float jumplimit);
void make_first_xheight(TO_ROW *row, TBOX blobcoords[], int lineheight, int init_lineheight,
                        int blobcount, QSPLINE *baseline);
void old_first_xheight(TO_ROW *row, TBOX blobcoords[], int initialheight, int blobcount,
                       QSPLINE *baseline, float jumplimit);
int get_blob_coords(TO_ROW *row, int32_t lineheight, TBOX *blobcoords, bool &holed_line,
                    int &outcount);
} // namespace tesseract

namespace {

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


// n boxes along a line: widths 2..12, gaps 0..3, bottoms 0..20, heights 5..40.
void gen_boxes(Rng &g, int n, std::vector<TBOX> &boxes) {
  int x = g.range(0, 10);
  for (int i = 0; i < n; ++i) {
    int w = g.range(2, 12);
    int bottom = g.range(0, 20);
    int top = bottom + g.range(5, 40);
    boxes.push_back(mk_box(x, bottom, x + w, top));
    int gap = g.range(0, 3);
    x += w + gap;
  }
}

// A straight spline from x0 to x1 with slope in 1/64 steps and intercept 0..30.
QSPLINE line_spline(Rng &g, int x0, int x1) {
  int32_t xstarts[2] = {x0, x1};
  double slope = static_cast<double>(g.range(-8, 8)) / 64.0;
  double c = static_cast<double>(g.range(0, 30));
  double coeffs[3] = {0.0, slope, c};
  return QSPLINE(1, xstarts, coeffs);
}

void suite_choose_partition(std::ostream &out) {
  Rng g{UINT64_C(0x3001)};
  Lines lines;
  for (int c = 0; c < 300; ++c) {
    float diff = static_cast<float>(g.range(-40, 40)) / 8.0f;
    float partdiffs[6];
    for (int i = 0; i < 6; ++i) {
      partdiffs[i] = static_cast<float>(g.range(-40, 40)) / 8.0f;
    }
    int lastpart = g.range(0, 5);
    float jumplimit = static_cast<float>(g.range(1, 16)) / 16.0f;
    float drift = static_cast<float>(g.range(-8, 8)) / 8.0f;
    float lastdelta = static_cast<float>(g.range(-8, 8)) / 8.0f;
    int partcount = g.range(0, 3);
    int r = choose_partition(diff, partdiffs, lastpart, jumplimit, &drift, &lastdelta, &partcount);
    std::string s = N(r) + " " + F(drift) + " " + F(lastdelta) + " " + N(partcount);
    for (int i = 0; i < 6; ++i) {
      s += " " + F(partdiffs[i]);
    }
    lines.push_back(s);
  }
  emit(out, "lcg_choose_partition", lines);
}

void suite_partition_line(std::ostream &out) {
  Rng g{UINT64_C(0x3002)};
  Lines lines;
  for (int c = 0; c < 200; ++c) {
    int n = g.range(3, 30);
    std::vector<TBOX> boxes;
    gen_boxes(g, n, boxes);
    int x0 = boxes.front().left();
    int x1 = boxes.back().right();
    QSPLINE sp = line_spline(g, x0, x1);
    float jumplimit = static_cast<float>(g.range(10, 40)) / 64.0f;
    int numparts = 0;
    std::vector<char> partids(n, 0);
    int partsizes[6] = {0, 0, 0, 0, 0, 0};
    std::vector<float> ydiffs(n, 0.0f);
    int biggest = partition_line(boxes.data(), n, &numparts, partids.data(), partsizes, &sp,
                                 jumplimit, ydiffs.data());
    std::string s = N(biggest) + " " + N(numparts);
    for (int i = 0; i < n; ++i) {
      s += " " + N(partids[i]);
    }
    for (int i = 0; i < 6; ++i) {
      s += " " + N(partsizes[i]);
    }
    for (int i = 0; i < n; ++i) {
      s += " " + F(ydiffs[i]);
    }
    lines.push_back(s);
  }
  emit(out, "lcg_partition_line", lines);
}

void suite_get_ydiffs(std::ostream &out) {
  Rng g{UINT64_C(0x3003)};
  Lines lines;
  for (int c = 0; c < 200; ++c) {
    int n = g.range(3, 30);
    std::vector<TBOX> boxes;
    gen_boxes(g, n, boxes);
    int x0 = boxes.front().left();
    int x1 = boxes.back().right();
    QSPLINE sp = line_spline(g, x0, x1);
    std::vector<float> ydiffs(n, 0.0f);
    int r = get_ydiffs(boxes.data(), n, &sp, ydiffs.data());
    std::string s = N(r);
    for (int i = 0; i < n; ++i) {
      s += " " + F(ydiffs[i]);
    }
    lines.push_back(s);
  }
  emit(out, "lcg_get_ydiffs", lines);
}

void suite_merge_oldbl_parts(std::ostream &out) {
  Rng g{UINT64_C(0x3004)};
  Lines lines;
  for (int c = 0; c < 200; ++c) {
    int n = g.range(3, 30);
    std::vector<TBOX> boxes;
    gen_boxes(g, n, boxes);
    std::vector<char> partids(n, 0);
    int partsizes[6] = {0, 0, 0, 0, 0, 0};
    for (int i = 0; i < n; ++i) {
      int id = g.range(0, 3);
      partids[i] = static_cast<char>(id);
      partsizes[id]++;
    }
    int biggest = 0;
    for (int p = 1; p < 4; ++p) {
      if (partsizes[p] > partsizes[biggest]) {
        biggest = p;
      }
    }
    float jumplimit = static_cast<float>(g.range(10, 40)) / 64.0f;
    merge_oldbl_parts(boxes.data(), n, partids.data(), partsizes, biggest, jumplimit);
    std::string s;
    for (int i = 0; i < n; ++i) {
      s += " " + N(partids[i]);
    }
    for (int i = 0; i < 6; ++i) {
      s += " " + N(partsizes[i]);
    }
    lines.push_back(s);
  }
  emit(out, "lcg_merge_oldbl_parts", lines);
}

void suite_segment_spline(std::ostream &out) {
  Rng g{UINT64_C(0x3005)};
  Lines lines;
  for (int c = 0; c < 300; ++c) {
    int n = g.range(3, 20);
    int xcoords[20] = {0};
    int ycoords[20] = {0};
    int x = g.range(0, 10);
    for (int i = 0; i < n; ++i) {
      xcoords[i] = x;
      int step = g.range(1, 6);
      x += step;
      ycoords[i] = g.range(-20, 20);
    }
    int degree = g.range(1, 2);
    int xstarts[24] = {0};
    int segs = segment_spline(xcoords, ycoords, degree, n, xstarts);
    std::string s = N(segs);
    int last = segs < 0 ? 0 : (segs > 23 ? 23 : segs);
    for (int i = 0; i <= last; ++i) {
      s += " " + N(xstarts[i]);
    }
    lines.push_back(s);
  }
  emit(out, "lcg_segment_spline", lines);
}

// The rows of generated lines: the blobs, the baseline of the line and the boxes of the blobs.
void suite_first_xheight(std::ostream &out, bool old_version) {
  Rng g{old_version ? UINT64_C(0x3006) : UINT64_C(0x3007)};
  Lines lines;
  for (int c = 0; c < 120; ++c) {
    int base = g.range(20, 60);
    int sl = g.range(-30, 30);
    int xh = g.range(6, 14);
    int extra = g.range(0, 6);
    int line_size = xh * 2 + extra;
    int n = g.range(4, 20);
    int x0 = g.range(0, 10);
    TO_ROW *row = gen_row(g, n, base, sl, xh, line_size, false, x0);
    int blobs = static_cast<int>(list_to_vector(row->blob_list()).size());
    std::vector<TBOX> boxes(blobs, mk_box(0, 0, 0, 0));
    bool holed = false;
    int outcount = 0;
    int lineheight = get_blob_coords(row, line_size, boxes.data(), holed, outcount);
    if (outcount < 1) {
      lines.push_back("skip " + N(outcount));
      continue;
    }
    int xs[2] = {boxes[0].left(), boxes[outcount - 1].right()};
    double coeffs[3] = {0.0, static_cast<double>(sl) / 1000.0, static_cast<double>(base)};
    row->baseline = QSPLINE(1, xs, coeffs);
    if (old_version) {
      int jl = g.range(5, 30);
      float jumplimit = static_cast<float>(jl) / 16.0f;
      old_first_xheight(row, boxes.data(), xh, outcount, &row->baseline, jumplimit);
    } else {
      make_first_xheight(row, boxes.data(), xh, line_size, outcount, &row->baseline);
    }
    lines.push_back(N(lineheight) + " " + row_line(row));
  }
  emit(out, old_version ? "lcg_old_first_xheight" : "lcg_make_first_xheight", lines);
}

void run_suites(std::ostream &out) {
  suite_choose_partition(out);
  suite_partition_line(out);
  suite_get_ydiffs(out);
  suite_merge_oldbl_parts(out);
  suite_segment_spline(out);
  suite_first_xheight(out, false);
  suite_first_xheight(out, true);
}

} // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir / "synthetic");
  std::ofstream out(out_dir / "oldbasel-expected.txt");

  int images = 0;
  std::vector<std::string> synth_names;
  std::vector<Synthetic> synthetic = make_synthetic();
  for (Synthetic &s : synthetic) {
    synth_names.push_back(s.name);
    std::string path = (out_dir / "synthetic" / (s.name + ".pnm")).string();
    pixWrite(path.c_str(), s.bin, IFF_PNM);
    Pix *bin = pixRead(path.c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot reread synthetic image " << s.name << '\n';
      return 1;
    }
    run_image(out, "synthetic/" + s.name + ".pnm", bin);
    ++images;
    pixDestroy(&s.bin);
  }

  std::vector<std::string> names;
  if (fs::exists(binarize)) {
    for (const auto &e : fs::directory_iterator(binarize)) {
      std::string name = e.path().filename().string();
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

  out << "XHPASS\n";
  for (const std::string &name : synth_names) {
    std::string path = (out_dir / "synthetic" / (name + ".pnm")).string();
    Pix *bin = pixRead(path.c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot reread synthetic image " << name << '\n';
      return 1;
    }
    run_image_xh(out, "synthetic/" + name + ".pnm", bin);
  }
  for (const std::string &name : names) {
    Pix *bin = pixRead((binarize / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    run_image_xh(out, "binarize/" + name, bin);
  }
  out << "SUITES\n";
  run_suites(out);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
