// Native reference for textord/tordmain.cpp, textord/textord.cpp (the constructor and TextordPage up
// to the first stage that is ported later), textord/edgblob.cpp, textord/bbgrid.h (the parts that
// WordGrid uses) and ccmain/pagesegmain.cpp (RemoveEnclosingCircle). Everything is the real
// upstream code.
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped. Only method 0 is used.
//   OUT_DIR       receives tordmain-expected.txt and synthetic/<name>.pnm (the binary synthetic
//                 page images and the circle images). The managed test reads the same image files,
//                 so no image decoder difference can matter.
//
// For every image (the synthetic pages first, then the corpus pages) the harness runs, with an LCG
// that decides every random choice:
//   extract     extract_edges over a full-page block: the blobs and the rejected blobs, with the
//               default edges_* parameters and with three other sets (the old complexity count with
//               the children fix, the new outline complexity with small limits);
//   strokes     SetBlobStrokeWidth on every blob (the synthetic pages have blobs whose box is far
//               larger than the outline);
//   fc_*        Textord::find_components on several block sets (a block, a block with a text poly
//               block, with an image poly block, two blocks, three blocks of different kinds) and
//               with other textord_* parameters: every TO_BLOCK and its lists, bit by bit;
//   tp_*        the real Textord::TextordPage for the PSM modes of the non-auto path and for blocks
//               that AutoPageSeg made (to_blocks filled before): the stages that a later task ports
//               (make_rows, make_single_row, the BaselineDetect constructor) are replaced by
//               functions that stop the run (ld --wrap, see build.sh), so what is dumped is the
//               state at the first of them: find_components or filter_blobs, the edge offsets with
//               and without grey and thresholds images, the rotation of vertical text;
//   fnb         filter_noise_blobs and filter_blobs on boxes with random sizes (including empty
//               and tiny lists), with default and other parameters;
//   rows        rows and words built from copies of the page blobs: clean_small_noise_from_words,
//               row_is_noise with several x-heights and clean_noise_from_row, clean_noise_from_words,
//               tweak_row_baseline and cleanup_blocks (text blocks, image blocks with and without
//               rows, an empty block) with several parameter sets;
//   dia         TransferDiacriticsToBlockGroups (groups of blocks by rotation, non-text blocks, the
//               grids of WordWithBox) on those rows with small blobs of the page as diacritics.
// After the images: find_components on an image that is too wide or too tall, the BBGrid and
// GridSearch searches (full, radius, side, vertical, rectangle; unique mode; removal; Clear), the
// parameter defaults, and RemoveEnclosingCircle on the circle images.
//
// Output: "I <key> <w> <h>" starts an image, then sections. A section is
//   "S <name> <count> <hash>" followed by the lines of the section: all of them when there are at
//   most 40 (or when the environment variable TORDMAIN_FULL is set), otherwise the first 12 and the
//   last 4. The hash covers every line. The managed test (tests/Tesseract.Managed.Tests/Textord/
//   TordMainDifferentialTests.cs) repeats every operation and must write the identical lines; the
//   operations are mirrored there: keep both files in step.
#include "blobbox.h"
#include "ccstruct.h"
#include "coutln.h"
#include "crakedge.h"
#include "edgblob.h"
#include "edgloop.h"
#include "image.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "pageres.h"
#include "params.h"
#include "pdblock.h"
#include "points.h"
#include "polyblk.h"
#include "quadratc.h"
#include "quspline.h"
#include "ratngs.h"
#include "rect.h"
#include "scanedg.h"
#include "statistc.h"
#include "stepblob.h"
#include "textord.h"
#include "tordmain.h"
#include "tovars.h"
#include "unicharset.h"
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

// The stages that TextordPage calls after the blobs are sorted and that are ported later: the
// linker (ld --wrap) sends the calls here and the run stops (see run_tpage).
namespace {
struct StageReached {
  const char *stage;
};
}  // namespace

extern "C" {
float __wrap__ZN9tesseract9make_rowsENS_6ICOORDEPNS_13TO_BLOCK_LISTE(tesseract::ICOORD,
                                                                      tesseract::TO_BLOCK_LIST *) {
  throw StageReached{"make_rows"};
}
float __wrap__ZN9tesseract15make_single_rowEbPNS_8TO_BLOCKEPNS_13TO_BLOCK_LISTE(
    bool, tesseract::TO_BLOCK *, tesseract::TO_BLOCK_LIST *) {
  throw StageReached{"make_single_row"};
}
void __wrap__ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE(
    void *, int, const tesseract::FCOORD *, tesseract::TO_BLOCK_LIST *) {
  throw StageReached{"BaselineDetect"};
}
}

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


// ---- synthetic pages ----------------------------------------------------------------------------------------

// Draws the points of a line of the given thickness.
void draw_line(Pix *p, int x0, int y0, int x1, int y1, int thick) {
  int dx = x1 - x0;
  int dy = y1 - y0;
  int steps = std::max(std::abs(dx), std::abs(dy));
  for (int i = 0; i <= steps; ++i) {
    int x = x0 + (steps == 0 ? 0 : dx * i / steps);
    int y = y0 + (steps == 0 ? 0 : dy * i / steps);
    fill_rect(p, x, y, x + thick, y + thick, true);
  }
}

// A text-like page plus a long thin diagonal line and a large thin ring: blobs whose box is far
// larger than their outline (SetBlobStrokeWidth skips them).
Pix *make_special_page(int w, int h, uint64_t seed) {
  Pix *p = make_page(w, h, seed, true);
  draw_line(p, 5, 5, w - 6, h - 6, 1);
  int cx = w / 2;
  int cy = h / 2;
  int rad = std::min(w, h) / 2 - 4;
  for (int y = 0; y < h; ++y) {
    for (int x = 0; x < w; ++x) {
      int d2 = (x - cx) * (x - cx) + (y - cy) * (y - cy);
      if (d2 >= (rad - 1) * (rad - 1) && d2 <= rad * rad) {
        pixSetPixel(p, x, y, 1);
      }
    }
  }
  return p;
}

// Filled rectangles with 24 to 26 holes, the first few of them with an island: the number of descendants of the
// rectangle (the holes and the islands count) is 43 to 47, around edges_children_count_limit (45), the edge
// of count_children.
Pix *make_holes_page() {
  Pix *p = pixCreate(420, 220, 1);
  for (int r = 0; r < 15; ++r) {
    int total = 43 + r % 5;
    int holes = 24 + r / 5;
    int islands = total - holes;
    int x0 = 5 + (r % 5) * 82;
    int y0 = 5 + (r / 5) * 72;
    fill_rect(p, x0, y0, x0 + 76, y0 + 66, true);
    for (int n = 0; n < holes; ++n) {
      int hx = x0 + 4 + (n % 6) * 12;
      int hy = y0 + 4 + (n / 6) * 12;
      fill_rect(p, hx, hy, hx + 8, hy + 8, false);
      if (n < islands) {
        fill_rect(p, hx + 2, hy + 2, hx + 6, hy + 6, true);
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
  v.push_back({"page_special", make_special_page(320, 280, 15)});
  v.push_back({"page_large", make_page(900, 700, 16, false)});
  v.push_back({"page_holes", make_holes_page()});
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

// ---- dumps of blobs, blocks and rows ---------------------------------------------------------------

std::string bnb_short(const BLOBNBOX *b) {
  return "x " + box_text(b->bounding_box()) + " " + N(b->enclosed_area());
}

void emit_blobs(std::ostream &out, const std::string &name, BLOBNBOX_LIST *list) {
  std::vector<BLOBNBOX *> v = list_to_vector(list);
  emit(out, name, bnb_lines(v, make_map(v)));
}

uint64_t cblobs_hash(C_BLOB_LIST *list) {
  uint64_t h = kBasis;
  C_BLOB_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    mix(h, blob_hash(it.data()));
    TBOX b = it.data()->bounding_box();
    mix(h, b.left());
    mix(h, b.bottom());
    mix(h, b.right());
    mix(h, b.top());
  }
  return h;
}

std::string word_line(WERD *w) {
  std::ostringstream s;
  s << "W " << w->cblob_list()->length() << ' ' << hex64(cblobs_hash(w->cblob_list())) << ' '
    << w->rej_cblob_list()->length() << ' ' << hex64(cblobs_hash(w->rej_cblob_list())) << ' ';
  for (int f = 0; f <= static_cast<int>(W_INVERSE); ++f) {
    s << B(w->flag(static_cast<WERD_FLAGS>(f)));
  }
  s << ' ' << static_cast<int>(w->space()) << ' ' << box_text(w->bounding_box());
  return s.str();
}

// A block: its line, then every row and its words.
Lines block_lines(tesseract::BLOCK *blk) {
  Lines l;
  std::ostringstream s;
  s << "BK " << box_text(blk->pdblk.bounding_box()) << ' ' << blk->row_list()->length() << ' '
    << (blk->pdblk.poly_block() != nullptr ? static_cast<int>(blk->pdblk.poly_block()->isA()) : -1)
    << ' ' << blk->blob_list()->length() << ' ' << blk->reject_blobs()->length();
  l.push_back(s.str());
  ROW_IT ri(blk->row_list());
  for (ri.mark_cycle_pt(); !ri.cycled_list(); ri.forward()) {
    l.push_back(row_line(ri.data()));
    WERD_IT wi(ri.data()->word_list());
    for (wi.mark_cycle_pt(); !wi.cycled_list(); wi.forward()) {
      l.push_back(word_line(wi.data()));
    }
  }
  return l;
}

Lines blocks_lines(tesseract::BLOCK_LIST *blocks) {
  Lines l;
  BLOCK_IT bi(blocks);
  for (bi.mark_cycle_pt(); !bi.cycled_list(); bi.forward()) {
    Lines b = block_lines(bi.data());
    l.insert(l.end(), b.begin(), b.end());
  }
  return l;
}

std::string tb_line(TO_BLOCK *t) {
  std::ostringstream s;
  s << "TB " << F(t->line_spacing) << ' ' << F(t->line_size) << ' ' << F(t->max_blob_size) << ' '
    << t->blobs.length() << ' ' << t->underlines.length() << ' ' << t->noise_blobs.length() << ' '
    << t->small_blobs.length() << ' ' << t->large_blobs.length() << ' '
    << t->small_word_blobs.length();
  if (t->block != nullptr) {
    tesseract::BLOCK *b = t->block;
    s << " blk " << box_text(b->pdblk.bounding_box()) << ' '
      << (b->pdblk.poly_block() != nullptr ? static_cast<int>(b->pdblk.poly_block()->isA()) : -1)
      << ' ' << b->blob_list()->length() << ' ' << b->reject_blobs()->length() << " rr "
      << F(b->re_rotation().x()) << ',' << F(b->re_rotation().y()) << " cr "
      << F(b->classify_rotation().x()) << ',' << F(b->classify_rotation().y());
  }
  return s.str();
}

void dump_to_blocks(std::ostream &out, const std::string &tag, TO_BLOCK_LIST *tbs, bool offsets) {
  int idx = 0;
  TO_BLOCK_IT it(tbs);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward(), ++idx) {
    TO_BLOCK *t = it.data();
    std::string base = tag + ":tb" + N(idx);
    emit(out, base, Lines{tb_line(t)});
    emit_blobs(out, base + ":blobs", &t->blobs);
    emit_blobs(out, base + ":noise", &t->noise_blobs);
    emit_blobs(out, base + ":small", &t->small_blobs);
    emit_blobs(out, base + ":large", &t->large_blobs);
    if (offsets) {
      Lines l;
      BLOBNBOX_LIST *lists[3] = {&t->blobs, &t->small_blobs, &t->noise_blobs};
      for (BLOBNBOX_LIST *list : lists) {
        l.push_back(hex64(offsets_hash_of_boxes(list_to_vector(list))));
      }
      emit(out, base + ":offsets", l);
    }
  }
}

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

// A copy of a blob that the caller may modify.
C_BLOB *copy_blob(C_BLOB *b) {
  return C_BLOB::deep_copy(b);
}

std::vector<C_BLOB *> list_blobs(C_BLOB_LIST *list) {
  std::vector<C_BLOB *> v;
  C_BLOB_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    v.push_back(it.data());
  }
  return v;
}

// ---- find_components --------------------------------------------------------------------------------

const std::vector<Setting> kNoSettings;

// Textord and edge parameters that differ from the defaults.
const std::vector<Setting> kTextordSettings = {
    {"textord_max_noise_size", "4", "7"},          {"textord_noise_area_ratio", "0.5", "0.7"},
    {"textord_initialx_ile", "0.6", "0.75"},       {"textord_initialasc_ile", "0.8", "0.9"},
    {"textord_width_limit", "5", "8"},             {"textord_min_linesize", "1.1", "1.25"},
    {"textord_excess_blobsize", "1.5", "1.3"},     {"edges_use_new_outline_complexity", "1", "0"}};
const std::vector<Setting> kEdgeSettingsFix = {
    {"edges_children_fix", "1", "0"},         {"edges_children_count_limit", "12", "45"},
    {"edges_min_nonhole", "6", "12"},         {"edges_patharea_ratio", "20", "40"},
    {"edges_childarea", "0.4", "0.5"},        {"edges_boxarea", "0.7", "0.875"}};
const std::vector<Setting> kEdgeSettingsNew = {
    {"edges_use_new_outline_complexity", "1", "0"},   {"edges_max_children_per_outline", "3", "10"},
    {"edges_max_children_layers", "2", "5"},          {"edges_children_count_limit", "6", "45"},
    {"edges_children_per_grandchild", "3", "10"}};

// extract_edges of a block over the whole image, with the given parameters.
void run_extract(std::ostream &out, const std::string &name, const Pages &pg,
                 const std::vector<Setting> &settings) {
  CCStruct cc;
  Textord tx(&cc);
  apply_settings(cc, settings, true);
  tesseract::BLOCK *blk = full_block(pg.w, pg.h);
  extract_edges(pg.img, blk);
  Lines l;
  std::vector<C_BLOB *> good = list_blobs(blk->blob_list());
  std::vector<C_BLOB *> bad = list_blobs(blk->reject_blobs());
  for (C_BLOB *b : good) {
    l.push_back("G " + box_text(b->bounding_box()) + " " + hex64(blob_hash(b)));
  }
  for (C_BLOB *b : bad) {
    l.push_back("J " + box_text(b->bounding_box()) + " " + hex64(blob_hash(b)));
  }
  emit(out, name, l);
  apply_settings(cc, settings, false);
  delete blk;
}

// The kind of block set find_components runs on.
tesseract::BLOCK_LIST *make_blocks(int kind, int w, int h) {
  tesseract::BLOCK_LIST *blocks = new tesseract::BLOCK_LIST;
  BLOCK_IT it(blocks);
  TBOX all = mk_box(0, 0, w, h);
  if (kind == 3) {
    tesseract::BLOCK *left = new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w / 2),
                            static_cast<TDimension>(h));
    tesseract::BLOCK *right = new tesseract::BLOCK("", true, 0, 0, static_cast<TDimension>(w / 2), 0,
                             static_cast<TDimension>(w), static_cast<TDimension>(h));
    it.add_to_end(left);
    it.add_to_end(right);
    return blocks;
  }
  if (kind == 5) {
    tesseract::BLOCK *a = new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w / 3),
                         static_cast<TDimension>(h));
    a->pdblk.set_poly_block(new POLY_BLOCK(mk_box(0, 0, w / 3, h), PT_FLOWING_TEXT));
    tesseract::BLOCK *b = new tesseract::BLOCK("", true, 0, 0, static_cast<TDimension>(w / 3), 0,
                         static_cast<TDimension>(2 * w / 3), static_cast<TDimension>(h));
    b->pdblk.set_poly_block(new POLY_BLOCK(mk_box(w / 3, 0, 2 * w / 3, h), PT_FLOWING_IMAGE));
    tesseract::BLOCK *c = new tesseract::BLOCK("", true, 0, 0, static_cast<TDimension>(2 * w / 3), 0,
                         static_cast<TDimension>(w), static_cast<TDimension>(h));
    it.add_to_end(a);
    it.add_to_end(b);
    it.add_to_end(c);
    return blocks;
  }
  tesseract::BLOCK *blk = full_block(w, h);
  if (kind == 1) {
    blk->pdblk.set_poly_block(new POLY_BLOCK(all, PT_FLOWING_TEXT));
  } else if (kind == 2) {
    blk->pdblk.set_poly_block(new POLY_BLOCK(all, PT_FLOWING_IMAGE));
  }
  it.add_to_end(blk);
  return blocks;
}

void run_find_components(std::ostream &out, const std::string &name, const Pages &pg, int kind,
                         const std::vector<Setting> &settings) {
  CCStruct cc;
  Textord tx(&cc);
  apply_settings(cc, settings, true);
  tesseract::BLOCK_LIST *blocks = make_blocks(kind, pg.w, pg.h);
  TO_BLOCK_LIST tbs;
  tx.find_components(pg.img, blocks, &tbs);
  dump_to_blocks(out, name, &tbs, false);
  apply_settings(cc, settings, false);
}

// ---- TextordPage up to the first stage that the port does not have yet ---------------------------------

// The real TextordPage runs up to the first of the stages that are replaced by functions that stop the run.
void run_tpage(std::ostream &out, const std::string &name, const Pages &pg, PageSegMode psm,
               bool prefilled, bool use_grey, bool half_thresholds) {
  CCStruct cc;
  Textord tx(&cc);
  tesseract::BLOCK_LIST blocks;
  BLOCK_IT bit(&blocks);
  bit.add_to_end(full_block(pg.w, pg.h));
  TO_BLOCK_LIST tbs;
  if (prefilled) {
    tx.find_components(pg.img, &blocks, &tbs);
  }
  BLOBNBOX_LIST diacritic_blobs;
  float gradient = -7.0f;
  Image grey(use_grey ? pg.grey : nullptr);
  Image thr(use_grey ? (half_thresholds ? pg.thr_half : pg.thr_same) : nullptr);
  const char *stage = "none";
  try {
    tx.TextordPage(psm, FCOORD(1.0f, 0.0f), pg.w, pg.h, pg.img, thr, grey, false, &diacritic_blobs,
                   &blocks, &tbs, &gradient);
  } catch (const StageReached &s) {
    stage = s.stage;
  }
  emit(out, name, Lines{std::string("stage ") + stage + " " + F(gradient)});
  dump_to_blocks(out, name, &tbs, true);
}

// ---- strokes -------------------------------------------------------------------------------------

void run_strokes(std::ostream &out, const std::string &name, const Pages &pg,
                 const std::vector<C_BLOB *> &blobs) {
  Lines l;
  for (C_BLOB *blob : blobs) {
    BLOBNBOX b(blob);
    SetBlobStrokeWidth(pg.img, &b);
    l.push_back("S " + box_text(blob->bounding_box()) + " " + N(blob->perimeter()) + " " +
                F(b.horz_stroke_width()) + " " + F(b.vert_stroke_width()));
  }
  emit(out, name, l);
}

// ---- filter_noise_blobs and filter_blobs ------------------------------------------------------------

// n boxes on copies of random blobs of the pool, with random sizes and places.
std::vector<BLOBNBOX *> random_boxes(Rng g, int n, const std::vector<C_BLOB *> &pool) {
  std::vector<BLOBNBOX *> v;
  for (int i = 0; i < n && !pool.empty(); ++i) {
    BLOBNBOX *b = new BLOBNBOX(copy_blob(pool[g.ri(static_cast<int>(pool.size()))]));
    int h0 = g.range(8, 40);
    int roll = g.ri(10);
    int hh;
    if (roll == 0) {
      hh = g.range(1, 9);
    } else if (roll == 1) {
      hh = h0 * g.range(3, 8);
    } else {
      hh = h0 + g.range(-3, 3);
    }
    if (hh < 1) {
      hh = 1;
    }
    int ww = g.range(2, h0 * 2);
    if (g.ri(8) == 0) {
      ww = h0 * g.range(8, 14);
    }
    int left = g.range(0, 3000);
    int bottom = g.range(0, 3000);
    b->set_bounding_box(mk_box(left, bottom, left + ww, bottom + hh));
    v.push_back(b);
  }
  return v;
}

void run_filter_noise(std::ostream &out, const std::string &name, const std::vector<C_BLOB *> &pool,
                      uint64_t seed) {
  static const int kSizes[7] = {0, 1, 2, 7, 40, 150, 400};
  static const std::vector<Setting> kSettings = {
      {"textord_noise_area_ratio", "0.3", "0.7"}, {"textord_initialx_ile", "0.5", "0.75"},
      {"textord_initialasc_ile", "0.7", "0.9"},   {"textord_width_limit", "3", "8"},
      {"textord_max_noise_size", "10", "7"},      {"textord_min_linesize", "1.4", "1.25"}};
  for (int k = 0; k < 7; ++k) {
    Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x5151) + k};
    g.next();
    g.next();
    CCStruct cc;
    Textord tx(&cc);
    bool changed = k >= 4;
    if (changed) {
      apply_settings(cc, kSettings, true);
    }
    std::string base = name + ":fn" + N(k);
    {
      std::vector<BLOBNBOX *> boxes = random_boxes(g, kSizes[k], pool);
      BLOBNBOX_LIST src, noise, small, large;
      BLOBNBOX_IT it(&src);
      for (BLOBNBOX *b : boxes) {
        it.add_to_end(b);
      }
      float r = tx.filter_noise_blobs(&src, &noise, &small, &large);
      emit(out, base, Lines{F(r)});
      BLOBNBOX_LIST *lists[4] = {&src, &noise, &small, &large};
      const char *names[4] = {"src", "noise", "small", "large"};
      for (int i = 0; i < 4; ++i) {
        Lines l;
        BLOBNBOX_IT li(lists[i]);
        for (li.mark_cycle_pt(); !li.cycled_list(); li.forward()) {
          l.push_back(bnb_short(li.data()));
        }
        emit(out, base + ":" + names[i], l);
      }
    }
    {
      // filter_blobs on two TO_BLOCKs.
      std::vector<BLOBNBOX *> boxes = random_boxes(g, kSizes[k], pool);
      TO_BLOCK_LIST tbs;
      TO_BLOCK_IT ti(&tbs);
      TO_BLOCK *t1 = new TO_BLOCK;
      TO_BLOCK *t2 = new TO_BLOCK;
      BLOBNBOX_IT i1(&t1->blobs);
      BLOBNBOX_IT i2(&t2->blobs);
      for (size_t i = 0; i < boxes.size(); ++i) {
        if (i % 3 == 2) {
          i2.add_to_end(boxes[i]);
        } else {
          i1.add_to_end(boxes[i]);
        }
      }
      ti.add_to_end(t1);
      ti.add_to_end(t2);
      tx.filter_blobs(ICOORD(3000, 3000), &tbs, k % 2 == 0);
      TO_BLOCK_IT di(&tbs);
      int idx = 0;
      for (di.mark_cycle_pt(); !di.cycled_list(); di.forward(), ++idx) {
        TO_BLOCK *t = di.data();
        std::string b2 = base + ":fb" + N(idx);
        emit(out, b2, Lines{tb_line(t)});
        BLOBNBOX_LIST *lists[4] = {&t->blobs, &t->noise_blobs, &t->small_blobs, &t->large_blobs};
        const char *names[4] = {"blobs", "noise", "small", "large"};
        for (int i = 0; i < 4; ++i) {
          Lines l;
          BLOBNBOX_IT li(lists[i]);
          for (li.mark_cycle_pt(); !li.cycled_list(); li.forward()) {
            l.push_back(bnb_short(li.data()));
          }
          emit(out, b2 + ":" + names[i], l);
        }
      }
    }
    if (changed) {
      apply_settings(cc, kSettings, false);
    }
  }
}

// ---- rows and words built from the blobs of a page -----------------------------------------------------

// Rows of words from copies of pool[from, to): the sizes of rows and words, the x-height, the baseline
// spline and the word flags are drawn from g.
void build_rows(tesseract::BLOCK *blk, const std::vector<C_BLOB *> &pool, size_t from, size_t to, Rng &g) {
  static const float kScale[6] = {0.5f, 0.8f, 1.0f, 1.0f, 1.5f, 3.0f};
  ROW_IT row_it(blk->row_list());
  size_t pos = from;
  while (pos < to) {
    size_t rc = static_cast<size_t>(g.range(2, 14));
    if (pos + rc > to) {
      rc = to - pos;
    }
    std::vector<int> heights;
    int minl = 32767;
    int maxr = -32767;
    std::vector<int> bottoms;
    for (size_t i = pos; i < pos + rc; ++i) {
      TBOX b = pool[i]->bounding_box();
      heights.push_back(b.height());
      bottoms.push_back(b.bottom());
      minl = std::min<int>(minl, b.left());
      maxr = std::max<int>(maxr, b.right());
    }
    std::sort(heights.begin(), heights.end());
    std::sort(bottoms.begin(), bottoms.end());
    float xh_base = static_cast<float>(std::max(heights[heights.size() / 2], 1));
    float x_height = xh_base * kScale[g.ri(6)];
    int segs = g.range(1, 3);
    int32_t xs[4];
    xs[0] = minl;
    for (int i = 1; i < segs; ++i) {
      xs[i] = minl + (maxr - minl) * i / segs;
    }
    xs[segs] = maxr + 1;
    double co[9];
    for (int i = 0; i < segs; ++i) {
      co[i * 3] = g.ri(3) == 0 ? 1e-5 * g.range(-5, 5) : 0.0;
      co[i * 3 + 1] = static_cast<double>(static_cast<float>(g.range(-3, 3) * 0.002f));
      co[i * 3 + 2] = static_cast<double>(static_cast<float>(bottoms[bottoms.size() / 2] + g.range(-3, 3)));
    }
    int kern = g.range(1, 5);
    int space = g.range(5, 15);
    ROW *row = new ROW(segs, xs, co, x_height, x_height / 2.0f, x_height / 4.0f,
                       static_cast<int16_t>(kern), static_cast<int16_t>(space));
    WERD_IT word_it(row->word_list());
    size_t wp = pos;
    while (wp < pos + rc) {
      size_t wc = static_cast<size_t>(g.range(1, 5));
      if (wp + wc > pos + rc) {
        wc = pos + rc - wp;
      }
      C_BLOB_LIST bl;
      C_BLOB_IT bi(&bl);
      for (size_t i = wp; i < wp + wc; ++i) {
        bi.add_to_end(copy_blob(pool[i]));
      }
      WERD *w = new WERD(&bl, static_cast<uint8_t>(g.ri(3)), nullptr);
      if (g.ri(10) == 0) {
        w->set_flag(W_DONT_CHOP, true);
      }
      if (g.ri(10) == 0) {
        w->set_flag(W_REP_CHAR, true);
      }
      if (g.ri(3) == 0) {
        w->set_flag(W_FUZZY_NON, true);
      }
      word_it.add_to_end(w);
      wp += wc;
    }
    row->recalc_bounding_box();
    row_it.add_to_end(row);
    pos += rc;
  }
}

// Three blocks over the pool: a text block with rows, an image block without rows (and one with
// a single empty row, one with two rows of words) and an empty text block.
tesseract::BLOCK_LIST *build_blocks(int w, int h, const std::vector<C_BLOB *> &pool, Rng &g) {
  tesseract::BLOCK_LIST *blocks = new tesseract::BLOCK_LIST;
  BLOCK_IT it(blocks);
  size_t n = pool.size();
  tesseract::BLOCK *a = new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
  a->pdblk.set_poly_block(new POLY_BLOCK(mk_box(0, 0, w, h), PT_FLOWING_TEXT));
  build_rows(a, pool, 0, n / 2, g);
  it.add_to_end(a);
  tesseract::BLOCK *img = new tesseract::BLOCK("", true, 0, 0, 5, 5, static_cast<TDimension>(w / 2),
                         static_cast<TDimension>(h / 2));
  img->pdblk.set_poly_block(new POLY_BLOCK(mk_box(5, 5, w / 2, h / 2), PT_FLOWING_IMAGE));
  it.add_to_end(img);
  tesseract::BLOCK *img1 = new tesseract::BLOCK("", true, 0, 0, 7, 9, static_cast<TDimension>(w / 3),
                          static_cast<TDimension>(h / 3));
  img1->pdblk.set_poly_block(new POLY_BLOCK(mk_box(7, 9, w / 3, h / 3), PT_HORZ_LINE));
  {
    int32_t xs[2] = {7, 20};
    double co[3] = {0.0, 0.0, 9.0};
    ROW_IT ri(img1->row_list());
    ri.add_to_end(new ROW(1, xs, co, 5.0f, 2.0f, 1.0f, 1, 4));
  }
  it.add_to_end(img1);
  tesseract::BLOCK *b = new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
  build_rows(b, pool, n / 2, n, g);
  it.add_to_end(b);
  tesseract::BLOCK *empty = new tesseract::BLOCK("", true, 0, 0, 0, 0, 10, 10);
  it.add_to_end(empty);
  return blocks;
}

std::vector<ROW *> all_rows(tesseract::BLOCK_LIST *blocks) {
  std::vector<ROW *> v;
  BLOCK_IT bi(blocks);
  for (bi.mark_cycle_pt(); !bi.cycled_list(); bi.forward()) {
    ROW_IT ri(bi.data()->row_list());
    for (ri.mark_cycle_pt(); !ri.cycled_list(); ri.forward()) {
      v.push_back(ri.data());
    }
  }
  return v;
}

void run_rows(std::ostream &out, const std::string &name, int w, int h,
              const std::vector<C_BLOB *> &pool, uint64_t seed) {
  // At most this many blobs: the dumps of the whole page are large.
  std::vector<C_BLOB *> sub(pool.begin(), pool.begin() + std::min<size_t>(pool.size(), 1200));
  const std::vector<Setting> kHfract = {{"textord_noise_hfract", "0.1", "0.015625"}};
  const std::vector<Setting> kStrict = {{"textord_noise_sizelimit", "0.8", "0.5"},
                                        {"textord_noise_normratio", "0.7", "2"},
                                        {"textord_noise_sncount", "3", "1"},
                                        {"textord_noise_sizefraction", "5", "10"},
                                        {"textord_noise_translimit", "6", "16"}};
  for (int c = 0; c < 4; ++c) {
    std::string base = name + ":rc" + N(c);
    uint64_t s0 = seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x7777) + c;
    CCStruct cc;
    Textord tx(&cc);
    const std::vector<Setting> &settings = (c % 2 == 0) ? kHfract : kStrict;
    apply_settings(cc, settings, true);
    // clean_small_noise_from_words on every row.
    {
      Rng g{s0};
      g.next();
      g.next();
      tesseract::BLOCK_LIST *blocks = build_blocks(w, h, sub, g);
      emit(out, base + ":small0", blocks_lines(blocks));
      for (ROW *r : all_rows(blocks)) {
        tx.clean_small_noise_from_words(r);
      }
      emit(out, base + ":small", blocks_lines(blocks));
    }
    // row_is_noise with several x-heights and clean_noise_from_row.
    {
      Rng g{s0};
      g.next();
      g.next();
      tesseract::BLOCK_LIST *blocks = build_blocks(w, h, sub, g);
      Lines l;
      for (ROW *r : all_rows(blocks)) {
        std::string t = "N";
        const float mult[5] = {0.4f, 0.7f, 1.0f, 1.6f, 2.5f};
        for (float m : mult) {
          t += " " + B(tx.row_is_noise(r, r->x_height() * m));
        }
        t += " " + B(tx.clean_noise_from_row(r));
        l.push_back(t);
      }
      emit(out, base + ":noise", l);
    }
    // clean_noise_from_words.
    {
      Rng g{s0};
      g.next();
      g.next();
      tesseract::BLOCK_LIST *blocks = build_blocks(w, h, sub, g);
      for (ROW *r : all_rows(blocks)) {
        tx.clean_noise_from_words(r);
      }
      emit(out, base + ":words", blocks_lines(blocks));
    }
    // tweak_row_baseline.
    {
      const double kShift[4][2] = {{0.3, 0.2}, {0.0, 0.0}, {1.0, 0.5}, {0.5, 9.99}};
      for (int t = 0; t < 4; ++t) {
        Rng g{s0};
        g.next();
        g.next();
        tesseract::BLOCK_LIST *blocks = build_blocks(w, h, sub, g);
        for (ROW *r : all_rows(blocks)) {
          tweak_row_baseline(r, kShift[t][0], kShift[t][1]);
        }
        emit(out, base + ":tweak" + N(t), blocks_lines(blocks));
      }
    }
    apply_settings(cc, settings, false);
  }
  // cleanup_blocks with several parameter sets.
  struct Case {
    bool clean_noise;
    std::vector<Setting> settings;
  };
  const std::vector<Case> cases = {
      {true, {}},
      {false, {}},
      {true, {{"textord_noise_rejrows", "0", "1"}, {"textord_blshift_maxshift", "0.3", "0"},
              {"textord_blshift_xfraction", "0.2", "9.99"}}},
      {true, {{"textord_noise_rejwords", "0", "1"}, {"textord_blshift_maxshift", "-1", "0"}}},
      {true, {{"textord_noise_sizelimit", "0.8", "0.5"}, {"textord_noise_normratio", "0.7", "2"},
              {"textord_blshift_maxshift", "0.5", "0"}, {"textord_blshift_xfraction", "0.1", "9.99"},
              {"textord_noise_hfract", "0.1", "0.015625"}}},
      {true, {{"textord_no_rejects", "1", "0"}, {"textord_noise_hfract", "0.1", "0.015625"}}},
  };
  for (size_t c = 0; c < cases.size(); ++c) {
    Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x8888)};
    g.next();
    g.next();
    CCStruct cc;
    Textord tx(&cc);
    apply_settings(cc, cases[c].settings, true);
    tesseract::BLOCK_LIST *blocks = build_blocks(w, h, sub, g);
    tx.cleanup_blocks(cases[c].clean_noise, blocks);
    emit(out, name + ":cb" + N(static_cast<long long>(c)), blocks_lines(blocks));
    apply_settings(cc, cases[c].settings, false);
  }
}

// ---- TransferDiacriticsToBlockGroups ----------------------------------------------------------------------

void run_diacritics(std::ostream &out, const std::string &name, int w, int h,
                    const std::vector<C_BLOB *> &pool, uint64_t seed) {
  std::vector<int> heights;
  for (C_BLOB *b : pool) {
    heights.push_back(b->bounding_box().height());
  }
  if (heights.empty()) {
    return;
  }
  std::sort(heights.begin(), heights.end());
  int thr = heights[heights.size() / 2] / 2;
  std::vector<C_BLOB *> big;
  std::vector<C_BLOB *> small;
  for (C_BLOB *b : pool) {
    if (b->bounding_box().height() > thr) {
      big.push_back(b);
    } else {
      small.push_back(b);
    }
  }
  if (big.size() > 900) {
    big.resize(900);
  }
  if (small.size() > 400) {
    small.resize(400);
  }
  static const FCOORD kRot[6] = {FCOORD(1.0f, 0.0f), FCOORD(0.0f, 1.0f),  FCOORD(0.0f, -1.0f),
                                 FCOORD(-1.0f, 0.0f), FCOORD(1.0f, 0.003f), FCOORD(0.003f, 1.0f)};
  for (int c = 0; c < 4; ++c) {
    Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x9999) + c};
    g.next();
    g.next();
    CCStruct cc;
    Textord tx(&cc);
    tesseract::BLOCK_LIST blocks;
    BLOCK_IT bit(&blocks);
    int nblocks = g.range(2, 4);
    size_t per = big.size() / nblocks;
    for (int bk = 0; bk < nblocks; ++bk) {
      int margin = g.range(0, 30);
      tesseract::BLOCK *blk = new tesseract::BLOCK("", true, 0, 0, static_cast<TDimension>(std::max(0, bk * w / nblocks - margin)),
                             0, static_cast<TDimension>(std::min(32000, (bk + 1) * w / nblocks + margin)),
                             static_cast<TDimension>(h));
      if (g.ri(4) == 0) {
        blk->pdblk.set_poly_block(new POLY_BLOCK(blk->pdblk.bounding_box(), PT_FLOWING_IMAGE));
      } else if (g.ri(3) == 0) {
        blk->pdblk.set_poly_block(new POLY_BLOCK(blk->pdblk.bounding_box(), PT_HEADING_TEXT));
      }
      blk->set_xheight(g.range(4, 40));
      blk->set_re_rotation(kRot[g.ri(6)]);
      build_rows(blk, big, bk * per, (bk + 1) * per, g);
      bit.add_to_end(blk);
    }
    BLOBNBOX_LIST diac;
    BLOBNBOX_IT di(&diac);
    for (C_BLOB *b : small) {
      di.add_to_end(new BLOBNBOX(copy_blob(b)));
    }
    tx.TransferDiacriticsToBlockGroups(&diac, &blocks);
    Lines l;
    int idx = 0;
    BLOCK_IT bi(&blocks);
    for (bi.mark_cycle_pt(); !bi.cycled_list(); bi.forward()) {
      ROW_IT ri(bi.data()->row_list());
      for (ri.mark_cycle_pt(); !ri.cycled_list(); ri.forward()) {
        WERD_IT wi(ri.data()->word_list());
        for (wi.mark_cycle_pt(); !wi.cycled_list(); wi.forward(), ++idx) {
          WERD *wd = wi.data();
          if (wd->rej_cblob_list()->length() > 0) {
            l.push_back("D " + N(idx) + " " + N(wd->rej_cblob_list()->length()) + " " +
                        hex64(cblobs_hash(wd->rej_cblob_list())));
          }
        }
      }
    }
    l.push_back("words " + N(idx));
    emit(out, name + ":dia" + N(c), l);
  }
}

// ---- BBGrid and GridSearch -----------------------------------------------------------------------------------

void run_bbgrid(std::ostream &out) {
  static const int kGridSizes[6] = {20, 50, 100, 37, 300, 16};
  const int W = 1000;
  const int H = 800;
  for (int sc = 0; sc < 6; ++sc) {
    Rng g{UINT64_C(0xB0B0) + sc * UINT64_C(7919)};
    g.next();
    g.next();
    int n = 20 + g.ri(80);
    std::vector<WordWithBox *> boxes;
    std::unordered_map<const WordWithBox *, int> idx;
    for (int i = 0; i < n; ++i) {
      int l = g.range(0, W - 5);
      int b = g.range(0, H - 5);
      int w = g.range(3, 120);
      int h = g.range(3, 60);
      TBOX bx = mk_box(l, b, std::min(l + w, W + 50), std::min(b + h, H + 50));
      C_BLOB_LIST bl;
      C_BLOB_IT bi(&bl);
      bi.add_after_then_move(C_BLOB::FakeBlob(bx));
      WERD *wd = new WERD(&bl, 0, nullptr);
      WordWithBox *wb = new WordWithBox(wd);
      idx[wb] = i;
      boxes.push_back(wb);
    }
    WordGrid grid(kGridSizes[sc], ICOORD(0, 0), ICOORD(W, H));
    Lines info;
    info.push_back("grid " + N(grid.gridwidth()) + " " + N(grid.gridheight()) + " " +
                   N(grid.gridsize()));
    for (WordWithBox *wb : boxes) {
      bool hs = g.ri(2) != 0;
      bool vs = g.ri(2) != 0;
      grid.InsertBBox(hs, vs, wb);
    }
    grid.AssertNoDuplicates();
    emit(out, "bbgrid" + N(sc) + ":init", info);

    auto run = [&](GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> &s, int kind, bool flag,
                   bool remove_third) {
      uint64_t h = kBasis;
      int count = 0;
      for (;;) {
        WordWithBox *r = nullptr;
        switch (kind) {
          case 0: r = s.NextFullSearch(); break;
          case 1: r = s.NextRadSearch(); break;
          case 2: r = s.NextSideSearch(flag); break;
          case 3: r = s.NextVerticalSearch(flag); break;
          default: r = s.NextRectSearch(); break;
        }
        if (r == nullptr) {
          break;
        }
        ++count;
        mix(h, idx[r]);
        mix(h, s.GridX());
        mix(h, s.GridY());
        if (kind == 0) {
          mix(h, s.ReturnedSeedElement() ? 1 : 0);
        }
        if (remove_third && count % 3 == 0) {
          s.RemoveBBox();
          mix(h, 99);
        }
        if (count > 5000) {
          break;
        }
      }
      return N(count) + " " + hex64(h);
    };

    Lines l;
    {
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s(&grid);
      s.StartFullSearch();
      l.push_back("full " + run(s, 0, false, false));
    }
    for (int q = 0; q < 12; ++q) {
      int x0 = g.range(0, W);
      int y0 = g.range(0, H);
      int x1 = x0 + g.range(0, 300);
      int y1 = y0 + g.range(0, 200);
      bool uniq = g.ri(2) != 0;
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s(&grid);
      s.SetUniqueMode(uniq);
      s.StartRectSearch(mk_box(x0, y0, x1, y1));
      l.push_back("rect " + N(x0) + " " + N(y0) + " " + N(x1) + " " + N(y1) + " " + B(uniq) + " " +
                  run(s, 4, false, false));
      l.push_back("empty " + B(grid.RectangleEmpty(mk_box(x0, y0, x1, y1))));
    }
    for (int q = 0; q < 6; ++q) {
      int x = g.range(-20, W + 20);
      int y = g.range(-20, H + 20);
      int rad = g.range(0, 4);
      bool uniq = g.ri(2) != 0;
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s(&grid);
      s.SetUniqueMode(uniq);
      s.StartRadSearch(x, y, rad);
      l.push_back("rad " + N(x) + " " + N(y) + " " + N(rad) + " " + B(uniq) + " " +
                  run(s, 1, false, false));
    }
    for (int q = 0; q < 8; ++q) {
      int x = g.range(0, W);
      int ymin = g.range(0, H);
      int ymax = ymin + g.range(0, 120);
      bool rtl = g.ri(2) != 0;
      bool uniq = g.ri(2) != 0;
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s(&grid);
      s.SetUniqueMode(uniq);
      s.StartSideSearch(x, ymin, ymax);
      l.push_back("side " + N(x) + " " + N(ymin) + " " + N(ymax) + " " + B(rtl) + B(uniq) + " " +
                  run(s, 2, rtl, false));
    }
    for (int q = 0; q < 8; ++q) {
      int xmin = g.range(0, W);
      int xmax = xmin + g.range(0, 150);
      int y = g.range(0, H);
      bool ttb = g.ri(2) != 0;
      bool uniq = g.ri(2) != 0;
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s(&grid);
      s.SetUniqueMode(uniq);
      s.StartVerticalSearch(xmin, xmax, y);
      l.push_back("vert " + N(xmin) + " " + N(xmax) + " " + N(y) + " " + B(ttb) + B(uniq) + " " +
                  run(s, 3, ttb, false));
    }
    // Removal through the search.
    {
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s(&grid);
      s.StartFullSearch();
      l.push_back("fullrm " + run(s, 0, false, true));
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s2(&grid);
      s2.StartFullSearch();
      l.push_back("full2 " + run(s2, 0, false, false));
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s3(&grid);
      s3.StartRectSearch(mk_box(0, 0, W, H));
      l.push_back("rectrm " + run(s3, 4, false, true));
      s3.RepositionIterator();
      grid.AssertNoDuplicates();
    }
    // RemoveBBox of the grid, then Clear.
    {
      int removed = 0;
      for (size_t i = 0; i < boxes.size(); i += 4) {
        grid.RemoveBBox(boxes[i]);
        ++removed;
      }
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s(&grid);
      s.StartFullSearch();
      l.push_back("removed " + N(removed) + " " + run(s, 0, false, false));
      grid.Clear();
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s2(&grid);
      s2.StartFullSearch();
      l.push_back("cleared " + run(s2, 0, false, false));
    }
    // InsertPixPtBBox on a small pix.
    {
      int pw = std::min(grid.gridwidth() - 1, 5);
      int ph = std::min(grid.gridheight() - 1, 4);
      Pix *p = pixCreate(pw, ph, 1);
      for (int y = 0; y < ph; ++y) {
        for (int x = 0; x < pw; ++x) {
          pixSetPixel(p, x, y, (x * 3 + y * 5) % 3 == 0 ? 1 : 0);
        }
      }
      grid.InsertPixPtBBox(1, 1, Image(p), boxes[0]);
      grid.InsertPixPtBBox(0, 0, Image(p), boxes[1]);
      GridSearch<WordWithBox, WordWithBox_CLIST, WordWithBox_C_IT> s(&grid);
      s.StartRectSearch(mk_box(0, 0, W, H));
      l.push_back("pix " + run(s, 4, false, false));
      pixDestroy(&p);
    }
    emit(out, "bbgrid" + N(sc) + ":search", l);
  }
}


// ---- CleanupSingleRowResult --------------------------------------------------------------------------------------

// Page results of blocks with several rows of words; every word gets a best choice with a random
// certainty (with ties), and the single row result is cleaned up.
void run_cleanup_single(std::ostream &out) {
  static const PageSegMode kModes[7] = {PSM_SINGLE_LINE, PSM_SINGLE_WORD, PSM_AUTO,       PSM_SPARSE_TEXT,
                                        PSM_SINGLE_BLOCK, PSM_RAW_LINE,   PSM_SINGLE_CHAR};
  UNICHARSET us;
  for (int sc = 0; sc < 28; ++sc) {
    Rng g{UINT64_C(0xC1EA) + sc * UINT64_C(131)};
    g.next();
    g.next();
    CCStruct cc;
    Textord tx(&cc);
    PageSegMode psm = kModes[sc % 7];
    tesseract::BLOCK_LIST blocks;
    tesseract::BLOCK_IT bit(&blocks);
    int nb = g.range(1, 3);
    for (int b = 0; b < nb; ++b) {
      tesseract::BLOCK *blk = new tesseract::BLOCK("", true, 0, 0, 0, static_cast<TDimension>(b * 100), 200,
                                                   static_cast<TDimension>(b * 100 + 90));
      ROW_IT ri(blk->row_list());
      int nr = g.range(1, 5);
      for (int r = 0; r < nr; ++r) {
        int32_t xs[2] = {0, 200};
        double co[3] = {0.0, 0.0, static_cast<double>(b * 100 + r * 15)};
        ROW *row = new ROW(1, xs, co, 10.0f, 3.0f, 3.0f, 1, 5);
        WERD_IT wi(row->word_list());
        int nw = g.range(1, 3);
        for (int w = 0; w < nw; ++w) {
          C_BLOB_LIST bl;
          C_BLOB_IT bi(&bl);
          int x = 5 + w * 40;
          bi.add_after_then_move(C_BLOB::FakeBlob(mk_box(x, b * 100 + r * 15, x + 20, b * 100 + r * 15 + 10)));
          wi.add_to_end(new WERD(&bl, 0, nullptr));
        }
        row->recalc_bounding_box();
        ri.add_to_end(row);
      }
      bit.add_to_end(blk);
    }
    WERD_CHOICE *prev = nullptr;
    PAGE_RES *pr = new PAGE_RES(false, &blocks, &prev);
    PAGE_RES_IT it(pr);
    for (it.restart_page(); it.word() != nullptr; it.forward()) {
      WERD_CHOICE *wc = new WERD_CHOICE(&us);
      // Every second set of seven modes has the same certainty everywhere: the rows tie.
      if ((sc / 7) % 2 == 1) {
        wc->set_certainty(-2.5f);
      } else {
        wc->set_certainty(-static_cast<float>(g.range(0, 40)) / 4.0f);
      }
      it.word()->best_choice = wc;
    }
    Lines l;
    auto dump = [&](const char *when) {
      PAGE_RES_IT di(pr);
      ROW_RES *last_row = nullptr;
      int row_idx = -1;
      std::string t = std::string(when) + " psm " + N(psm);
      Lines words;
      for (di.restart_page(); di.word() != nullptr; di.forward()) {
        if (di.row() != last_row) {
          last_row = di.row();
          ++row_idx;
        }
        words.push_back("w " + N(row_idx) + " " + F(di.word()->best_choice->certainty()));
      }
      l.push_back(t + " words " + N(static_cast<long long>(words.size())));
      l.insert(l.end(), words.begin(), words.end());
    };
    dump("before");
    tx.CleanupSingleRowResult(psm, pr);
    dump("after");
    emit(out, "cleanup" + N(sc), l);
  }
}

// ---- RemoveEnclosingCircle ---------------------------------------------------------------------------------------

// A page with a ring (or two rings) of the given radius and thickness around some glyph shapes.
Pix *make_circle_page(int w, int h, int radius, int thick, int gap_angle, int rings, int shapes,
                      uint64_t seed) {
  Pix *p = pixCreate(w, h, 1);
  int cx = w / 2;
  int cy = h / 2;
  for (int r = 0; r < rings; ++r) {
    int rad = radius - r * (thick + 6);
    for (int y = 0; y < h; ++y) {
      for (int x = 0; x < w; ++x) {
        int dx = x - cx;
        int dy = y - cy;
        int d2 = dx * dx + dy * dy;
        int lo = (rad - thick) * (rad - thick);
        int hi = rad * rad;
        if (rad > thick && d2 >= lo && d2 <= hi) {
          // A gap in the ring on the right side.
          bool gap = gap_angle > 0 && dx > 0 && std::abs(dy) < gap_angle;
          if (!gap) {
            pixSetPixel(p, x, y, 1);
          }
        }
      }
    }
  }
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x4242)};
  g.next();
  g.next();
  for (int i = 0; i < shapes; ++i) {
    int gw = g.range(4, 14);
    int gh = g.range(6, 18);
    int x0 = g.range(cx - radius / 2, cx + radius / 2 - gw);
    int y0 = g.range(cy - radius / 2, cy + radius / 2 - gh);
    fill_rect(p, x0, y0, x0 + gw, y0 + gh, true);
    if (gw > 6 && gh > 6) {
      fill_rect(p, x0 + 2, y0 + 2, x0 + gw - 2, y0 + gh - 2, false);
    }
  }
  return p;
}

struct CirclePage {
  std::string name;
  Pix *bin;
};

std::vector<CirclePage> make_circle_pages() {
  std::vector<CirclePage> v;
  v.push_back({"circle_plain", make_circle_page(200, 200, 90, 4, 0, 1, 12, 1)});
  v.push_back({"circle_thick", make_circle_page(240, 240, 110, 9, 0, 1, 20, 2)});
  v.push_back({"circle_gap", make_circle_page(200, 200, 90, 4, 8, 1, 12, 3)});
  v.push_back({"circle_double", make_circle_page(260, 260, 120, 4, 0, 2, 16, 4)});
  v.push_back({"circle_none", make_circle_page(200, 200, 0, 4, 0, 1, 30, 5)});
  v.push_back({"circle_small", make_circle_page(80, 80, 36, 3, 0, 1, 4, 6)});
  v.push_back({"circle_wide", make_circle_page(300, 150, 70, 5, 0, 1, 14, 7)});
  v.push_back({"circle_big", make_circle_page(420, 420, 200, 6, 0, 1, 40, 8)});
  return v;
}

std::string pix_summary(Pix *p) {
  if (p == nullptr) {
    return "null";
  }
  int w = pixGetWidth(p);
  int h = pixGetHeight(p);
  uint64_t hh = kBasis;
  int count = 0;
  for (int y = 0; y < h; ++y) {
    for (int x = 0; x < w; ++x) {
      l_uint32 v;
      pixGetPixel(p, x, y, &v);
      mix(hh, v);
      count += v != 0 ? 1 : 0;
    }
  }
  return N(w) + " " + N(h) + " " + N(count) + " " + hex64(hh);
}

// ---- the scenario of one image ---------------------------------------------------------------------------------------

void run_image(std::ostream &out, const std::string &key, Pix *bin, uint64_t seed) {
  Pages pg;
  pg.bin = bin;
  pg.img = Image(bin);
  pg.w = pixGetWidth(bin);
  pg.h = pixGetHeight(bin);
  pg.grey = make_grey(bin);
  pg.thr_half = make_thresholds(pg.w, pg.h, 2);
  pg.thr_same = make_thresholds(pg.w, pg.h, 1);
  out << "I " << key << ' ' << pg.w << ' ' << pg.h << '\n';

  // The outlines and blobs of the default extraction.
  tesseract::BLOCK *blk = full_block(pg.w, pg.h);
  extract_edges(pg.img, blk);
  std::vector<C_BLOB *> good = list_blobs(blk->blob_list());
  std::vector<C_BLOB *> bad = list_blobs(blk->reject_blobs());
  out << "blobs " << good.size() << ' ' << bad.size() << '\n';
  {
    Lines l;
    for (C_BLOB *b : good) {
      l.push_back("G " + box_text(b->bounding_box()) + " " + hex64(blob_hash(b)));
    }
    for (C_BLOB *b : bad) {
      l.push_back("J " + box_text(b->bounding_box()) + " " + hex64(blob_hash(b)));
    }
    emit(out, "extract", l);
  }
  run_extract(out, "extract_new", pg, kTextordSettings);
  run_extract(out, "extract_fix", pg, kEdgeSettingsFix);
  run_extract(out, "extract_cx", pg, kEdgeSettingsNew);
  run_strokes(out, "strokes_good", pg, good);
  run_strokes(out, "strokes_bad", pg, bad);

  run_find_components(out, "fc_plain", pg, 0, kNoSettings);
  run_find_components(out, "fc_text", pg, 1, kNoSettings);
  run_find_components(out, "fc_image", pg, 2, kNoSettings);
  run_find_components(out, "fc_two", pg, 3, kNoSettings);
  run_find_components(out, "fc_params", pg, 0, kTextordSettings);
  run_find_components(out, "fc_fix", pg, 0, kEdgeSettingsFix);
  run_find_components(out, "fc_cx", pg, 0, kEdgeSettingsNew);
  run_find_components(out, "fc_three", pg, 5, kNoSettings);

  run_tpage(out, "tp_block", pg, PSM_SINGLE_BLOCK, false, false, false);
  run_tpage(out, "tp_vert", pg, PSM_SINGLE_BLOCK_VERT_TEXT, false, true, true);
  run_tpage(out, "tp_line", pg, PSM_SINGLE_LINE, false, true, false);
  run_tpage(out, "tp_word", pg, PSM_SINGLE_WORD, false, false, false);
  run_tpage(out, "tp_char", pg, PSM_SINGLE_CHAR, false, true, true);
  run_tpage(out, "tp_raw", pg, PSM_RAW_LINE, false, false, false);
  run_tpage(out, "tp_auto", pg, PSM_AUTO, true, true, true);
  run_tpage(out, "tp_sparse", pg, PSM_SPARSE_TEXT, true, false, false);

  run_filter_noise(out, "fnb", good, seed);
  run_rows(out, "rows", pg.w, pg.h, good, seed);
  run_diacritics(out, "dia", pg.w, pg.h, good, seed);
  out << "ENDIMAGE\n";
  pixDestroy(&pg.grey);
  pixDestroy(&pg.thr_half);
  pixDestroy(&pg.thr_same);
}

// ---- standalone cases ----------------------------------------------------------------------------------------------------

void run_standalone(std::ostream &out) {
  // An image that is too wide: find_components returns at once.
  {
    CCStruct cc;
    Textord tx(&cc);
    Pix *wide = pixCreate(32768, 3, 1);
    tesseract::BLOCK_LIST blocks;
    BLOCK_IT bi(&blocks);
    bi.add_to_end(new tesseract::BLOCK("", true, 0, 0, 0, 0, 100, 3));
    TO_BLOCK_LIST tbs;
    tx.find_components(Image(wide), &blocks, &tbs);
    Pix *tall = pixCreate(3, 32768, 1);
    tx.find_components(Image(tall), &blocks, &tbs);
    emit(out, "toolarge", Lines{"to_blocks " + N(tbs.length())});
    pixDestroy(&wide);
    pixDestroy(&tall);
  }
  run_bbgrid(out);
  run_cleanup_single(out);
  // The global parameters of tovars.cpp.
  {
    Lines l;
    l.push_back("b " + B(textord_show_initial_words) + B(textord_blocksall_fixed) +
                B(textord_blocksall_prop) + B(textord_pitch_scalebigwords));
    l.push_back("i " + N(textord_dotmatrix_gap) + " " + N(textord_debug_block) + " " +
                N(textord_pitch_range) + " " + N(textord_words_veto_power));
    l.push_back("textord_wordstats_smooth_factor " + hex64(dbits(textord_wordstats_smooth_factor)));
    l.push_back("textord_words_maxspace " + hex64(dbits(textord_words_maxspace)));
    l.push_back("textord_words_default_maxspace " + hex64(dbits(textord_words_default_maxspace)));
    l.push_back("textord_words_default_minspace " + hex64(dbits(textord_words_default_minspace)));
    l.push_back("textord_words_min_minspace " + hex64(dbits(textord_words_min_minspace)));
    l.push_back("textord_words_default_nonspace " + hex64(dbits(textord_words_default_nonspace)));
    l.push_back("textord_words_initial_lower " + hex64(dbits(textord_words_initial_lower)));
    l.push_back("textord_words_initial_upper " + hex64(dbits(textord_words_initial_upper)));
    l.push_back("textord_words_minlarge " + hex64(dbits(textord_words_minlarge)));
    l.push_back("textord_words_pitchsd_threshold " + hex64(dbits(textord_words_pitchsd_threshold)));
    l.push_back("textord_words_def_fixed " + hex64(dbits(textord_words_def_fixed)));
    l.push_back("textord_words_def_prop " + hex64(dbits(textord_words_def_prop)));
    l.push_back("textord_pitch_rowsimilarity " + hex64(dbits(textord_pitch_rowsimilarity)));
    l.push_back("words_initial_lower " + hex64(dbits(words_initial_lower)));
    l.push_back("words_initial_upper " + hex64(dbits(words_initial_upper)));
    l.push_back("words_default_prop_nonspace " + hex64(dbits(words_default_prop_nonspace)));
    l.push_back("words_default_fixed_space " + hex64(dbits(words_default_fixed_space)));
    l.push_back("words_default_fixed_limit " + hex64(dbits(words_default_fixed_limit)));
    l.push_back("textord_words_definite_spread " + hex64(dbits(textord_words_definite_spread)));
    l.push_back("textord_spacesize_ratioprop " + hex64(dbits(textord_spacesize_ratioprop)));
    l.push_back("textord_fpiqr_ratio " + hex64(dbits(textord_fpiqr_ratio)));
    l.push_back("textord_max_pitch_iqr " + hex64(dbits(textord_max_pitch_iqr)));
    emit(out, "tovars", l);
  }
  // Parameter defaults of Textord.
  {
    CCStruct cc;
    Textord tx(&cc);
    Lines l;
    l.push_back("i " + N(tx.textord_max_noise_size) + " " + N(tx.textord_baseline_debug) + " " +
                N(tx.textord_noise_sizefraction) + " " + N(tx.textord_noise_translimit) + " " +
                N(tx.textord_noise_sncount) + " " + N(tx.tosp_debug_level) + " " +
                N(tx.tosp_enough_space_samples_for_median) + " " + N(tx.tosp_redo_kern_limit) + " " +
                N(tx.tosp_few_samples) + " " + N(tx.tosp_short_row) + " " + N(tx.tosp_sanity_method));
    l.push_back("d " + hex64(dbits(tx.textord_noise_area_ratio)) + " " +
                hex64(dbits(tx.textord_initialx_ile)) + " " + hex64(dbits(tx.textord_initialasc_ile)) +
                " " + hex64(dbits(tx.textord_noise_sizelimit)) + " " +
                hex64(dbits(tx.textord_noise_normratio)) + " " +
                hex64(dbits(tx.textord_noise_syfract)) + " " + hex64(dbits(tx.textord_noise_sxfract)) +
                " " + hex64(dbits(tx.textord_noise_hfract)) + " " +
                hex64(dbits(tx.textord_noise_rowratio)) + " " +
                hex64(dbits(tx.textord_blshift_maxshift)) + " " +
                hex64(dbits(tx.textord_blshift_xfraction)) + " " +
                hex64(dbits(tx.tosp_old_sp_kn_th_factor)) + " " + hex64(dbits(tx.tosp_narrow_fraction)) +
                " " + hex64(dbits(tx.tosp_narrow_aspect_ratio)) + " " +
                hex64(dbits(tx.tosp_wide_fraction)) + " " + hex64(dbits(tx.tosp_gap_factor)) + " " +
                hex64(dbits(tx.tosp_ignore_very_big_gaps)) + " " + hex64(dbits(tx.tosp_rep_space)) +
                " " + hex64(dbits(tx.tosp_pass_wide_fuzz_sp_to_context)));
    l.push_back("b " + B(tx.textord_no_rejects) + B(tx.textord_show_blobs) + B(tx.textord_show_boxes) +
                B(tx.textord_noise_rejwords) + B(tx.textord_noise_rejrows) + B(tx.textord_noise_debug) +
                B(tx.textord_single_height_mode) + B(tx.tosp_old_to_method) +
                B(tx.tosp_only_use_prop_rows) + B(tx.tosp_block_use_cert_spaces) +
                B(tx.tosp_fuzzy_limit_all) + B(tx.tosp_flip_fuzz_kn_to_sp) + B(tx.tosp_improve_thresh));
    l.push_back("c " + hex64(dbits(CCStruct::kDescenderFraction)) + " " +
                hex64(dbits(CCStruct::kXHeightFraction)) + " " + hex64(dbits(CCStruct::kAscenderFraction)) +
                " " + hex64(dbits(CCStruct::kXHeightCapRatio)));
    emit(out, "textord_params", l);
  }
}

}  // namespace

// RemoveEnclosingCircle is a static function of pagesegmain.cpp: the file is included here, so the
// real function is called (everything else in it is dropped by the linker, --gc-sections). It comes
// after the rest of the harness because colfind.h declares a global BLOCK_LIST, which would make
// the names of the harness ambiguous.
#include "pagesegmain.cpp"

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("TORDMAIN_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir / "synthetic");
  std::ofstream out(out_dir / "tordmain-expected.txt");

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
  std::vector<CirclePage> circles = make_circle_pages();
  for (CirclePage &c : circles) {
    std::string path = (out_dir / "synthetic" / (c.name + ".pnm")).string();
    pixWrite(path.c_str(), c.bin, IFF_PNM);
    Pix *bin = pixRead(path.c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot reread circle image " << c.name << '\n';
      return 1;
    }
    Image in(bin);
    Image res = RemoveEnclosingCircle(in);
    out << "CIRCLE synthetic/" << c.name << ".pnm " << pixGetWidth(bin) << ' ' << pixGetHeight(bin)
        << ' ' << pix_summary(res.pix_) << '\n';
    pixDestroy(&bin);
    pixDestroy(&c.bin);
  }
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
