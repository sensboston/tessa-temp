// Native reference for blobs, words, rows, blocks and paragraphs: ccstruct/stepblob.cpp, werd.cpp,
// ocrrow.cpp, ocrblock.cpp, ocrpara.cpp and quspline.cpp, on top of the outlines of
// textord/scanedg.cpp (block_edges). Everything is the real upstream code.
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped. Only method 0 is used.
//   OUT_DIR       receives werd-expected.txt and synthetic/<name>.pnm (the binary synthetic page
//                 images). The managed test reads the same image files, so no image decoder
//                 difference can matter.
//
// For every image the harness runs block_edges over the whole image, then builds, in this order:
//   blobs   ConstructBlobsFromOutlines (four variants), the C_BLOB(C_OUTLINE_LIST*) constructor,
//           sorting by x middle, single blob operations (move, rotate, edge offsets, render,
//           assignment, CheckInverseFlagAndDirection, FakeBlob);
//   words   groups of blobs (an LCG decides the sizes, the blanks, the flags and the inverse flags of
//           some outlines), then assignment, shallow_copy, move, join_on, copy_on,
//           ConstructFromSingleBlob, CleanNoise, GetNoiseOutlines, AddSelectedOutlines,
//           ConstructWerdWithNewBlobs;
//   rows    groups of words, ROW constructor with a spline, recalc_bounding_box, move, operator=;
//   blocks  groups of rows, BLOCK constructor and every operation of ocrblock.cpp, then
//           RefreshWordBlobsFromNewBlobs and ExtractBlobsFromSegmentation.
// After the end the harness runs the standalone cases: QSPLINE, ParagraphModel and a few exact cases.
//
// Output: "I <key> <w> <h> <outlines>" starts an image, then sections. A section is
//   "S <name> <count> <hash>" followed by the lines of the section: all of them when there are at
//   most 40 (or when the environment variable WERD_FULL is set), otherwise the first 12 and the last
//   4. The hash covers every line. The managed test (tests/Tesseract.Managed.Tests/CCStruct/
//   WerdDifferentialTests.cs) repeats every operation and must write the identical lines; the
//   operations are mirrored there: keep both files in step.
#include "blobbox.h"
#include "coutln.h"
#include "crakedge.h"
#include "edgloop.h"
#include "image.h"
#include "ocrblock.h"
#include "ocrpara.h"
#include "ocrrow.h"
#include "pdblock.h"
#include "points.h"
#include "polyblk.h"
#include "quadratc.h"
#include "quspline.h"
#include "rect.h"
#include "scanedg.h"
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
#include <vector>

using namespace tesseract;
namespace fs = std::filesystem;

namespace {

constexpr uint64_t kBasis = UINT64_C(14695981039346656037);
constexpr int kMaxRenderArea = 40000;
constexpr int kMaxRotateSteps = 3000;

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

uint64_t hash_str(const std::string &s) {
  uint64_t h = kBasis;
  for (unsigned char c : s) {
    mix(h, c);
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

std::string fc_text(const FCOORD &f) {
  return hex32(fbits(f.x())) + "," + hex32(fbits(f.y()));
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

int count_outlines(C_OUTLINE_LIST *list) {
  int n = 0;
  C_OUTLINE_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    ++n;
    n += count_outlines(it.data()->child());
  }
  return n;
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

uint64_t pix_hash(Pix *pix) {
  uint64_t h = kBasis;
  int w = pixGetWidth(pix);
  int hh = pixGetHeight(pix);
  mix(h, w);
  mix(h, hh);
  for (int y = 0; y < hh; ++y) {
    for (int x = 0; x < w; ++x) {
      l_uint32 v;
      pixGetPixel(pix, x, y, &v);
      mix(h, v);
    }
  }
  return h;
}

std::string blob_line(C_BLOB *blob) {
  std::ostringstream s;
  TBOX b = blob->bounding_box();
  int top = 0;
  std::string flags;
  C_OUTLINE_IT it(blob->out_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    ++top;
    if (flags.size() < 8) {
      flags += it.data()->flag(COUT_INVERSE) ? '1' : '0';
    }
  }
  s << "B " << box_text(b) << ' ' << blob->area() << ' ' << blob->perimeter() << ' '
    << blob->outer_area() << ' ' << blob->count_transitions(1) << ' ' << blob->count_transitions(3)
    << ' ' << top << ' ' << count_outlines(blob->out_list()) << ' ' << flags << ' '
    << blob->EstimateBaselinePosition() << ' ' << hex64(blob_hash(blob));
  return s.str();
}

Lines blob_lines(C_BLOB_LIST *list) {
  Lines lines;
  C_BLOB_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    lines.push_back(blob_line(it.data()));
  }
  return lines;
}

uint64_t blob_list_hash(C_BLOB_LIST *list) {
  uint64_t h = kBasis;
  C_BLOB_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    mix(h, static_cast<int64_t>(blob_hash(it.data())));
  }
  return h;
}

void copy_outlines(C_OUTLINE_LIST *src, C_OUTLINE_LIST *dest) {
  C_OUTLINE_IT from(src);
  C_OUTLINE_IT to(dest);
  for (from.mark_cycle_pt(); !from.cycled_list(); from.forward()) {
    to.add_to_end(C_OUTLINE::deep_copy(from.data()));
  }
}

void copy_blobs(C_BLOB_LIST *src, C_BLOB_LIST *dest) {
  C_BLOB_IT from(src);
  C_BLOB_IT to(dest);
  for (from.mark_cycle_pt(); !from.cycled_list(); from.forward()) {
    to.add_to_end(C_BLOB::deep_copy(from.data()));
  }
}

// ---- words ----------------------------------------------------------------------------------------

std::string word_line(WERD *w) {
  std::ostringstream s;
  uint64_t hc = kBasis;
  uint64_t hr = kBasis;
  C_BLOB_IT it(w->cblob_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    mix(hc, static_cast<int64_t>(blob_hash(it.data())));
  }
  C_BLOB_IT rit(w->rej_cblob_list());
  for (rit.mark_cycle_pt(); !rit.cycled_list(); rit.forward()) {
    mix(hr, static_cast<int64_t>(blob_hash(rit.data())));
  }
  s << "W " << static_cast<int>(w->space()) << ' ' << w->flags.to_ulong() << ' '
    << w->disp_flags.to_ulong() << ' ' << w->script_id() << " [" << w->text() << "] "
    << box_text(w->bounding_box()) << ' ' << box_text(w->true_bounding_box()) << ' '
    << box_text(w->restricted_bounding_box(false, false)) << ' '
    << box_text(w->restricted_bounding_box(false, true)) << ' '
    << box_text(w->restricted_bounding_box(true, false)) << ' ' << w->cblob_list()->length()
    << ' ' << w->rej_cblob_list()->length() << ' ' << hex64(hc) << ' ' << hex64(hr);
  return s.str();
}

uint64_t word_hash(WERD *w) {
  return hash_str(word_line(w));
}

Lines word_lines(const std::vector<WERD *> &words) {
  Lines lines;
  for (WERD *w : words) {
    lines.push_back(word_line(w));
  }
  return lines;
}

WERD *copy_word(WERD *w) {
  WERD *c = new WERD;
  *c = *w;
  return c;
}

// ---- rows -----------------------------------------------------------------------------------------

std::string spline_text(const QSPLINE &q) {
  std::ostringstream s;
  s << q.segments;
  for (int i = 0; i <= q.segments; ++i) {
    s << (i == 0 ? ":" : ",") << q.xcoords[i];
  }
  for (int i = 0; i < q.segments; ++i) {
    s << ' ' << hex64(dbits(q.quadratics[i].a)) << ',' << hex32(fbits(q.quadratics[i].b)) << ','
      << hex32(fbits(q.quadratics[i].c));
  }
  return s.str();
}

std::string row_line(ROW *r) {
  std::ostringstream s;
  TBOX b = r->bounding_box();
  uint64_t hw = kBasis;
  WERD_IT it(r->word_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    mix(hw, static_cast<int64_t>(word_hash(it.data())));
  }
  s << "R " << r->kern() << ' ' << r->space() << ' ' << box_text(b) << ' '
    << hex32(fbits(r->x_height())) << ' ' << hex32(fbits(r->ascenders())) << ' '
    << hex32(fbits(r->descenders())) << ' ' << hex32(fbits(r->body_size())) << ' ' << r->lmargin()
    << ' ' << r->rmargin() << ' ' << (r->has_drop_cap() ? 1 : 0) << ' '
    << (r->para() != nullptr ? 1 : 0) << ' ' << hex32(fbits(r->base_line(b.left()))) << ' '
    << hex32(fbits(r->base_line(b.right()))) << ' ' << hex32(fbits(r->base_line(b.x_middle())))
    << ' ' << box_text(r->restricted_bounding_box(false, false)) << ' '
    << box_text(r->restricted_bounding_box(true, true)) << ' ' << r->word_list()->length() << ' '
    << hex64(hw) << ' ' << spline_text(r->baseline);
  return s.str();
}

Lines row_lines(ROW_LIST *rows) {
  Lines lines;
  ROW_IT it(rows);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    lines.push_back(row_line(it.data()));
  }
  return lines;
}

// ---- blocks ---------------------------------------------------------------------------------------

std::string icoordelt_text(ICOORDELT_LIST *list) {
  std::ostringstream s;
  s << list->length();
  ICOORDELT_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    s << ' ' << it.data()->x() << ',' << it.data()->y();
  }
  return s.str();
}

std::string block_line(BLOCK *b) {
  std::ostringstream s;
  uint64_t hr = hash_lines(row_lines(b->row_list()));
  s << "K [" << b->name() << "] " << (b->prop() ? 1 : 0) << ' ' << b->kern() << ' ' << b->space()
    << ' ' << b->fixed_pitch() << ' ' << b->font() << ' ' << b->x_height() << ' '
    << hex32(fbits(b->cell_over_xheight())) << ' ' << (b->right_to_left() ? 1 : 0) << ' '
    << box_text(b->pdblk.bounding_box()) << " L " << icoordelt_text(&b->pdblk.leftside) << " R "
    << icoordelt_text(&b->pdblk.rightside) << " P ";
  POLY_BLOCK *poly = b->pdblk.poly_block();
  if (poly == nullptr) {
    s << "-";
  } else {
    s << static_cast<int>(poly->isA()) << ' ' << box_text(*poly->bounding_box()) << ' '
      << icoordelt_text(poly->points());
  }
  s << " rot " << fc_text(b->re_rotation()) << ' ' << fc_text(b->classify_rotation()) << ' '
    << fc_text(b->skew()) << " med " << b->median_size().x() << ',' << b->median_size().y()
    << " n " << b->row_list()->length() << ' ' << b->para_list()->length() << ' '
    << b->blob_list()->length() << ' ' << b->reject_blobs()->length() << ' ' << hex64(hr)
    << " tb " << box_text(b->restricted_bounding_box(false, false)) << ' '
    << box_text(b->restricted_bounding_box(true, true));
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
  v.push_back({"page_small", make_page(120, 90, 1, false)});
  v.push_back({"page_mid", make_page(300, 220, 2, false)});
  v.push_back({"page_wide", make_page(640, 160, 3, false)});
  v.push_back({"page_inverse", make_page(260, 200, 4, true)});
  v.push_back({"page_tall", make_page(180, 420, 5, true)});
  v.push_back({"page_large", make_page(900, 700, 6, false)});
  return v;
}

// ---- the scenario of one image --------------------------------------------------------------------

const FCOORD kRotations[5] = {FCOORD(0.0f, 1.0f), FCOORD(-1.0f, 0.0f), FCOORD(0.0f, -1.0f),
                              FCOORD(1.0f, 0.0f), FCOORD(0.8f, 0.6f)};

// Operations on single blobs: the first blobs of the list, one operation each.
void blob_operations(std::ostream &out, C_BLOB_LIST *list, Rng &g) {
  std::vector<C_BLOB *> blobs;
  C_BLOB_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    blobs.push_back(it.data());
  }
  int n = static_cast<int>(blobs.size());
  Lines lines;
  int count = std::min(n, 64);
  for (int k = 0; k < count; ++k) {
    int idx = (n / std::max(count, 1)) * k;
    C_BLOB *c = C_BLOB::deep_copy(blobs[idx]);
    int op = k % 8;
    std::string extra = "-";
    if (op == 0) {
      ICOORD vec = rnd_vec(g, -20, 20);
      c->move(vec);
    } else if (op == 1) {
      int which = g.ri(5);
      if (count_steps(c->out_list()) <= kMaxRotateSteps) {
        c->rotate(kRotations[which]);
        extra = "r" + N(which);
      }
    } else if (op == 2) {
      c->ComputeEdgeOffsets(0, nullptr);
      uint64_t h = kBasis;
      offsets_hash(c->out_list(), h);
      extra = hex64(h);
    } else if (op == 3) {
      TBOX b = c->bounding_box();
      if (static_cast<int64_t>(b.width()) * b.height() <= kMaxRenderArea) {
        Image p1 = c->render();
        Image p2 = c->render_outline();
        extra = (p1 != nullptr ? hex64(pix_hash(p1)) : std::string("n")) + "," +
                (p2 != nullptr ? hex64(pix_hash(p2)) : std::string("n"));
        p1.destroy();
        p2.destroy();
      }
    } else if (op == 4) {
      C_BLOB t;
      t = *c;
      delete c;
      c = C_BLOB::deep_copy(&t);
      extra = "assign";
    } else if (op == 5) {
      C_OUTLINE_IT oit(c->out_list());
      if (!oit.empty()) {
        oit.data()->reverse();
      }
      c->CheckInverseFlagAndDirection();
      extra = "check";
    } else if (op == 6) {
      C_BLOB *fake = C_BLOB::FakeBlob(c->bounding_box());
      delete c;
      c = fake;
      extra = "fake";
    }
    lines.push_back("bop " + N(k) + " " + N(idx) + " " + N(op) + " " + extra + " " + blob_line(c));
    delete c;
  }
  emit(out, "blob_ops", lines);
}

void words_stage(std::ostream &out, std::vector<WERD *> &words, Rng &g) {
  int nw = static_cast<int>(words.size());
  // Assignment (deep copy), shallow copy, move.
  {
    Lines a;
    Lines s;
    Lines m;
    for (int i = 0; i < nw; ++i) {
      WERD *c = copy_word(words[i]);
      a.push_back(word_line(c));
      WERD *sh = words[i]->shallow_copy();
      s.push_back(word_line(sh));
      ICOORD vec = rnd_vec(g, -30, 30);
      c->move(vec);
      m.push_back(word_line(c));
      delete c;
      delete sh;
    }
    emit(out, "word_assign", a);
    emit(out, "word_shallow", s);
    emit(out, "word_move", m);
  }
  // join_on and copy_on.
  {
    Lines j;
    Lines c;
    for (int i = 0; i + 1 < nw; i += 2) {
      WERD *a = copy_word(words[i]);
      WERD *b = copy_word(words[i + 1]);
      a->join_on(b);
      j.push_back(word_line(a));
      j.push_back(word_line(b));
      delete a;
      delete b;
      WERD *c1 = copy_word(words[i]);
      WERD *c2 = copy_word(words[i + 1]);
      c1->copy_on(c2);
      c.push_back(word_line(c1));
      c.push_back(word_line(c2));
      WERD *c3 = copy_word(words[i + 1]);
      WERD *c4 = copy_word(words[i]);
      c3->copy_on(c4);
      c.push_back(word_line(c3));
      delete c1;
      delete c2;
      delete c3;
      delete c4;
    }
    emit(out, "word_join", j);
    emit(out, "word_copy_on", c);
  }
  // ConstructFromSingleBlob and word_comparator.
  {
    Lines l;
    uint64_t h = kBasis;
    for (int i = 0; i < nw; ++i) {
      C_BLOB_IT it(words[i]->cblob_list());
      if (!it.empty()) {
        C_BLOB *blob = C_BLOB::deep_copy(it.data());
        WERD *single = words[i]->ConstructFromSingleBlob(i % 2 == 0, i % 3 == 0, blob);
        l.push_back(word_line(single));
        delete single;
      }
      if (i + 1 < nw) {
        mix(h, word_comparator(words[i], words[i + 1]));
      }
    }
    l.push_back("cmp " + hex64(h));
    emit(out, "word_single", l);
  }
  // CleanNoise, GetNoiseOutlines, AddSelectedOutlines.
  {
    Lines l;
    const float thresholds[3] = {2.0f, 5.5f, 12.0f};
    for (int i = 0; i < nw; ++i) {
      WERD *c = copy_word(words[i]);
      float threshold = thresholds[i % 3];
      c->CleanNoise(threshold);
      std::string line = word_line(c);
      std::vector<C_OUTLINE *> noise;
      c->GetNoiseOutlines(&noise);
      line += " | noise " + N(static_cast<long long>(noise.size()));
      uint64_t hn = kBasis;
      for (C_OUTLINE *o : noise) {
        outline_tree_hash(o, hn);
      }
      line += " " + hex64(hn);
      // Choose the wanted outlines and the targets.
      std::vector<bool> wanted;
      std::vector<C_BLOB *> targets;
      std::vector<C_BLOB *> in_word;
      C_BLOB_IT bit(c->cblob_list());
      for (bit.mark_cycle_pt(); !bit.cycled_list(); bit.forward()) {
        in_word.push_back(bit.data());
      }
      for (size_t k = 0; k < noise.size(); ++k) {
        wanted.push_back(g.ri(3) != 0);
        if (!in_word.empty() && g.ri(2) == 0) {
          targets.push_back(in_word[g.ri(static_cast<int>(in_word.size()))]);
        } else {
          targets.push_back(nullptr);
        }
      }
      bool fuzzy = false;
      bool start = c->AddSelectedOutlines(wanted, targets, noise, (i % 4 == 3) ? nullptr : &fuzzy);
      line += " | add " + N(start ? 1 : 0) + N(fuzzy ? 1 : 0) + " " + word_line(c);
      l.push_back(line);
      delete c;
    }
    emit(out, "word_noise", l);
  }
  // ConstructWerdWithNewBlobs.
  {
    Lines l;
    for (int i = 0; i < nw; i += 2) {
      WERD *c = copy_word(words[i]);
      C_BLOB_LIST all;
      C_BLOB_IT ait(&all);
      // The blobs of this word shifted by one pixel, and the ones of the next word.
      C_BLOB_IT src(words[i]->cblob_list());
      for (src.mark_cycle_pt(); !src.cycled_list(); src.forward()) {
        C_BLOB *blob = C_BLOB::deep_copy(src.data());
        blob->move(ICOORD(1, 1));
        ait.add_to_end(blob);
      }
      if (i + 1 < nw) {
        C_BLOB_IT src2(words[i + 1]->cblob_list());
        for (src2.mark_cycle_pt(); !src2.cycled_list(); src2.forward()) {
          ait.add_to_end(C_BLOB::deep_copy(src2.data()));
        }
      }
      if (i % 4 == 0) {
        ait.add_to_end(C_BLOB::FakeBlob(TBOX(0, 0, 7, 7)));
      }
      C_BLOB_LIST orphans;
      WERD *nw_word = c->ConstructWerdWithNewBlobs(&all, (i % 8 == 6) ? nullptr : &orphans);
      std::string line = nw_word != nullptr ? word_line(nw_word) : std::string("null");
      line += " | this " + word_line(c) + " all " + N(all.length()) + " " + hex64(blob_list_hash(&all)) +
              " orphans " + N(orphans.length()) + " " + hex64(blob_list_hash(&orphans));
      l.push_back(line);
      delete nw_word;
      delete c;
    }
    emit(out, "word_newblobs", l);
  }
}

void make_rows(std::vector<WERD *> &words, std::vector<ROW *> &rows, Rng &g) {
  size_t pos = 0;
  while (pos < words.size()) {
    size_t group = static_cast<size_t>(g.range(1, 7));
    group = std::min(group, words.size() - pos);
    int left = 32767;
    int right = -32768;
    for (size_t i = 0; i < group; ++i) {
      TBOX b = words[pos + i]->bounding_box();
      left = std::min<int>(left, b.left());
      right = std::max<int>(right, b.right());
    }
    int segs = g.range(1, 3);
    std::vector<int32_t> xstarts(segs + 1);
    for (int i = 0; i <= segs; ++i) {
      xstarts[i] = left + (right - left + 1) * i / segs;
    }
    std::vector<double> coeffs(segs * 3);
    for (int i = 0; i < segs; ++i) {
      coeffs[i * 3] = g.ri(5) * 1e-5;
      coeffs[i * 3 + 1] = g.range(-3, 3) / 16.0;
      coeffs[i * 3 + 2] = g.range(10, 400);
    }
    float x_height = g.range(4, 60) / 2.0f;
    float asc = g.range(0, 40) / 4.0f;
    float desc = -g.range(0, 40) / 4.0f;
    int kern = g.range(0, 5);
    int space = g.range(3, 20);
    ROW *row = new ROW(segs, xstarts.data(), coeffs.data(), x_height, asc, desc,
                       static_cast<int16_t>(kern), static_cast<int16_t>(space));
    WERD_IT wit(row->word_list());
    // Sometimes put the words in the wrong order so that recalc_bounding_box has to sort.
    bool reverse = g.ri(3) == 0;
    for (size_t i = 0; i < group; ++i) {
      wit.add_to_end(words[pos + (reverse ? group - 1 - i : i)]);
    }
    rows.push_back(row);
    pos += group;
  }
}

void rows_stage(std::ostream &out, std::vector<ROW *> &rows, Rng &g) {
  for (ROW *r : rows) {
    r->recalc_bounding_box();
  }
  Lines a;
  for (ROW *r : rows) {
    a.push_back(row_line(r));
  }
  emit(out, "rows_recalc", a);
  // Setters, margins, para, drop cap.
  Lines b;
  PARA *para = new PARA;
  for (size_t i = 0; i < rows.size(); ++i) {
    ROW *r = rows[i];
    r->set_x_height(g.range(4, 60) / 2.0f);
    r->set_body_size(g.range(0, 80) / 4.0f);
    r->set_lmargin(static_cast<int16_t>(g.range(0, 99)));
    r->set_rmargin(static_cast<int16_t>(g.range(0, 99)));
    r->set_has_drop_cap(g.ri(2) == 0);
    r->set_para(g.ri(2) == 0 ? para : nullptr);
    b.push_back(row_line(r));
  }
  emit(out, "rows_setters", b);
  // restricted bounding boxes of the rows and the move.
  Lines c;
  for (size_t i = 0; i < rows.size(); ++i) {
    ROW *r = rows[i];
    ICOORD vec = rnd_vec(g, -40, 40);
    r->move(vec);
    c.push_back(row_line(r));
  }
  emit(out, "rows_move", c);
  // operator=: the rows without the words.
  Lines d;
  for (size_t i = 0; i < rows.size(); i += 3) {
    ROW *copy = new ROW(1, std::vector<int32_t>{0, 10}.data(), std::vector<double>{0.0, 0.0, 5.0}.data(),
                        1.0f, 1.0f, -1.0f, 1, 1);
    *copy = *rows[i];
    d.push_back(row_line(copy));
    delete copy;
  }
  emit(out, "rows_assign", d);
}

// Blocks: groups of rows with a polygon each.
void blocks_stage(std::ostream &out, std::vector<ROW *> &rows, Rng &g) {
  size_t pos = 0;
  std::vector<BLOCK *> blocks;
  int index = 0;
  while (pos < rows.size() && index < 3) {
    size_t group = (index == 2) ? rows.size() - pos
                                : std::max<size_t>(1, (rows.size() - pos) / (3 - index));
    group = std::min(group, rows.size() - pos);
    TBOX box;
    for (size_t i = 0; i < group; ++i) {
      box += rows[pos + i]->bounding_box();
    }
    int xmin = std::max<int>(box.left() - 5, -32000);
    int ymin = std::max<int>(box.bottom() - 5, -32000);
    int xmax = std::min<int>(box.right() + 5, 32000);
    int ymax = std::min<int>(box.top() + 5, 32000);
    std::string name = "block" + N(index);
    int kern = g.range(0, 5);
    int space = g.range(3, 20);
    BLOCK *block = new BLOCK(name.c_str(), index % 2 == 0, static_cast<int16_t>(kern),
                             static_cast<int16_t>(space), static_cast<TDimension>(xmin),
                             static_cast<TDimension>(ymin), static_cast<TDimension>(xmax),
                             static_cast<TDimension>(ymax));
    // Polygon: an L shape for the first block, a rectangle for the others.
    ICOORDELT_LIST *points = new ICOORDELT_LIST;
    ICOORDELT_IT pit(points);
    int mx = (xmin + xmax) / 2;
    int my = (ymin + ymax) / 2;
    if (index == 0) {
      int pts[6][2] = {{xmin, ymin}, {xmin, ymax}, {mx, ymax}, {mx, my}, {xmax, my}, {xmax, ymin}};
      for (auto &p : pts) {
        pit.add_to_end(new ICOORDELT(static_cast<TDimension>(p[0]), static_cast<TDimension>(p[1])));
      }
      block->pdblk.set_poly_block(new POLY_BLOCK(points, PT_FLOWING_TEXT));
    } else {
      int pts[4][2] = {{xmin, ymin}, {xmin, ymax}, {xmax, ymax}, {xmax, ymin}};
      for (auto &p : pts) {
        pit.add_to_end(new ICOORDELT(static_cast<TDimension>(p[0]), static_cast<TDimension>(p[1])));
      }
      block->pdblk.set_poly_block(new POLY_BLOCK(points, index == 1 ? PT_FLOWING_IMAGE : PT_FLOWING_TEXT));
    }
    ROW_IT rit(block->row_list());
    for (size_t i = 0; i < group; ++i) {
      rit.add_to_end(rows[pos + i]);
    }
    blocks.push_back(block);
    pos += group;
    ++index;
  }
  BLOCK *b0 = blocks[0];
  auto dump = [&](const std::string &name, BLOCK *b) {
    Lines l;
    l.push_back(block_line(b));
    emit(out, name, l);
    emit(out, name + ".rows", row_lines(b->row_list()));
  };
  {
    Lines l;
    for (BLOCK *b : blocks) {
      l.push_back(block_line(b));
    }
    emit(out, "blocks_init", l);
  }
  b0->compute_row_margins();
  dump("block_margins", b0);
  b0->sort_rows();
  dump("block_sort", b0);
  b0->set_stats(false, 3, 9, 7);
  b0->set_xheight(g.range(5, 40));
  b0->set_font_class(static_cast<int16_t>(g.range(0, 20)));
  b0->set_right_to_left(true);
  b0->set_cell_over_xheight(2.5f);
  b0->set_re_rotation(FCOORD(0.0f, 1.0f));
  b0->set_classify_rotation(FCOORD(0.0f, -1.0f));
  b0->set_skew(FCOORD(0.8f, 0.6f));
  int median_x = g.range(1, 50);
  int median_y = g.range(1, 50);
  b0->set_median_size(median_x, median_y);
  dump("block_setters", b0);
  {
    TBOX mask_box;
    Image mask = b0->render_mask(&mask_box);
    Lines l;
    if (mask != nullptr && static_cast<int64_t>(pixGetWidth(mask)) * pixGetHeight(mask) <= 4000000) {
      l.push_back("mask " + box_text(mask_box) + " " + hex64(pix_hash(mask)));
    } else {
      l.push_back("mask " + box_text(mask_box) + " -");
    }
    mask.destroy();
    emit(out, "block_mask", l);
  }
  b0->set_re_rotation(FCOORD(1.0f, 0.0f));
  b0->set_classify_rotation(FCOORD(1.0f, 0.0f));
  b0->set_skew(FCOORD(1.0f, 0.0f));
  b0->rotate(FCOORD(0.0f, 1.0f));
  dump("block_rotate", b0);
  b0->reflect_polygon_in_y_axis();
  dump("block_reflect", b0);
  b0->check_pitch();
  dump("block_pitch", b0);
  b0->compress();
  dump("block_compress", b0);
  b0->compress(rnd_vec(g, -50, 50));
  dump("block_compress_move", b0);
  {
    BLOCK copy;
    copy = *b0;
    Lines l;
    l.push_back(block_line(&copy));
    emit(out, "block_assign", l);
  }
  // Paragraphs.
  {
    std::vector<ParagraphModel *> models;
    models.push_back(new ParagraphModel(JUSTIFICATION_LEFT, 3, 10, 2, 1));
    models.push_back(new ParagraphModel(JUSTIFICATION_RIGHT, 5, 0, 8, 2));
    PARA_IT pit(b0->para_list());
    Lines l;
    for (int i = 0; i < 3; ++i) {
      PARA *p = new PARA;
      p->model = i < 2 ? models[i] : nullptr;
      p->is_list_item = i == 1;
      p->is_very_first_or_continuation = i == 0;
      p->has_drop_cap = i == 2;
      pit.add_to_end(p);
      l.push_back("para " + N(p->model != nullptr ? p->model->margin() : -1) + " " + N(p->is_list_item) +
                  N(p->is_very_first_or_continuation) + N(p->has_drop_cap));
    }
    l.push_back(block_line(b0));
    emit(out, "block_paras", l);
  }
  // RefreshWordBlobsFromNewBlobs and ExtractBlobsFromSegmentation.
  {
    BLOCK_LIST block_list;
    BLOCK_IT bit(&block_list);
    for (BLOCK *b : blocks) {
      bit.add_to_end(b);
    }
    C_BLOB_LIST new_blobs;
    C_BLOB_IT nit(&new_blobs);
    int new_blob_count = 0;
    for (BLOCK *b : blocks) {
      ROW_IT r(b->row_list());
      for (r.mark_cycle_pt(); !r.cycled_list(); r.forward()) {
        WERD_IT w(r.data()->word_list());
        for (w.mark_cycle_pt(); !w.cycled_list(); w.forward()) {
          C_BLOB_IT c(w.data()->cblob_list());
          int k = 0;
          // The refresh compares every word blob with every new blob: keep the list short.
          for (c.mark_cycle_pt(); !c.cycled_list() && new_blob_count < 3000; c.forward()) {
            ++new_blob_count;
            C_BLOB *blob = C_BLOB::deep_copy(c.data());
            if (k % 2 == 0) {
              blob->move(ICOORD(2, -1));
            }
            nit.add_to_end(blob);
            ++k;
          }
        }
      }
    }
    nit.add_to_end(C_BLOB::FakeBlob(TBOX(1, 1, 9, 9)));
    C_BLOB_LIST not_found;
    RefreshWordBlobsFromNewBlobs(&block_list, &new_blobs, &not_found);
    Lines l;
    l.push_back("left " + N(new_blobs.length()) + " " + hex64(blob_list_hash(&new_blobs)) + " notfound " +
                N(not_found.length()) + " " + hex64(blob_list_hash(&not_found)));
    for (BLOCK *b : blocks) {
      l.push_back(block_line(b));
    }
    emit(out, "block_refresh", l);
    C_BLOB_LIST extracted;
    ExtractBlobsFromSegmentation(&block_list, &extracted);
    Lines e;
    e.push_back("extracted " + N(extracted.length()) + " " + hex64(blob_list_hash(&extracted)));
    for (BLOCK *b : blocks) {
      e.push_back(block_line(b));
    }
    emit(out, "block_extract", e);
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
  int n = base.length();
  out << "I " << key << ' ' << w << ' ' << h << ' ' << n << '\n';
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0xABCDEF)};
  g.next();
  g.next();

  // ConstructBlobsFromOutlines, variants.
  C_BLOB_LIST good;
  {
    C_OUTLINE_LIST ol;
    copy_outlines(&base, &ol);
    C_BLOB_LIST bad;
    C_BLOB_IT gi(&good);
    C_BLOB_IT bi(&bad);
    C_BLOB::ConstructBlobsFromOutlines(true, &ol, &gi, &bi);
    out << "empty " << (ol.empty() ? 1 : 0) << '\n';
    emit(out, "blobs_good", blob_lines(&good));
    emit(out, "blobs_bad", blob_lines(&bad));
  }
  {
    C_OUTLINE_LIST ol;
    copy_outlines(&base, &ol);
    C_BLOB_LIST good2;
    C_BLOB_LIST bad2;
    C_BLOB_IT gi(&good2);
    C_BLOB_IT bi(&bad2);
    C_BLOB::ConstructBlobsFromOutlines(false, &ol, &gi, &bi);
    emit(out, "blobs_allbad_good", blob_lines(&good2));
    emit(out, "blobs_allbad_bad", blob_lines(&bad2));
  }
  {
    C_OUTLINE_LIST ol;
    copy_outlines(&base, &ol);
    C_BLOB_LIST good3;
    C_BLOB_IT gi(&good3);
    C_BLOB::ConstructBlobsFromOutlines(false, &ol, &gi, nullptr);
    emit(out, "blobs_nobad", blob_lines(&good3));
  }
  {
    // Some outlines reversed: illegal nesting, clockwise top levels.
    C_OUTLINE_LIST ol;
    copy_outlines(&base, &ol);
    C_OUTLINE_IT rit(&ol);
    for (rit.mark_cycle_pt(); !rit.cycled_list(); rit.forward()) {
      if (g.ri(5) == 0) {
        rit.data()->reverse();
      }
    }
    C_BLOB_LIST good4;
    C_BLOB_LIST bad4;
    C_BLOB_IT gi(&good4);
    C_BLOB_IT bi(&bad4);
    C_BLOB::ConstructBlobsFromOutlines(true, &ol, &gi, &bi);
    emit(out, "blobs_rev_good", blob_lines(&good4));
    emit(out, "blobs_rev_bad", blob_lines(&bad4));
  }
  if (n <= 4000) {
    C_OUTLINE_LIST ol;
    copy_outlines(&base, &ol);
    C_BLOB one(&ol);
    Lines l;
    l.push_back(blob_line(&one));
    emit(out, "blob_from_list", l);
  }
  // Sorting, blob operations.
  {
    good.sort(C_BLOB::SortByXMiddle);
    emit(out, "blobs_sorted", blob_lines(&good));
  }
  blob_operations(out, &good, g);

  // Words.
  std::vector<WERD *> words;
  {
    int serial = 0;
    C_BLOB_IT bit(&good);
    while (!good.empty()) {
      int size = g.range(1, 5);
      C_BLOB_LIST group;
      C_BLOB_IT git(&group);
      bit.set_to_list(&good);
      for (int i = 0; i < size && !good.empty(); ++i) {
        C_BLOB *blob = bit.extract();
        bit.forward();
        git.add_to_end(blob);
      }
      if (g.ri(8) == 0 && !group.empty()) {
        // Flip the inverse flag of one outline so that the word has to reject or vote.
        C_BLOB_IT fit(&group);
        int skip = g.ri(group.length());
        for (int i = 0; i < skip; ++i) {
          fit.forward();
        }
        C_OUTLINE_IT oit(fit.data()->out_list());
        oit.data()->set_flag(COUT_INVERSE, !oit.data()->flag(COUT_INVERSE));
      }
      int blanks = g.range(0, 3);
      std::string text = "w" + N(serial);
      WERD *word = new WERD(&group, static_cast<uint8_t>(blanks), serial % 5 == 0 ? nullptr : text.c_str());
      ++serial;
      word->set_script_id(g.range(0, 5));
      word->set_flag(W_ITALIC, g.ri(4) == 0);
      word->set_flag(W_BOLD, g.ri(4) == 0);
      word->set_flag(W_FUZZY_SP, g.ri(5) == 0);
      word->set_flag(W_DONT_CHOP, g.ri(5) == 0);
      int display_bit = g.range(0, 5);
      bool display_value = g.ri(2) == 0;
      word->set_display_flag(static_cast<uint8_t>(display_bit), display_value);
      word->set_blanks(static_cast<uint8_t>(g.range(0, 4)));
      if (serial % 3 != 0) {
        word->set_text(("t" + N(serial)).c_str());
      }
      words.push_back(word);
    }
  }
  emit(out, "words", word_lines(words));
  words_stage(out, words, g);

  // Rows and blocks.
  std::vector<ROW *> rows;
  make_rows(words, rows, g);
  rows_stage(out, rows, g);
  if (!rows.empty()) {
    blocks_stage(out, rows, g);
  }
  out << "ENDIMAGE\n";
}

// ---- standalone cases -------------------------------------------------------------------------------

void run_splines(std::ostream &out) {
  Lines l;
  for (int k = 0; k < 40; ++k) {
    Rng g{static_cast<uint64_t>(k + 1) * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x77)};
    g.next();
    g.next();
    int segs = g.range(1, 5);
    std::vector<int32_t> xs(segs + 1);
    xs[0] = g.range(-50, 50);
    for (int i = 1; i <= segs; ++i) {
      xs[i] = xs[i - 1] + g.range(5, 60);
    }
    std::vector<double> coeffs(segs * 3);
    for (int i = 0; i < segs; ++i) {
      coeffs[i * 3] = g.range(-5, 5) * 1e-4;
      coeffs[i * 3 + 1] = g.range(-8, 8) / 8.0;
      coeffs[i * 3 + 2] = g.range(-100, 300);
    }
    QSPLINE q(segs, xs.data(), coeffs.data());
    std::ostringstream s;
    s << "Q " << k << ' ' << spline_text(q);
    for (int x = xs[0] - 10; x <= xs[segs] + 10; x += 17) {
      s << ' ' << hex64(dbits(q.y(x)));
    }
    s << " step " << hex64(dbits(q.step(xs[0], xs[segs]))) << ' '
      << hex64(dbits(q.step(xs[0] + 3.5, xs[segs] - 2.25)));
    QSPLINE copy(q);
    QSPLINE assigned;
    assigned = q;
    s << " copy " << (spline_text(copy) == spline_text(q) ? 1 : 0)
      << (spline_text(assigned) == spline_text(q) ? 1 : 0);
    if (segs >= 3) {
      QSPLINE other(q);
      s << " ov " << (q.overlap(&other, 0.1) ? 1 : 0) << (q.overlap(&other, 0.9) ? 1 : 0);
    }
    ICOORD vec = rnd_vec(g, -30, 30);
    q.move(vec);
    s << " mv " << spline_text(q);
    double gradient = g.range(-4, 4) / 4.0;
    int extra_left = g.range(0, 20);
    int extra_right = g.range(0, 20);
    q.extrapolate(gradient, xs[0] - extra_left, xs[segs] + extra_right);
    s << " ex " << spline_text(q);
    l.push_back(s.str());
  }
  emit(out, "splines", l);
}

void run_paragraph_models(std::ostream &out) {
  Lines l;
  ParagraphJustification kinds[4] = {JUSTIFICATION_UNKNOWN, JUSTIFICATION_LEFT, JUSTIFICATION_CENTER,
                                     JUSTIFICATION_RIGHT};
  std::vector<ParagraphModel> models;
  Rng g{12345};
  g.next();
  for (int i = 0; i < 48; ++i) {
    int margin = g.range(-2, 8);
    int first_indent = g.range(-3, 12);
    int body_indent = g.range(-3, 12);
    int tolerance = g.range(0, 6);
    models.push_back(ParagraphModel(kinds[i % 4], margin, first_indent, body_indent, tolerance));
  }
  models.push_back(ParagraphModel());
  for (size_t i = 0; i < models.size(); ++i) {
    const ParagraphModel &m = models[i];
    std::ostringstream s;
    s << "M " << i << ' ' << static_cast<int>(m.justification()) << ' ' << m.margin() << ' '
      << m.first_indent() << ' ' << m.body_indent() << ' ' << m.tolerance() << ' '
      << (m.is_flush() ? 1 : 0) << " first ";
    for (int k = 0; k < 16; ++k) {
      int lm = g.range(0, 30);
      int li = g.range(0, 30);
      int ri = g.range(0, 30);
      int rm = g.range(0, 30);
      s << (m.ValidFirstLine(lm, li, ri, rm) ? 1 : 0);
      s << (m.ValidBodyLine(lm, li, ri, rm) ? 1 : 0);
    }
    s << " cmp ";
    for (size_t j = 0; j < models.size(); ++j) {
      s << (m.Comparable(models[j]) ? 1 : 0);
    }
    l.push_back(s.str());
  }
  emit(out, "paragraph_models", l);
}

} // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("WERD_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir / "synthetic");
  std::ofstream out(out_dir / "werd-expected.txt");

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
  run_splines(out);
  run_paragraph_models(out);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
