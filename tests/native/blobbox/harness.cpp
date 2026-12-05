// Native reference for ccstruct/blobbox.cpp: BLOBNBOX, TO_ROW, TO_BLOCK and the free functions of
// blobbox.cpp, plus the ROW(TO_ROW*, int16_t, int16_t) constructor of ocrrow.cpp. Everything is the
// real upstream code, on top of the outlines of textord/scanedg.cpp (block_edges).
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped. Only method 0 is used.
//   OUT_DIR       receives blobbox-expected.txt and synthetic/<name>.pnm (the binary synthetic page
//                 images). The managed test reads the same image files, so no image decoder
//                 difference can matter.
//
// For every image the harness runs block_edges over the whole image, builds C_BLOBs with
// ConstructBlobsFromOutlines and then, with an LCG that decides every choice:
//   new        BLOBNBOX(C_BLOB*) for every blob, the default constructor;
//   setters    every setter on every blob, neighbours, owners, flags, diacritic boxes;
//   queries    gaps, MinMaxGapsClipped, GoodTextBlob, NoisyNeighbours, DefiniteIndividualFlow,
//              ConfirmNoTabViolation, MatchingStrokeWidth, BoundsWithinLimits,
//              EstimateBaselinePosition, the region type predicates;
//   ops        translate_box, reflect_box_in_y_axis, rotate_box (also diacritics), rotate, merge,
//              really_merge, compute_bounding_box, remove_cblob, RealBlob;
//   chop       chop of windows of a BLOBNBOX_LIST, then box_next and box_next_pre_chopped;
//   lists      CleanNeighbours, DeleteNoiseBlobs, clear_blobnboxes on a list;
//   edges      BLOBNBOX::ComputeEdgeOffsets with and without grey and thresholds images;
//   functions  find_cblob_limits, find_cblob_vlimits, find_cblob_hlimits, crotate_cblob,
//              vertical_cblob_projection;
//   to_rows    TO_ROW constructors, add_blob, insert_blob, set_line, set_parallel_line, set_limits,
//              compute_vertical_projection, the scalar members, the ELIST2 list, ROW(TO_ROW*);
//   to_block   TO_BLOCK, ReSetAndReFilterBlobs, DeleteUnownedNoise, ComputeEdgeOffsets, rotate.
// After the images the harness runs the standalone cases (enum helpers, default objects).
//
// Output: "I <key> <w> <h> <outlines>" starts an image, then sections. A section is
//   "S <name> <count> <hash>" followed by the lines of the section: all of them when there are at
//   most 40 (or when the environment variable BLOBBOX_FULL is set), otherwise the first 12 and the
//   last 4. The hash covers every line. The managed test (tests/Tesseract.Managed.Tests/CCStruct/
//   BlobboxDifferentialTests.cs) repeats every operation and must write the identical lines; the
//   operations are mirrored there: keep both files in step.
#include "blobbox.h"
#include "coutln.h"
#include "crakedge.h"
#include "edgloop.h"
#include "image.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "pdblock.h"
#include "points.h"
#include "polyblk.h"
#include "quadratc.h"
#include "quspline.h"
#include "rect.h"
#include "scanedg.h"
#include "statistc.h"
#include "stepblob.h"
#include "werd.h"

#include <allheaders.h>

#include <algorithm>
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

constexpr uint64_t kBasis = UINT64_C(14695981039346656037);
constexpr int kMaxRotateSteps = 3000;
constexpr int kMaxBlockRotateSteps = 300000;
constexpr int kListCap = 3000;

bool g_full = false;

// A stand-in for a ColPartition: blobbox.cpp only compares the owner with nullptr.
ColPartition *const kOwner = reinterpret_cast<ColPartition *>(static_cast<uintptr_t>(0x10));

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

// The x draw comes before the y draw: the order of evaluation of arguments is unspecified.
ICOORD rnd_vec(Rng &g, int lo, int hi) {
  int x = g.range(lo, hi);
  int y = g.range(lo, hi);
  return ICOORD(static_cast<TDimension>(x), static_cast<TDimension>(y));
}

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

std::string F(float f) {
  return hex32(fbits(f));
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

// ---- outlines and blobs -----------------------------------------------------------------------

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

int count_steps(C_OUTLINE_LIST *list) {
  int n = 0;
  C_OUTLINE_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    n += it.data()->pathlength();
    n += count_steps(it.data()->child());
  }
  return n;
}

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

void copy_outlines(C_OUTLINE_LIST *src, C_OUTLINE_LIST *dest) {
  C_OUTLINE_IT from(src);
  C_OUTLINE_IT to(dest);
  for (from.mark_cycle_pt(); !from.cycled_list(); from.forward()) {
    to.add_to_end(C_OUTLINE::deep_copy(from.data()));
  }
}

// ---- BLOBNBOX dumps -----------------------------------------------------------------------------

typedef std::unordered_map<const BLOBNBOX *, int> IdxMap;

int idx_of(const IdxMap &m, const BLOBNBOX *b) {
  if (b == nullptr) {
    return -1;
  }
  auto it = m.find(b);
  return it == m.end() ? -2 : it->second;
}

std::string bnb_line(const BLOBNBOX *b, const IdxMap &m) {
  std::ostringstream s;
  s << "N " << box_text(b->box) << ' ' << box_text(b->red_box) << ' ' << b->area << ' '
    << b->repeated_set_ << ' ' << static_cast<int>(b->left_tab_type_) << ' '
    << static_cast<int>(b->right_tab_type_) << ' ' << static_cast<int>(b->region_type_) << ' '
    << static_cast<int>(b->flow_) << ' ' << static_cast<int>(b->spt_type_) << ' ' << B(b->joined)
    << ' ' << B(b->reduced) << ' ' << b->left_rule_ << ' ' << b->right_rule_ << ' '
    << b->left_crossing_rule_ << ' ' << b->right_crossing_rule_ << ' ' << b->base_char_top_ << ' '
    << b->base_char_bottom_ << ' ' << b->baseline_y_ << ' ' << b->line_crossings_ << ' '
    << B(b->owner_ != nullptr);
  s << " n";
  for (int d = 0; d < BND_COUNT; ++d) {
    s << (d == 0 ? "" : ",") << idx_of(m, b->neighbours_[d]);
  }
  s << " g";
  for (int d = 0; d < BND_COUNT; ++d) {
    s << B(b->good_stroke_neighbours_[d]);
  }
  s << ' ' << F(b->horz_stroke_width_) << ' ' << F(b->vert_stroke_width_) << ' '
    << F(b->area_stroke_width_) << ' ' << B(b->horz_possible_) << B(b->vert_possible_)
    << B(b->leader_on_left_) << B(b->leader_on_right_) << ' ' << B(b->owns_cblob_) << ' '
    << idx_of(m, b->base_char_blob_) << ' '
    << (b->cblob_ptr != nullptr ? hex64(blob_hash(b->cblob_ptr)) : std::string("-"));
  return s.str();
}

IdxMap make_map(const std::vector<BLOBNBOX *> &v) {
  IdxMap m;
  for (size_t i = 0; i < v.size(); ++i) {
    m[v[i]] = static_cast<int>(i);
  }
  return m;
}

std::vector<BLOBNBOX *> list_to_vector(BLOBNBOX_LIST *list) {
  std::vector<BLOBNBOX *> v;
  BLOBNBOX_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    v.push_back(it.data());
  }
  return v;
}

Lines bnb_lines(const std::vector<BLOBNBOX *> &v, const IdxMap &m) {
  Lines lines;
  for (const BLOBNBOX *b : v) {
    lines.push_back(bnb_line(b, m));
  }
  return lines;
}

// A fresh BLOBNBOX on a deep copy of the blob.
BLOBNBOX *fresh_box(C_BLOB *blob) {
  return new BLOBNBOX(C_BLOB::deep_copy(blob));
}

// Fresh boxes for the first cap blobs; they are also added to the list when it is not null.
std::vector<BLOBNBOX *> fresh_boxes(const std::vector<C_BLOB *> &blobs, int cap, BLOBNBOX_LIST *list) {
  std::vector<BLOBNBOX *> v;
  BLOBNBOX_IT it;
  if (list != nullptr) {
    it.set_to_list(list);
  }
  for (size_t i = 0; i < blobs.size() && static_cast<int>(i) < cap; ++i) {
    BLOBNBOX *b = fresh_box(blobs[i]);
    v.push_back(b);
    if (list != nullptr) {
      it.add_to_end(b);
    }
  }
  return v;
}

uint64_t offsets_hash_of_boxes(const std::vector<BLOBNBOX *> &v) {
  uint64_t h = kBasis;
  for (BLOBNBOX *b : v) {
    if (b->cblob() != nullptr) {
      offsets_hash(b->cblob()->out_list(), h);
    }
  }
  return h;
}

// ---- statistics -------------------------------------------------------------------------------

std::string stats_text(STATS &s, int lo, int hi) {
  uint64_t h = kBasis;
  for (int v = lo; v <= hi; ++v) {
    mix(h, s.pile_count(v));
  }
  return N(s.get_total()) + " " + hex64(h) + " " + hex64(dbits(s.mean())) + " " +
         hex64(dbits(s.median())) + " " + N(s.mode());
}

std::string spline_text(const QSPLINE &q) {
  std::ostringstream s;
  s << q.segments;
  for (int i = 0; q.segments > 0 && i <= q.segments; ++i) {
    s << (i == 0 ? ":" : ",") << q.xcoords[i];
  }
  for (int i = 0; i < q.segments; ++i) {
    s << ' ' << hex64(dbits(q.quadratics[i].a)) << ',' << hex32(fbits(q.quadratics[i].b)) << ','
      << hex32(fbits(q.quadratics[i].c));
  }
  return s.str();
}

// ---- TO_ROW, ROW, TO_BLOCK dumps ------------------------------------------------------------------

std::string to_row_line(TO_ROW *r) {
  std::ostringstream s;
  uint64_t hb = kBasis;
  Lines boxes;
  BLOBNBOX_IT it(r->blob_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    std::string t = box_text(it.data()->bounding_box());
    boxes.push_back(t);
  }
  hb = hash_lines(boxes);
  s << "TR " << r->blob_list()->length() << ' ' << hex64(hb) << ' ' << B(r->merged) << B(r->all_caps)
    << B(r->used_dm_model) << ' ' << r->projection_left << ' ' << r->projection_right << ' '
    << static_cast<int>(r->pitch_decision) << ' ' << F(r->fixed_pitch) << ' ' << F(r->fp_space)
    << ' ' << F(r->fp_nonsp) << ' ' << F(r->pr_space) << ' ' << F(r->pr_nonsp) << ' '
    << F(r->spacing) << ' ' << F(r->xheight) << ' ' << r->xheight_evidence << ' ' << F(r->ascrise)
    << ' ' << F(r->descdrop) << ' ' << F(r->body_size) << ' ' << r->min_space << ' '
    << r->max_nonspace << ' ' << r->space_threshold << ' ' << F(r->kern_size) << ' '
    << F(r->space_size) << ' ' << F(r->max_y()) << ' ' << F(r->min_y()) << ' ' << F(r->mean_y())
    << ' ' << F(r->initial_min_y()) << ' ' << F(r->line_m()) << ' ' << F(r->line_c()) << ' '
    << F(r->line_error()) << ' ' << F(r->parallel_c()) << ' ' << F(r->parallel_error()) << ' '
    << F(r->believability()) << ' ' << F(r->intercept()) << ' ' << r->num_repeated_sets() << ' '
    << B(r->rep_chars_marked()) << ' ' << r->rep_words.length() << " cc " << r->char_cells.length();
  ICOORDELT_IT cit(&r->char_cells);
  for (cit.mark_cycle_pt(); !cit.cycled_list(); cit.forward()) {
    s << ' ' << cit.data()->x() << ',' << cit.data()->y();
  }
  s << " bl " << spline_text(r->baseline);
  if (r->projection_right > r->projection_left) {
    s << " pr " << stats_text(r->projection, r->projection_left, r->projection_right - 1);
  }
  if (r->blob_list()->length() <= 9) {
    s << " b";
    for (const std::string &t : boxes) {
      s << ' ' << t;
    }
  }
  return s.str();
}

std::string row_line(ROW *r) {
  std::ostringstream s;
  TBOX b = r->bounding_box();
  s << "R " << r->kern() << ' ' << r->space() << ' ' << box_text(b) << ' ' << F(r->x_height()) << ' '
    << F(r->ascenders()) << ' ' << F(r->descenders()) << ' ' << F(r->body_size()) << ' '
    << r->lmargin() << ' ' << r->rmargin() << ' ' << B(r->has_drop_cap()) << ' '
    << B(r->para() != nullptr) << ' ' << r->word_list()->length() << ' ' << spline_text(r->baseline);
  return s.str();
}

std::string to_block_line(TO_BLOCK *t, const IdxMap &m) {
  std::ostringstream s;
  BLOBNBOX_LIST *lists[6] = {&t->blobs,       &t->underlines,  &t->noise_blobs,
                             &t->small_blobs, &t->large_blobs, &t->small_word_blobs};
  s << "TB " << (t->block != nullptr ? 1 : 0) << ' ' << static_cast<int>(t->pitch_decision) << ' '
    << F(t->line_spacing) << ' ' << F(t->line_size) << ' ' << F(t->max_blob_size) << ' '
    << F(t->baseline_offset) << ' ' << F(t->xheight) << ' ' << F(t->fixed_pitch) << ' '
    << F(t->kern_size) << ' ' << F(t->space_size) << ' ' << t->min_space << ' ' << t->max_nonspace
    << ' ' << F(t->fp_space) << ' ' << F(t->fp_nonsp) << ' ' << F(t->pr_space) << ' '
    << F(t->pr_nonsp) << ' ' << (t->key_row != nullptr ? F(t->key_row->min_y()) : std::string("-"))
    << " rows " << t->get_rows()->length() << " lists";
  for (BLOBNBOX_LIST *l : lists) {
    std::vector<BLOBNBOX *> v = list_to_vector(l);
    s << ' ' << v.size() << ':' << hex64(hash_lines(bnb_lines(v, m)));
  }
  if (t->block != nullptr) {
    s << " blk " << box_text(t->block->pdblk.bounding_box()) << ' ' << t->block->median_size().x()
      << ',' << t->block->median_size().y();
  }
  return s.str();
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

// A text-like page: rows of glyph-like shapes (solid, rings, rings with a dot, notched shapes), a
// few touching glyphs and small noise dots.
Pix *make_page(int w, int h, uint64_t seed, bool inverse_block) {
  Pix *p = blank(w, h);
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x1234567)};
  g.next();
  g.next();
  int row_h = g.range(14, 26);
  for (int y = 8; y + row_h + 6 < h; y += row_h + g.range(6, 12)) {
    int x = g.range(4, 16);
    while (x + 20 < w) {
      int gw = g.range(5, 14);
      int gh = g.range(row_h / 2, row_h);
      int y0 = y + (row_h - gh);
      int kind = g.ri(6);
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
      } else {
        fill_rect(p, x, y0 + gh / 2, x + gw, y0 + gh / 2 + 2, true);
        fill_rect(p, x + gw / 2, y0, x + gw / 2 + 2, y0 + gh, true);
      }
      if (g.ri(9) == 0) {
        int dx = g.range(0, 3);
        int dy = g.range(0, 3);
        fill_rect(p, x + gw + dx, y0 - 4 - dy, x + gw + dx + 1 + g.ri(2), y0 - 3 - dy, true);
      }
      x += gw + (g.ri(7) == 0 ? g.range(8, 16) : g.range(1, 4));
    }
  }
  if (inverse_block) {
    // A black block with white glyph shapes inside: children with several levels of nesting.
    int bx = w / 8;
    int by = h / 8;
    fill_rect(p, bx, by, bx + w / 3, by + h / 4, true);
    for (int i = 0; i < 12; ++i) {
      int x0 = bx + 4 + g.ri(std::max(w / 3 - 24, 1));
      int y0 = by + 4 + g.ri(std::max(h / 4 - 24, 1));
      int gw = g.range(4, 14);
      int gh = g.range(4, 14);
      fill_rect(p, x0, y0, x0 + gw, y0 + gh, false);
      if (gw > 8 && gh > 8) {
        fill_rect(p, x0 + 3, y0 + 3, x0 + gw - 3, y0 + gh - 3, true);
      }
    }
  }
  return p;
}

struct Synthetic {
  std::string name;
  Pix *bin;
};

std::vector<Synthetic> make_synthetic() {
  std::vector<Synthetic> v;
  v.push_back({"page_small", make_page(120, 90, 11, false)});
  v.push_back({"page_mid", make_page(300, 220, 12, false)});
  v.push_back({"page_wide", make_page(640, 160, 13, false)});
  v.push_back({"page_inverse", make_page(260, 200, 14, true)});
  v.push_back({"page_tall", make_page(180, 420, 15, true)});
  v.push_back({"page_large", make_page(900, 700, 16, false)});
  return v;
}

// Grey image of the same size as the page: 30 for black, 220 for white, plus a position pattern.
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

// ---- the scenario of one image --------------------------------------------------------------------

const FCOORD kRotations[5] = {FCOORD(0.0f, 1.0f), FCOORD(-1.0f, 0.0f), FCOORD(0.0f, -1.0f),
                              FCOORD(1.0f, 0.0f), FCOORD(0.8f, 0.6f)};
const FCOORD kSmallRotations[4] = {FCOORD(0.9659f, 0.2588f), FCOORD(0.9659f, -0.2588f),
                                   FCOORD(1.0f, 0.0f), FCOORD(0.9f, 0.4359f)};

// Neighbours of a box: up to four random boxes near it in the vector.
void set_random_neighbours(BLOBNBOX *b, int i, const std::vector<BLOBNBOX *> &all, Rng &g) {
  int n = static_cast<int>(all.size());
  for (int d = 0; d < BND_COUNT; ++d) {
    int has = g.ri(3);
    int off = g.range(-5, 5);
    int good = g.ri(2);
    if (has != 0) {
      int j = std::min(std::max(i + off, 0), n - 1);
      b->set_neighbour(static_cast<BlobNeighbourDir>(d), all[j], good == 1);
    }
  }
}

void setters_stage(std::ostream &out, const std::vector<BLOBNBOX *> &boxes, Rng &g) {
  int n = static_cast<int>(boxes.size());
  for (int i = 0; i < n; ++i) {
    BLOBNBOX *b = boxes[i];
    int rt = g.ri(BRT_COUNT);
    b->set_region_type(static_cast<BlobRegionType>(rt));
    int fl = g.ri(BTFT_COUNT);
    b->set_flow(static_cast<BlobTextFlowType>(fl));
    int lt = g.ri(6);
    int rtt = g.ri(6);
    b->set_left_tab_type(static_cast<TabType>(lt));
    b->set_right_tab_type(static_cast<TabType>(rtt));
    int spt = g.ri(BSTT_COUNT);
    b->set_special_text_type(static_cast<BlobSpecialTextType>(spt));
    int hz = g.ri(5);
    int hv = g.range(1, 40);
    b->set_horz_stroke_width(hz == 0 ? 0.0f : hv / 4.0f);
    int vz = g.ri(5);
    int vv = g.range(1, 40);
    b->set_vert_stroke_width(vz == 0 ? 0.0f : vv / 4.0f);
    TBOX bx = b->bounding_box();
    int lr = bx.left() + g.range(-30, 30);
    int rr = bx.right() + g.range(-30, 30);
    int lcr = bx.left() + g.range(-30, 30);
    int rcr = bx.right() + g.range(-30, 30);
    b->set_left_rule(lr);
    b->set_right_rule(rr);
    b->set_left_crossing_rule(lcr);
    b->set_right_crossing_rule(rcr);
    b->set_line_crossings(g.ri(6));
    b->set_repeated_set(g.ri(5));
    b->set_leader_on_left(g.ri(2) == 1);
    b->set_leader_on_right(g.ri(2) == 1);
    b->set_vert_possible(g.ri(2) == 1);
    b->set_horz_possible(g.ri(2) == 1);
    if (g.ri(7) == 0) {
      b->set_owner(kOwner);
    } else {
      b->set_owner(nullptr);
    }
    if (g.ri(4) == 0) {
      int dx = g.range(0, 3);
      int dy = g.range(0, 3);
      b->set_reduced_box(mk_box(bx.left() + dx, bx.bottom() + dy, bx.right() - dx, bx.top() - dy));
    }
    if (g.ri(10) == 0) {
      int dt = g.range(-6, 6);
      int db = g.range(-6, 6);
      b->set_diacritic_box(mk_box(bx.left(), bx.bottom() + db, bx.right(), bx.top() + dt));
    }
    if (g.ri(8) == 0) {
      b->set_base_char_blob(boxes[g.ri(n)]);
    }
    set_random_neighbours(b, i, boxes, g);
  }
  emit(out, "bnb_setters", bnb_lines(boxes, make_map(boxes)));
}

void queries_stage(std::ostream &out, const std::vector<BLOBNBOX *> &boxes, Rng &g) {
  int n = static_cast<int>(boxes.size());
  IdxMap m = make_map(boxes);
  Lines lines;
  for (int i = 0; i < n; ++i) {
    BLOBNBOX *b = boxes[i];
    std::ostringstream s;
    int gaps[BND_COUNT];
    b->NeighbourGaps(gaps);
    int hmin, hmax, vmin, vmax;
    b->MinMaxGapsClipped(&hmin, &hmax, &vmin, &vmax);
    s << "Q " << i << " gaps " << gaps[0] << ',' << gaps[1] << ',' << gaps[2] << ',' << gaps[3]
      << " mm " << hmin << ',' << hmax << ',' << vmin << ',' << vmax << " good " << b->GoodTextBlob()
      << " noisy " << b->NoisyNeighbours() << " del " << B(b->DeletableNoise()) << " uv "
      << B(b->UniquelyVertical()) << " uh " << B(b->UniquelyHorizontal()) << " dia "
      << B(b->IsDiacritic());
    BlobRegionType rt = b->region_type();
    s << " types " << B(BLOBNBOX::IsTextType(rt)) << B(BLOBNBOX::IsImageType(rt))
      << B(BLOBNBOX::IsLineType(rt)) << B(BLOBNBOX::UnMergeableType(rt));
    b->EstimateBaselinePosition();
    s << " base " << b->baseline_position();
    bool vp0 = b->vert_possible();
    bool hp0 = b->horz_possible();
    bool dif = b->DefiniteIndividualFlow();
    s << " dif " << B(vp0) << B(hp0) << B(dif) << B(b->vert_possible()) << B(b->horz_possible());
    BLOBNBOX *next = boxes[(i + 1) % n];
    s << " ctv " << B(b->ConfirmNoTabViolation(*next)) << B(next->ConfirmNoTabViolation(*b));
    s << " msw " << B(b->MatchingStrokeWidth(*next, 0.25, 2.0))
      << B(next->MatchingStrokeWidth(*b, 0.25, 2.0)) << B(b->MatchingStrokeWidth(*next, 0.5, 0.5))
      << B(b->MatchingStrokeWidth(*b, 0.0, 0.0));
    TBOX bx = b->bounding_box();
    int dl = g.range(-4, 10);
    int dr = g.range(-10, 4);
    s << " bwl " << box_text(b->BoundsWithinLimits(bx.left() + dl, bx.right() + dr));
    int dl2 = g.range(-4, 10);
    s << ' ' << box_text(b->BoundsWithinLimits(bx.left() + dl2, bx.left() + dl2));
    lines.push_back(s.str());
  }
  emit(out, "bnb_queries", lines);
  // The line and the neighbour state after the queries (EstimateBaselinePosition and
  // DefiniteIndividualFlow changed members).
  emit(out, "bnb_after_queries", bnb_lines(boxes, m));
}

void ops_stage(std::ostream &out, const std::vector<C_BLOB *> &blobs, Rng &g) {
  int n = static_cast<int>(blobs.size());
  int count = std::min(n, 200);
  Lines lines;
  for (int k = 0; k < count; ++k) {
    int idx = (n / std::max(count, 1)) * k;
    BLOBNBOX *c = fresh_box(blobs[idx]);
    BLOBNBOX *partner = fresh_box(blobs[(idx + 1) % n]);
    int op = k % 12;
    std::string extra = "-";
    bool show_partner = false;
    std::vector<BLOBNBOX *> shown;
    TBOX bx = c->bounding_box();
    if (op == 0) {
      ICOORD vec = rnd_vec(g, -20, 20);
      c->translate_box(vec);
    } else if (op == 1) {
      c->reflect_box_in_y_axis();
    } else if (op == 2) {
      int which = g.ri(5);
      c->rotate_box(kRotations[which]);
      extra = "r" + N(which);
    } else if (op == 3) {
      int dt = g.range(-8, 8);
      int db = g.range(-8, 8);
      int which = g.ri(4);
      c->set_diacritic_box(mk_box(bx.left(), bx.bottom() + db, bx.right(), bx.top() + dt));
      c->rotate_box(kSmallRotations[which]);
      extra = "d" + N(which);
    } else if (op == 4) {
      int dt = g.range(-8, 8);
      int db = g.range(-8, 8);
      ICOORD vec = rnd_vec(g, -20, 20);
      c->set_diacritic_box(mk_box(bx.left(), bx.bottom() + db, bx.right(), bx.top() + dt));
      c->translate_box(vec);
      extra = "dt";
    } else if (op == 5) {
      int which = g.ri(5);
      if (count_steps(c->cblob()->out_list()) <= kMaxRotateSteps) {
        c->rotate(kRotations[which]);
        extra = "r" + N(which);
      }
    } else if (op == 6) {
      c->merge(partner);
      show_partner = true;
    } else if (op == 7) {
      c->really_merge(partner);
      show_partner = true;
    } else if (op == 8) {
      int l = g.range(-50, 50);
      int b = g.range(-50, 50);
      int w = g.range(0, 60);
      int h = g.range(0, 60);
      c->set_bounding_box(mk_box(l, b, l + w, b + h));
      lines.push_back("O " + N(k) + " " + N(idx) + " " + N(op) + " setbox " +
                      bnb_line(c, IdxMap()));
      c->compute_bounding_box();
      c->EstimateBaselinePosition();
      extra = "compute";
    } else if (op == 9) {
      c->set_owns_cblob(true);
      C_BLOB *removed = c->remove_cblob();
      extra = "removed " + (removed != nullptr ? hex64(blob_hash(removed)) : std::string("-"));
    } else if (op == 10) {
      C_OUTLINE_IT oit(c->cblob()->out_list());
      BLOBNBOX *rb = BLOBNBOX::RealBlob(C_OUTLINE::deep_copy(oit.data()));
      shown.push_back(rb);
      extra = "real";
    } else {
      BLOBNBOX d;
      int l = g.range(-50, 50);
      int b = g.range(-50, 50);
      d.set_bounding_box(mk_box(l, b, l + 10, b + 10));
      d.set_reduced_box(mk_box(l + 1, b + 1, l + 9, b + 9));
      shown.push_back(&d);
      extra = "default";
      lines.push_back("O " + N(k) + " " + N(idx) + " " + N(op) + " " + extra + " " +
                      bnb_line(&d, IdxMap()));
      continue;
    }
    std::string text = "O " + N(k) + " " + N(idx) + " " + N(op) + " " + extra + " " +
                       bnb_line(c, IdxMap());
    if (show_partner) {
      text += " | " + bnb_line(partner, IdxMap());
    }
    for (BLOBNBOX *s : shown) {
      text += " | " + bnb_line(s, IdxMap());
    }
    lines.push_back(text);
  }
  emit(out, "bnb_ops", lines);
}

void chop_stage(std::ostream &out, const std::vector<C_BLOB *> &blobs, Rng &g) {
  int n = static_cast<int>(blobs.size());
  int windows = std::min(n / 4, 40);
  Lines chops;
  Lines nexts;
  for (int w = 0; w < windows; ++w) {
    int start = (n / windows) * w;
    int size = std::min(g.range(1, 3), n - start);
    BLOBNBOX_LIST list;
    BLOBNBOX_IT it(&list);
    for (int j = 0; j < size; ++j) {
      it.add_to_end(fresh_box(blobs[start + j]));
    }
    BLOBNBOX_IT start_it(&list);
    BLOBNBOX_IT end_it(&list);
    end_it.move_to_last();
    BLOBNBOX *first = start_it.data();
    int div = g.range(2, 5);
    float xh = static_cast<float>(first->bounding_box().width()) / div;
    if (g.ri(4) == 0) {
      xh = xh * 4;
    }
    if (xh < 1.0f) {
      xh = 1.0f;
    }
    first->chop(&start_it, &end_it, xh);
    std::vector<BLOBNBOX *> v = list_to_vector(&list);
    IdxMap m = make_map(v);
    std::string t = "C " + N(w) + " " + N(size) + " " + F(xh) + " " + N(v.size());
    for (BLOBNBOX *b : v) {
      t += " | " + bnb_line(b, m);
    }
    chops.push_back(t);
    // Join some neighbours with merge (sets joined on the second), then walk the list.
    BLOBNBOX_IT mit(&list);
    for (mit.mark_cycle_pt(); !mit.cycled_list(); mit.forward()) {
      if (mit.at_last()) {
        break;
      }
      BLOBNBOX *a = mit.data();
      BLOBNBOX *nb = mit.data_relative(1);
      if (g.ri(3) == 0) {
        a->merge(nb);
      }
    }
    std::string u = "W " + N(w);
    BLOBNBOX_IT bit(&list);
    int guard = 0;
    do {
      TBOX tb = box_next(&bit);
      u += " " + box_text(tb);
      ++guard;
    } while (!bit.at_first() && guard < 1000);
    u += " pre";
    BLOBNBOX_IT pit(&list);
    guard = 0;
    do {
      TBOX tb = box_next_pre_chopped(&pit);
      u += " " + box_text(tb);
      ++guard;
    } while (!pit.at_first() && guard < 1000);
    std::vector<BLOBNBOX *> v2 = list_to_vector(&list);
    u += " joined ";
    for (BLOBNBOX *b : v2) {
      u += B(b->joined_to_prev());
    }
    nexts.push_back(u);
  }
  emit(out, "bnb_chop", chops);
  emit(out, "bnb_box_next", nexts);
}

void lists_stage(std::ostream &out, const std::vector<C_BLOB *> &blobs, Rng &g) {
  BLOBNBOX_LIST list;
  std::vector<BLOBNBOX *> boxes = fresh_boxes(blobs, kListCap, &list);
  int n = static_cast<int>(boxes.size());
  if (n == 0) {
    return;
  }
  for (int i = 0; i < n; ++i) {
    BLOBNBOX *b = boxes[i];
    int noise = g.ri(3);
    b->set_region_type(noise == 0 ? BRT_NOISE : BRT_UNKNOWN);
    int owned = g.ri(6);
    b->set_owner(owned == 0 ? kOwner : nullptr);
    set_random_neighbours(b, i, boxes, g);
  }
  int noisy = 0;
  int deletable = 0;
  for (BLOBNBOX *b : boxes) {
    noisy += b->NoisyNeighbours();
    deletable += b->DeletableNoise() ? 1 : 0;
  }
  IdxMap m = make_map(boxes);
  BLOBNBOX::CleanNeighbours(&list);
  Lines l1;
  l1.push_back("noisy " + N(noisy) + " deletable " + N(deletable));
  for (const std::string &s : bnb_lines(boxes, m)) {
    l1.push_back(s);
  }
  emit(out, "bnb_clean", l1);
  BLOBNBOX::DeleteNoiseBlobs(&list);
  std::vector<BLOBNBOX *> rest = list_to_vector(&list);
  Lines l2;
  l2.push_back("remaining " + N(rest.size()) + " of " + N(n));
  for (const std::string &s : bnb_lines(rest, make_map(rest))) {
    l2.push_back(s);
  }
  emit(out, "bnb_delete", l2);
  int with_blob = 0;
  for (BLOBNBOX *b : rest) {
    with_blob += b->cblob() != nullptr ? 1 : 0;
  }
  BLOBNBOX::clear_blobnboxes(&list);
  int after = 0;
  for (BLOBNBOX *b : rest) {
    after += b->cblob() != nullptr ? 1 : 0;
  }
  Lines l3;
  l3.push_back("clear " + N(with_blob) + " " + N(after));
  emit(out, "bnb_clear", l3);
}

void edges_stage(std::ostream &out, const std::vector<C_BLOB *> &blobs, Pix *grey, Pix *thr_half,
                 Pix *thr_same) {
  Lines lines;
  for (int variant = 0; variant < 5; ++variant) {
    BLOBNBOX_LIST list;
    std::vector<BLOBNBOX *> boxes = fresh_boxes(blobs, kListCap, &list);
    Image thresholds;
    Image g_img;
    if (variant == 0) {
      thresholds = Image(thr_half);
      g_img = Image(grey);
    } else if (variant == 1) {
      g_img = Image(grey);
    } else if (variant == 2) {
      thresholds = Image(thr_half);
    } else if (variant == 3) {
      thresholds = Image(thr_same);
      g_img = Image(grey);
    }
    BLOBNBOX::ComputeEdgeOffsets(thresholds, g_img, &list);
    lines.push_back("E " + N(variant) + " " + N(boxes.size()) + " " +
                    hex64(offsets_hash_of_boxes(boxes)));
  }
  emit(out, "bnb_edges", lines);
}

void functions_stage(std::ostream &out, const std::vector<C_BLOB *> &blobs, Rng &g) {
  int n = static_cast<int>(blobs.size());
  int count = std::min(n, 150);
  Lines lines;
  for (int k = 0; k < count; ++k) {
    int idx = (n / std::max(count, 1)) * k;
    C_BLOB *blob = blobs[idx];
    TBOX bx = blob->bounding_box();
    std::ostringstream s;
    s << "F " << k << ' ' << idx;
    int rot = g.ri(5);
    int dl = g.range(-3, 5);
    int dr = g.range(-3, 5);
    int hl = g.ri(2);
    int hr = g.ri(2);
    float leftx = bx.left() + dl + 0.5f * hl;
    float rightx = bx.right() - dr + 0.5f * hr;
    float ymin, ymax;
    find_cblob_limits(blob, leftx, rightx, kRotations[rot], ymin, ymax);
    s << " lim " << rot << ' ' << F(ymin) << ',' << F(ymax);
    find_cblob_vlimits(blob, leftx, rightx, ymin, ymax);
    s << " vlim " << F(ymin) << ',' << F(ymax);
    float bottomy = bx.bottom() + dl + 0.5f * hr;
    float topy = bx.top() - dr + 0.5f * hl;
    float xmin, xmax;
    find_cblob_hlimits(blob, bottomy, topy, xmin, xmax);
    s << " hlim " << F(xmin) << ',' << F(xmax);
    int which = g.ri(5);
    if (count_steps(blob->out_list()) <= kMaxRotateSteps) {
      C_BLOB *rotated = crotate_cblob(blob, kRotations[which]);
      s << " rot " << which << ' ' << box_text(rotated->bounding_box()) << ' '
        << hex64(blob_hash(rotated));
    }
    STATS stats(bx.left() - 10, bx.right() + 10);
    vertical_cblob_projection(blob, &stats);
    s << " proj " << stats_text(stats, bx.left() - 10, bx.right() + 10);
    lines.push_back(s.str());
  }
  emit(out, "bnb_functions", lines);
}

QSPLINE random_spline(Rng &g) {
  int x0 = g.range(-20, 60);
  int x1 = x0 + g.range(40, 400);
  int xs[2] = {x0, x1};
  double coeffs[3];
  coeffs[0] = g.range(-5, 5) * 1e-4;
  coeffs[1] = g.range(-8, 8) / 8.0;
  coeffs[2] = g.range(-100, 300);
  return QSPLINE(1, xs, coeffs);
}

void rows_stage(std::ostream &out, const std::vector<C_BLOB *> &blobs, Rng &g,
                TO_ROW_LIST *row_list) {
  BLOBNBOX_LIST all_list;
  std::vector<BLOBNBOX *> boxes = fresh_boxes(blobs, kListCap, nullptr);
  int n = static_cast<int>(boxes.size());
  TO_ROW_IT rit(row_list);
  std::vector<TO_ROW *> rows;
  int pos = 0;
  Lines initial;
  Lines final_lines;
  Lines row_lines;
  while (pos < n) {
    int size = std::min(g.range(1, 9), n - pos);
    int mode = g.ri(3);
    int rs_int = g.range(6, 60);
    int rs_half = g.ri(2);
    float row_size = rs_int + (rs_half == 0 ? 0.0f : 0.5f);
    std::vector<BLOBNBOX *> group(boxes.begin() + pos, boxes.begin() + pos + size);
    pos += size;
    TO_ROW *row;
    if (mode == 0) {
      row = new TO_ROW(group[0], static_cast<float>(group[0]->bounding_box().top()),
                       static_cast<float>(group[0]->bounding_box().bottom()), row_size);
      for (int j = 1; j < size; ++j) {
        row->add_blob(group[j], static_cast<float>(group[j]->bounding_box().top()),
                      static_cast<float>(group[j]->bounding_box().bottom()), row_size);
      }
    } else if (mode == 1) {
      row = new TO_ROW();
      // Fisher-Yates shuffle of the insertion order.
      for (int j = size - 1; j > 0; --j) {
        int k = g.ri(j + 1);
        std::swap(group[j], group[k]);
      }
      for (int j = 0; j < size; ++j) {
        row->insert_blob(group[j]);
      }
    } else {
      row = new TO_ROW(group[0], static_cast<float>(group[0]->bounding_box().top()),
                       static_cast<float>(group[0]->bounding_box().bottom()), row_size);
      for (int j = 1; j < size; ++j) {
        row->insert_blob(group[j]);
      }
    }
    initial.push_back(to_row_line(row));
    // Line and limits.
    int m1 = g.range(-20, 20);
    int c1 = g.range(-200, 200);
    int e1 = g.range(0, 50);
    row->set_line(m1 / 16.0f, c1 / 4.0f, e1 / 8.0f);
    int gr = g.range(-10, 10);
    int c2 = g.range(-100, 400);
    int e2 = g.range(0, 40);
    row->set_parallel_line(gr / 16.0f, c2 / 4.0f, e2 / 8.0f);
    int l1 = g.range(-100, 300);
    int l2 = g.range(-100, 300);
    row->set_limits(l1 / 2.0f, l2 / 2.0f);
    if (g.ri(2) == 0) {
      row->compute_vertical_projection();
    }
    int reps = g.range(-1, 4);
    if (g.ri(4) == 0) {
      row->clear_rep_chars_marked();
    } else {
      row->set_num_repeated_sets(reps);
    }
    // Public scalar members.
    row->merged = g.ri(10) == 0;
    row->all_caps = g.ri(2) == 1;
    row->used_dm_model = g.ri(2) == 1;
    row->pitch_decision = static_cast<PITCH_TYPE>(g.ri(7));
    row->fixed_pitch = g.range(0, 60) / 2.0f;
    row->fp_space = g.range(0, 60) / 2.0f;
    row->fp_nonsp = g.range(0, 60) / 2.0f;
    row->pr_space = g.range(0, 60) / 2.0f;
    row->pr_nonsp = g.range(0, 60) / 2.0f;
    row->spacing = g.range(0, 100) / 2.0f;
    row->xheight = g.range(0, 100) / 4.0f;
    row->xheight_evidence = g.range(0, 30);
    row->ascrise = g.range(0, 40) / 4.0f;
    row->descdrop = -g.range(0, 40) / 4.0f;
    row->body_size = g.range(0, 100) / 4.0f;
    row->min_space = g.range(0, 30);
    row->max_nonspace = g.range(0, 30);
    row->space_threshold = g.range(0, 30);
    row->kern_size = g.range(0, 40) / 4.0f;
    row->space_size = g.range(0, 80) / 4.0f;
    row->baseline = random_spline(g);
    int cells = g.range(0, 3);
    ICOORDELT_IT cit(&row->char_cells);
    for (int j = 0; j < cells; ++j) {
      int cx = g.range(-50, 400);
      int cy = g.range(-50, 400);
      cit.add_to_end(new ICOORDELT(static_cast<TDimension>(cx), static_cast<TDimension>(cy)));
    }
    int reps_words = g.range(0, 2);
    WERD_IT wit(&row->rep_words);
    for (int j = 0; j < reps_words; ++j) {
      wit.add_to_end(new WERD);
    }
    final_lines.push_back(to_row_line(row));
    rows.push_back(row);
    rit.add_after_then_move(row);
    int kern = g.range(-3, 40);
    int space = g.range(-3, 80);
    ROW *r = new ROW(row, static_cast<int16_t>(kern), static_cast<int16_t>(space));
    row_lines.push_back(row_line(r));
  }
  emit(out, "to_rows_initial", initial);
  emit(out, "to_rows_final", final_lines);
  Lines in_list;
  TO_ROW_IT lit(row_list);
  for (lit.mark_cycle_pt(); !lit.cycled_list(); lit.forward()) {
    in_list.push_back(to_row_line(lit.data()));
  }
  emit(out, "to_rows_list", in_list);
  emit(out, "rows_from_to_rows", row_lines);
}

void block_stage(std::ostream &out, const std::vector<C_BLOB *> &blobs, Pix *grey, Pix *thr_half,
                 TO_ROW_LIST *row_list, int w, int h, Rng &g) {
  BLOCK *blk = new BLOCK("tb", true, 1, 8, 0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
  ICOORDELT_LIST *points = new ICOORDELT_LIST;
  ICOORDELT_IT pit(points);
  int pts[4][2] = {{0, 0}, {0, h}, {w, h}, {w, 0}};
  for (auto &p : pts) {
    pit.add_to_end(new ICOORDELT(static_cast<TDimension>(p[0]), static_cast<TDimension>(p[1])));
  }
  blk->pdblk.set_poly_block(new POLY_BLOCK(points, PT_FLOWING_TEXT));
  TO_BLOCK *tb = new TO_BLOCK(blk);
  TO_BLOCK empty;
  {
    Lines l;
    l.push_back(to_block_line(&empty, IdxMap()));
    emit(out, "tb_default", l);
  }
  std::vector<BLOBNBOX *> boxes = fresh_boxes(blobs, 4000, nullptr);
  int n = static_cast<int>(boxes.size());
  BLOBNBOX_LIST *lists[6] = {&tb->blobs,       &tb->underlines,  &tb->noise_blobs,
                             &tb->small_blobs, &tb->large_blobs, &tb->small_word_blobs};
  BLOBNBOX_IT its[6] = {BLOBNBOX_IT(lists[0]), BLOBNBOX_IT(lists[1]), BLOBNBOX_IT(lists[2]),
                        BLOBNBOX_IT(lists[3]), BLOBNBOX_IT(lists[4]), BLOBNBOX_IT(lists[5])};
  for (int i = 0; i < n; ++i) {
    int r = g.ri(10);
    int target = r == 0 ? 1 : (r <= 2 ? 2 : (r <= 4 ? 3 : (r == 5 ? 4 : (r == 6 ? 5 : 0))));
    its[target].add_to_end(boxes[i]);
  }
  IdxMap m = make_map(boxes);
  tb->pitch_decision = static_cast<PITCH_TYPE>(g.ri(7));
  tb->line_spacing = g.range(0, 100) / 2.0f;
  tb->max_blob_size = g.range(0, 100) / 2.0f;
  tb->baseline_offset = g.range(0, 100) / 4.0f;
  tb->xheight = g.range(0, 100) / 4.0f;
  tb->fixed_pitch = g.range(0, 100) / 4.0f;
  tb->kern_size = g.range(0, 100) / 4.0f;
  tb->space_size = g.range(0, 100) / 4.0f;
  tb->min_space = g.range(0, 30);
  tb->max_nonspace = g.range(0, 30);
  tb->fp_space = g.range(0, 100) / 4.0f;
  tb->fp_nonsp = g.range(0, 100) / 4.0f;
  tb->pr_space = g.range(0, 100) / 4.0f;
  tb->pr_nonsp = g.range(0, 100) / 4.0f;
  // The rows of the previous stage move into the block.
  {
    TO_ROW_IT src(row_list);
    TO_ROW_IT dest(tb->get_rows());
    while (!src.empty()) {
      TO_ROW *row = src.extract();
      src.forward();
      dest.add_to_end(row);
      if (tb->key_row == nullptr) {
        tb->key_row = row;
      }
    }
  }
  {
    Lines l;
    l.push_back(to_block_line(tb, m));
    emit(out, "tb_init", l);
  }
  // ReSetAndReFilterBlobs.
  int ls = g.range(8, 60);
  tb->line_size = static_cast<float>(ls);
  tb->ReSetAndReFilterBlobs();
  {
    Lines l;
    l.push_back(to_block_line(tb, m));
    for (int k = 0; k < 6; ++k) {
      std::vector<BLOBNBOX *> v = list_to_vector(lists[k]);
      l.push_back("list " + N(k) + " " + N(v.size()) + " " + hex64(hash_lines(bnb_lines(v, m))));
    }
    emit(out, "tb_refilter", l);
  }
  // DeleteUnownedNoise.
  for (int i = 0; i < n; ++i) {
    BLOBNBOX *b = boxes[i];
    int noise = g.ri(3);
    b->set_region_type(noise == 0 ? BRT_NOISE : BRT_UNKNOWN);
    int owned = g.ri(6);
    b->set_owner(owned == 0 ? kOwner : nullptr);
    set_random_neighbours(b, i, boxes, g);
  }
  tb->DeleteUnownedNoise();
  std::vector<BLOBNBOX *> survivors;
  for (int k = 0; k < 6; ++k) {
    std::vector<BLOBNBOX *> v = list_to_vector(lists[k]);
    survivors.insert(survivors.end(), v.begin(), v.end());
  }
  IdxMap m2 = make_map(survivors);
  {
    Lines l;
    l.push_back(to_block_line(tb, m2));
    emit(out, "tb_delete", l);
  }
  // ComputeEdgeOffsets on blobs, small_blobs and noise_blobs.
  tb->ComputeEdgeOffsets(Image(thr_half), Image(grey));
  {
    Lines l;
    uint64_t h1 = offsets_hash_of_boxes(list_to_vector(lists[0]));
    uint64_t h2 = offsets_hash_of_boxes(list_to_vector(lists[3]));
    uint64_t h3 = offsets_hash_of_boxes(list_to_vector(lists[2]));
    uint64_t h4 = offsets_hash_of_boxes(list_to_vector(lists[4]));
    l.push_back("edges " + hex64(h1) + " " + hex64(h2) + " " + hex64(h3) + " " + hex64(h4));
    emit(out, "tb_edges", l);
  }
  // Blobs with more than kMaxRotateSteps steps leave the lists before the rotation, like in the
  // single blob operations.
  {
    int pruned = 0;
    for (int k = 0; k < 5; ++k) {
      BLOBNBOX_IT it(lists[k]);
      for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
        BLOBNBOX *b = it.data();
        if (b->cblob() != nullptr && count_steps(b->cblob()->out_list()) > kMaxRotateSteps) {
          it.extract();
          ++pruned;
        }
      }
    }
    Lines l;
    l.push_back("pruned " + N(pruned));
    emit(out, "tb_prune", l);
  }
  // Rotation of everything.
  for (int step = 0; step < 2; ++step) {
    int which = g.ri(5);
    int steps = 0;
    for (int k = 0; k < 5; ++k) {
      BLOBNBOX_IT it(lists[k]);
      for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
        if (it.data()->cblob() != nullptr) {
          steps += count_steps(it.data()->cblob()->out_list());
        }
      }
    }
    Lines l;
    if (steps <= kMaxBlockRotateSteps) {
      tb->rotate(kRotations[which]);
      l.push_back("rotate " + N(which));
    } else {
      l.push_back("skipped " + N(which));
    }
    l.push_back(to_block_line(tb, m2));
    for (int k = 0; k < 6; ++k) {
      std::vector<BLOBNBOX *> v = list_to_vector(lists[k]);
      l.push_back("list " + N(k) + " " + N(v.size()) + " " + hex64(hash_lines(bnb_lines(v, m2))));
    }
    emit(out, "tb_rotate" + N(step), l);
  }
}

void run_image(std::ostream &out, const std::string &key, Pix *bin, uint64_t seed) {
  int w = pixGetWidth(bin);
  int h = pixGetHeight(bin);
  PDBLK blk(0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
  C_OUTLINE_LIST base;
  C_OUTLINE_IT it(&base);
  Image img(bin);
  block_edges(img, &blk, &it);
  int n_outlines = base.length();
  out << "I " << key << ' ' << w << ' ' << h << ' ' << n_outlines << '\n';
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0xABCDEF)};
  g.next();
  g.next();

  C_BLOB_LIST good;
  {
    C_OUTLINE_LIST ol;
    copy_outlines(&base, &ol);
    C_BLOB_LIST bad;
    C_BLOB_IT gi(&good);
    C_BLOB_IT bi(&bad);
    C_BLOB::ConstructBlobsFromOutlines(true, &ol, &gi, &bi);
  }
  std::vector<C_BLOB *> blobs;
  {
    C_BLOB_IT bit(&good);
    for (bit.mark_cycle_pt(); !bit.cycled_list(); bit.forward()) {
      blobs.push_back(bit.data());
    }
  }
  int n = static_cast<int>(blobs.size());
  out << "blobs " << n << '\n';
  if (n == 0) {
    out << "ENDIMAGE\n";
    return;
  }

  // BLOBNBOX(C_BLOB*) for every blob.
  std::vector<BLOBNBOX *> boxes;
  for (C_BLOB *blob : blobs) {
    boxes.push_back(new BLOBNBOX(blob));
  }
  emit(out, "bnb_new", bnb_lines(boxes, make_map(boxes)));
  setters_stage(out, boxes, g);
  queries_stage(out, boxes, g);
  ops_stage(out, blobs, g);
  chop_stage(out, blobs, g);
  lists_stage(out, blobs, g);
  Pix *grey = make_grey(bin);
  Pix *thr_half = make_thresholds(w, h, 2);
  Pix *thr_same = make_thresholds(w, h, 1);
  edges_stage(out, blobs, grey, thr_half, thr_same);
  functions_stage(out, blobs, g);
  TO_ROW_LIST row_list;
  rows_stage(out, blobs, g, &row_list);
  block_stage(out, blobs, grey, thr_half, &row_list, w, h, g);
  pixDestroy(&grey);
  pixDestroy(&thr_half);
  pixDestroy(&thr_same);
  out << "ENDIMAGE\n";
}

// ---- standalone cases -------------------------------------------------------------------------------

void run_standalone(std::ostream &out) {
  // The enum helpers.
  {
    Lines l;
    std::string types;
    for (int t = 0; t < BRT_COUNT; ++t) {
      BlobRegionType rt = static_cast<BlobRegionType>(t);
      types += " " + N(t) + ":" + B(BLOBNBOX::IsTextType(rt)) + B(BLOBNBOX::IsImageType(rt)) +
               B(BLOBNBOX::IsLineType(rt)) + B(BLOBNBOX::UnMergeableType(rt));
    }
    l.push_back("types" + types);
    std::string dirs;
    for (int d = 0; d < BND_COUNT; ++d) {
      dirs += " " + N(DirOtherWay(static_cast<BlobNeighbourDir>(d)));
    }
    l.push_back("dirs" + dirs);
    std::string dom;
    for (int a = 0; a < BTFT_COUNT; ++a) {
      for (int b = 0; b < BTFT_COUNT; ++b) {
        dom += DominatesInMerge(static_cast<BlobTextFlowType>(a), static_cast<BlobTextFlowType>(b))
                   ? "1"
                   : "0";
      }
    }
    l.push_back("dominates " + dom);
    emit(out, "enum_helpers", l);
  }
  // Default objects.
  {
    Lines l;
    BLOBNBOX d;
    l.push_back(bnb_line(&d, IdxMap()));
    TO_ROW r;
    l.push_back(to_row_line(&r));
    // A default QSPLINE has no arrays and cannot be copied (upstream reads a null pointer).
    int sxs[2] = {3, 90};
    double scoef[3] = {0.0005, 0.25, 12.0};
    r.baseline = QSPLINE(1, sxs, scoef);
    ROW row(&r, 5, 9);
    l.push_back(row_line(&row));
    TO_BLOCK t;
    l.push_back(to_block_line(&t, IdxMap()));
    emit(out, "defaults", l);
  }
  // Exact TO_ROW arithmetic cases: constructor, add_blob, set_parallel_line.
  {
    Lines l;
    float tops[6] = {40.0f, 22.5f, 18.0f, 100.0f, 7.0f, 33.25f};
    float bottoms[6] = {10.0f, 20.0f, -3.5f, 90.0f, 6.0f, 30.0f};
    float sizes[4] = {12.0f, 25.0f, 60.0f, 3.0f};
    for (int a = 0; a < 6; ++a) {
      for (int s = 0; s < 4; ++s) {
        BLOBNBOX *b1 = new BLOBNBOX;
        TO_ROW row(b1, tops[a], bottoms[a], sizes[s]);
        std::string t = "ctor " + N(a) + " " + N(s) + " " + F(row.min_y()) + " " + F(row.max_y());
        for (int c = 0; c < 6; ++c) {
          row.add_blob(new BLOBNBOX, tops[c], bottoms[c], sizes[s]);
          t += " " + F(row.min_y()) + "," + F(row.max_y());
        }
        row.set_parallel_line(0.3f, 17.0f, 1.25f);
        t += " pl " + F(row.believability()) + " " + F(row.intercept());
        l.push_back(t);
      }
    }
    emit(out, "to_row_arithmetic", l);
  }
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("BLOBBOX_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir / "synthetic");
  std::ofstream out(out_dir / "blobbox-expected.txt");

  int images = 0;
  std::vector<Synthetic> synthetic = make_synthetic();
  uint64_t seed = 1;
  for (Synthetic &s : synthetic) {
    pixWrite((out_dir / "synthetic" / (s.name + ".pnm")).string().c_str(), s.bin, IFF_PNM);
    Pix *bin = pixRead((out_dir / "synthetic" / (s.name + ".pnm")).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot reread synthetic image " << s.name << '\n';
      return 1;
    }
    run_image(out, "synthetic/" + s.name + ".pnm", bin, seed++);
    ++images;
    pixDestroy(&bin);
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
    run_image(out, "binarize/" + name, bin, seed++);
    ++images;
    pixDestroy(&bin);
  }

  out << "STANDALONE\n";
  run_standalone(out);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
