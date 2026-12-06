// Native reference for textord/topitch.cpp, textord/pithsync.cpp and textord/pitsync1.cpp. Everything
// is the real upstream code: the real TextordPage runs find_components, make_rows (or
// make_single_row) and the baselines on every page, and the real compute_fixed_pitch decides.
//
// Usage: harness BINARIZE_DIR MONO_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped. Only method 0 is used.
//   MONO_DIR      binary pages "mono__<name>.pnm" with lines of a monospaced font
//                 (tests/native/topitch/make_mono_pages.py), so that the fixed pitch branches run on
//                 real glyphs. May be empty or missing.
//   OUT_DIR       receives topitch-expected.txt and states/<name>.txt (the TO_BLOCKs, see below).
//
// How the run is cut (ld --wrap, see build.sh): make_words of wordseg.cpp calls compute_fixed_pitch
// first. The harness wraps compute_fixed_pitch: the wrapper
//   1. writes the state BEFORE the call: every TO_BLOCK, TO_ROW (all the members that the pitch code
//      reads, the baseline spline) and BLOBNBOX with its outlines and text flow, to
//      states/<image>.<config>.txt. The managed test rebuilds identical TO_ROWs from that file, so it
//      does not depend on the port of makerow or baselinedetect;
//   2. forks one child per scenario. A child sets its parameters, calls the REAL compute_fixed_pitch
//      with the arguments of the wrapper (nothing is substituted) and dumps the decisions of the
//      blocks and rows, the character cells, the repeated char words that find_repeated_chars made
//      and the blobs that are left. A fork gives every scenario the same untouched state;
//   3. forks children that call the functions of the three files directly on the rows after the real
//      compute_fixed_pitch (compute_pitch_sd, tune_row_pitch, tune_row_pitch2, check_pitch_sync,
//      check_pitch_sync2, check_pitch_sync3) with several pitches and parameter sets, and dump the
//      results and the cut points (FPSEGPT) bit by bit.
// The run ends after the wrapper (the exception Stop leaves TextordPage).
//
// Output: "I <key> <w> <h> <seed>" starts an image, "C <config>" a configuration, then sections. A
// section is "S <name> <count> <hash>" followed by the lines of the section: all of them when there
// are at most 40 (or when the environment variable TOPITCH_FULL is set), otherwise the first 12 and
// the last 4. The hash covers every line. The managed test
// (tests/Tesseract.Managed.Tests/Textord/TopPitchDifferentialTests.cs) repeats every operation and
// must write the identical lines: keep both files in step.
//
// Leader blobs: Textord alone never marks BTFT_LEADER blobs (the column finder does), so the leader
// configurations (r1, r2, r3) mark blobs and keep the repeated-set mark of the rows cleared before
// the state is written: the real compute_block_pitch then runs the real find_repeated_chars on them.


#include "blobbox.h"
#include "ccstruct.h"
#include "coutln.h"
#include "gap_map.h"
#include "image.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "params.h"
#include "pdblock.h"
#include "points.h"
#include "polyblk.h"
#include "quspline.h"
#include "quadratc.h"
#include "rect.h"
#include "statistc.h"
#include "stepblob.h"
#include "textord.h"
#include "topitch.h"
#include "tordmain.h"
#include "tovars.h"
#include "werd.h"
#include "wordseg.h"

#include <allheaders.h>

#include <sys/types.h>
#include <sys/wait.h>
#include <csignal>
#include <unistd.h>

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <functional>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

using namespace tesseract;
namespace fs = std::filesystem;

#include "pithsync.h"
#include "pitsync1.h"

// ---- the wrapped call ------------------------------------------------------------------------------

namespace {
struct Stop {};

struct Hooks {
  // Before the real compute_fixed_pitch: the wrapper never calls the real one itself, the hook does
  // it in forked children and the run stops afterwards.
  std::function<void(tesseract::ICOORD, tesseract::TO_BLOCK_LIST *, float, bool)> before_cft;
};
Hooks g_hooks;
}  // namespace

extern "C" {
void __real__ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb(
    tesseract::ICOORD, tesseract::TO_BLOCK_LIST *, float, bool);

void __wrap__ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb(
    tesseract::ICOORD page_tr, tesseract::TO_BLOCK_LIST *blocks, float gradient, bool testing_on) {
  if (g_hooks.before_cft) {
    g_hooks.before_cft(page_tr, blocks, gradient, testing_on);
  }
  throw Stop{};
}
}

namespace {
void real_compute_fixed_pitch(tesseract::ICOORD page_tr, tesseract::TO_BLOCK_LIST *blocks, float gradient,
                              bool testing_on) {
  __real__ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb(page_tr, blocks, gradient,
                                                                              testing_on);
}
}  // namespace

namespace {

constexpr uint64_t kBasis = UINT64_C(14695981039346656037);
bool g_full = false;
std::string g_label;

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

Rng make_rng(uint64_t seed, int config, int scenario) {
  uint64_t sd = seed * 1000 + static_cast<uint64_t>(config) * 100 + static_cast<uint64_t>(scenario);
  Rng g{sd * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x1234567)};
  g.next();
  g.next();
  return g;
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

std::string D(double d) {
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

// ---- parameters ---------------------------------------------------------------------------------

struct Setting {
  const char *name;
  const char *value;
  const char *def;
};

typedef std::vector<Setting> Settings;

// Sets (or restores the defaults of) parameters by name: global ones live in GlobalParams(), the
// members in the params of the CCStruct.
void apply_settings(CCStruct &cc, const Settings &settings, bool set) {
  for (const Setting &s : settings) {
    if (!ParamUtils::SetParam(s.name, set ? s.value : s.def, SET_PARAM_CONSTRAINT_NONE, cc.params())) {
      std::cerr << "cannot set parameter " << s.name << '\n';
      std::exit(2);
    }
  }
}

// ---- outlines, blobs and words ---------------------------------------------------------------------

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

std::string row_line(ROW *r) {
  std::ostringstream s;
  TBOX b = r->bounding_box();
  s << "R " << r->kern() << ' ' << r->space() << ' ' << box_text(b) << ' ' << F(r->x_height()) << ' '
    << F(r->ascenders()) << ' ' << F(r->descenders()) << ' ' << F(r->body_size()) << ' '
    << r->lmargin() << ' ' << r->rmargin() << ' ' << B(r->has_drop_cap()) << ' '
    << B(r->para() != nullptr) << ' ' << r->word_list()->length() << ' ' << spline_text(r->baseline);
  return s.str();
}
// ---- the state of the TO_BLOCKs ----------------------------------------------------------------------

std::vector<BLOBNBOX *> boxes_of(TO_ROW *row) {
  std::vector<BLOBNBOX *> v;
  BLOBNBOX_IT it(row->blob_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    v.push_back(it.data());
  }
  return v;
}

std::vector<TO_ROW *> rows_of(TO_BLOCK *tb) {
  std::vector<TO_ROW *> v;
  TO_ROW_IT it(tb->get_rows());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    v.push_back(it.data());
  }
  return v;
}

std::vector<TO_BLOCK *> blocks_of(TO_BLOCK_LIST *blocks) {
  std::vector<TO_BLOCK *> v;
  TO_BLOCK_IT it(blocks);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    v.push_back(it.data());
  }
  return v;
}

// The outlines of a blob: one line per outline, the children right after their parent.
void write_outline(std::ostream &s, C_OUTLINE *o) {
  int children = 0;
  C_OUTLINE_IT it(o->child());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    ++children;
  }
  s << "O " << o->start_pos().x() << ' ' << o->start_pos().y() << ' ' << o->pathlength() << ' '
    << o->flags.to_ulong() << ' ';
  if (o->pathlength() == 0) {
    s << '-';
  }
  for (int i = 0; i < o->pathlength(); ++i) {
    s << static_cast<char>('0' + o->chain_code(i));
  }
  s << ' ' << children << '\n';
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    write_outline(s, it.data());
  }
}

void write_cblob(std::ostream &s, C_BLOB *blob) {
  int outlines = 0;
  C_OUTLINE_IT it(blob->out_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    ++outlines;
  }
  s << "CB " << outlines << ' ' << hex64(blob_hash(blob)) << '\n';
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    write_outline(s, it.data());
  }
}

void write_blobnbox(std::ostream &s, BLOBNBOX *b) {
  s << "BN " << box_text(b->box) << ' ' << B(b->joined) << ' ' << B(b->reduced) << ' '
    << box_text(b->red_box) << ' ' << B(b->owns_cblob_) << ' ' << (b->cblob_ptr != nullptr ? 1 : 0) << ' ' << static_cast<int>(b->flow()) << ' ' << static_cast<int>(b->repeated_set())
    << '\n';
  if (b->cblob_ptr != nullptr) {
    write_cblob(s, b->cblob_ptr);
  }
}

void write_werd(std::ostream &s, WERD *w) {
  s << "WD ";
  for (int f = 0; f <= static_cast<int>(W_INVERSE); ++f) {
    s << B(w->flag(static_cast<WERD_FLAGS>(f)));
  }
  s << ' ' << static_cast<int>(w->space()) << ' ' << w->cblob_list()->length() << ' '
    << w->rej_cblob_list()->length() << '\n';
  C_BLOB_IT it(w->cblob_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    write_cblob(s, it.data());
  }
  C_BLOB_IT rit(w->rej_cblob_list());
  for (rit.mark_cycle_pt(); !rit.cycled_list(); rit.forward()) {
    write_cblob(s, rit.data());
  }
}

void write_to_row(std::ostream &s, TO_ROW *r) {
  s << "TR " << B(r->merged) << B(r->all_caps) << B(r->used_dm_model) << ' ' << r->projection_left
    << ' ' << r->projection_right << ' ' << static_cast<int>(r->pitch_decision) << ' '
    << F(r->fixed_pitch) << ' ' << F(r->fp_space) << ' ' << F(r->fp_nonsp) << ' ' << F(r->pr_space)
    << ' ' << F(r->pr_nonsp) << ' ' << F(r->spacing) << ' ' << F(r->xheight) << ' '
    << r->xheight_evidence << ' ' << F(r->ascrise) << ' ' << F(r->descdrop) << ' '
    << F(r->body_size) << ' ' << r->min_space << ' ' << r->max_nonspace << ' ' << r->space_threshold
    << ' ' << F(r->kern_size) << ' ' << F(r->space_size) << ' ' << r->rep_words.length() << ' '
    << r->blob_list()->length() << ' ' << r->num_repeated_sets() << '\n';
  QSPLINE &q = r->baseline;
  s << "SP " << q.segments;
  for (int i = 0; q.segments > 0 && i <= q.segments; ++i) {
    s << ' ' << q.xcoords[i];
  }
  for (int i = 0; i < q.segments; ++i) {
    s << ' ' << hex64(dbits(q.quadratics[i].a)) << ' ' << hex32(fbits(q.quadratics[i].b)) << ' '
      << hex32(fbits(q.quadratics[i].c));
  }
  s << '\n';
  WERD_IT wit(&r->rep_words);
  for (wit.mark_cycle_pt(); !wit.cycled_list(); wit.forward()) {
    write_werd(s, wit.data());
  }
  for (BLOBNBOX *b : boxes_of(r)) {
    write_blobnbox(s, b);
  }
}

void write_state(std::ostream &s, TO_BLOCK_LIST *blocks) {
  std::vector<TO_BLOCK *> tbs = blocks_of(blocks);
  s << "TBS " << tbs.size() << '\n';
  for (TO_BLOCK *t : tbs) {
    std::vector<TO_ROW *> rows = rows_of(t);
    int key = -1;
    for (size_t i = 0; i < rows.size(); ++i) {
      if (rows[i] == t->key_row) {
        key = static_cast<int>(i);
      }
    }
    tesseract::BLOCK *blk = t->block;
    POLY_BLOCK *pb = blk->pdblk.poly_block();
    s << "TB " << static_cast<int>(t->pitch_decision) << ' ' << F(t->line_spacing) << ' '
      << F(t->line_size) << ' ' << F(t->max_blob_size) << ' ' << F(t->baseline_offset) << ' '
      << F(t->xheight) << ' ' << F(t->fixed_pitch) << ' ' << F(t->kern_size) << ' '
      << F(t->space_size) << ' ' << t->min_space << ' ' << t->max_nonspace << ' ' << F(t->fp_space)
      << ' ' << F(t->fp_nonsp) << ' ' << F(t->pr_space) << ' ' << F(t->pr_nonsp) << ' ' << key
      << ' ' << box_text(blk->pdblk.bounding_box()) << ' '
      << (pb != nullptr ? static_cast<int>(pb->isA()) : -1) << ' '
      << (pb != nullptr ? box_text(*pb->bounding_box()) : std::string("-")) << ' ' << rows.size()
      << '\n';
    for (TO_ROW *r : rows) {
      write_to_row(s, r);
    }
  }
}
// ---- the pages -----------------------------------------------------------------------------------------------

struct Pages {
  Pix *bin;
  Image img;
  int w;
  int h;
};

tesseract::BLOCK *full_block(int w, int h) {
  return new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
}

// The kind of block set TextordPage starts from.
tesseract::BLOCK_LIST *make_blocks(int kind, int w, int h) {
  tesseract::BLOCK_LIST *blocks = new tesseract::BLOCK_LIST;
  BLOCK_IT it(blocks);
  TBOX all = mk_box(0, 0, w, h);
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
    c->pdblk.set_poly_block(new POLY_BLOCK(mk_box(2 * w / 3, 0, w, h), PT_FLOWING_TEXT));
    it.add_to_end(a);
    it.add_to_end(b);
    it.add_to_end(c);
    return blocks;
  }
  tesseract::BLOCK *blk = full_block(w, h);
  if (kind == 1) {
    blk->pdblk.set_poly_block(new POLY_BLOCK(all, PT_FLOWING_TEXT));
  }
  it.add_to_end(blk);
  return blocks;
}

// ---- synthetic pages ------------------------------------------------------------------------------------------

Pix *blank(int w, int h) {
  return pixCreate(w, h, 1);
}

void fill_rect(Pix *p, int x0, int y0, int x1, int y1) {
  int w = pixGetWidth(p);
  int h = pixGetHeight(p);
  for (int y = std::max(y0, 0); y < std::min(y1, h); ++y) {
    for (int x = std::max(x0, 0); x < std::min(x1, w); ++x) {
      pixSetPixel(p, x, y, 1);
    }
  }
}

void clear_rect(Pix *p, int x0, int y0, int x1, int y1) {
  int w = pixGetWidth(p);
  int h = pixGetHeight(p);
  for (int y = std::max(y0, 0); y < std::min(y1, h); ++y) {
    for (int x = std::max(x0, 0); x < std::min(x1, w); ++x) {
      pixSetPixel(p, x, y, 0);
    }
  }
}

// Draws a glyph with its baseline at y (image coordinates, y grows downwards) and returns its width.
// Kinds: 0 ring (o), 1 stem (l), 2 stem and dot (i), 3 ring and ascender (b), 4 ring and descender
// (p), 5 wide (m), 6 comma, 7 dot, 8 bar with stem (T), 9 plus (x).
int draw_glyph(Pix *p, int x, int y, int xh, int kind, int w) {
  int asc = xh + xh / 2;
  int desc = std::max(2, xh * 2 / 5);
  switch (kind) {
    case 0:
      fill_rect(p, x, y - xh, x + w, y);
      clear_rect(p, x + 2, y - xh + 2, x + w - 2, y - 2);
      return w;
    case 1:
      fill_rect(p, x, y - asc, x + 2, y);
      return 2;
    case 2:
      fill_rect(p, x, y - xh, x + 2, y);
      fill_rect(p, x, y - xh - 4, x + 2, y - xh - 2);
      return 2;
    case 3:
      fill_rect(p, x, y - xh, x + w, y);
      clear_rect(p, x + 3, y - xh + 2, x + w - 2, y - 2);
      fill_rect(p, x, y - asc, x + 2, y - xh);
      return w;
    case 4:
      fill_rect(p, x, y - xh, x + w, y);
      clear_rect(p, x + 3, y - xh + 2, x + w - 2, y - 2);
      fill_rect(p, x, y, x + 2, y + desc);
      return w;
    case 5: {
      int ww = w + w / 2;
      fill_rect(p, x, y - xh, x + ww, y - xh + 2);
      fill_rect(p, x, y - xh, x + 2, y);
      fill_rect(p, x + ww / 2, y - xh, x + ww / 2 + 2, y);
      fill_rect(p, x + ww - 2, y - xh, x + ww, y);
      return ww;
    }
    case 6:
      fill_rect(p, x, y - 1, x + 2, y + 3);
      return 2;
    case 7: {
      int sz = std::max(3, xh * 3 / 10);
      fill_rect(p, x, y - sz, x + sz, y);
      return sz;
    }
    case 8:
      fill_rect(p, x, y - asc, x + w, y - asc + 2);
      fill_rect(p, x + w / 2 - 1, y - asc, x + w / 2 + 1, y);
      return w;
    default:
      fill_rect(p, x, y - xh / 2 - 1, x + w, y - xh / 2 + 1);
      fill_rect(p, x + w / 2 - 1, y - xh, x + w / 2 + 1, y);
      return w;
  }
}

// Draws a word of the given number of glyphs from x; returns the new x.
int draw_word(Pix *p, Rng &g, int x, int y, int xh, int letters, int pitch) {
  for (int i = 0; i < letters; ++i) {
    int kind = g.ri(10);
    int gw = std::max(4, xh * 2 / 3 + g.range(-1, 2));
    if (pitch > 0) {
      draw_glyph(p, x, y, xh, kind, std::min(gw, pitch - 3));
      x += pitch;
    } else {
      x += draw_glyph(p, x, y, xh, kind, gw) + g.range(1, 3);
    }
  }
  return x;
}

// Draws leader dots from x to the limit; returns the new x.
int draw_leaders(Pix *p, Rng &g, int x, int y, int xh, int limit) {
  while (x + 10 < limit) {
    x += draw_glyph(p, x, y, xh, 7, 3) + g.range(xh / 2, xh / 2 + 2);
  }
  return x;
}

// Rows of words: kerns of 1 to 3 pixels in a word, spaces of about a third of the x-height to
// twice that between words and, with table_rows, a cycle of rows of other kinds: a word, leader
// dots and a word, leader dots and a word, dots only, a word and dots, a table-like row with three
// wide gaps. With pitch > 0 the page is monospaced: every glyph starts on a cell.
Pix *make_words_page(int w, int h, int xh, uint64_t seed, int pitch, bool table_rows) {
  Pix *p = blank(w, h);
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x1234567)};
  g.next();
  g.next();
  int line_h = xh * 3 + 6;
  int row_index = 0;
  for (int y = xh * 2 + 8; y + xh < h; y += line_h, ++row_index) {
    int x = g.range(6, 20);
    int kind_of_row = table_rows ? row_index % 7 : 0;
    if (pitch == 0 && kind_of_row == 1) {
      // A word, leader dots, a word.
      x = draw_word(p, g, x, y, xh, g.range(2, 5), 0) + xh;
      x = draw_leaders(p, g, x, y, xh, w - 10 - 4 * xh) + xh;
      draw_word(p, g, x, y, xh, g.range(1, 3), 0);
      continue;
    }
    if (pitch == 0 && kind_of_row == 2) {
      // Leader dots, then a word.
      x = draw_leaders(p, g, x, y, xh, w - 10 - 4 * xh) + xh;
      draw_word(p, g, x, y, xh, g.range(1, 3), 0);
      continue;
    }
    if (pitch == 0 && kind_of_row == 3) {
      // Leader dots only.
      draw_leaders(p, g, x, y, xh, w - 10);
      continue;
    }
    if (pitch == 0 && kind_of_row == 4) {
      // A word, then leader dots.
      x = draw_word(p, g, x, y, xh, g.range(2, 5), 0) + xh;
      draw_leaders(p, g, x, y, xh, w - 10);
      continue;
    }
    if (pitch == 0 && kind_of_row == 6) {
      // Leader dots, a word, leader dots, a word, leader dots.
      x = draw_leaders(p, g, x, y, xh, x + 8 * xh) + xh;
      x = draw_word(p, g, x, y, xh, g.range(2, 4), 0) + xh;
      x = draw_leaders(p, g, x, y, xh, x + 10 * xh) + xh;
      x = draw_word(p, g, x, y, xh, g.range(1, 3), 0) + xh;
      draw_leaders(p, g, x, y, xh, w - 10);
      continue;
    }
    if (pitch == 0 && kind_of_row == 5) {
      // Table: three cells with a wide gap.
      for (int cell = 0; cell < 3; ++cell) {
        int letters = g.range(2, 4);
        for (int i = 0; i < letters && x + 20 < w - 10; ++i) {
          x += draw_glyph(p, x, y, xh, g.ri(6) == 0 ? 5 : 0, xh * 2 / 3 + 2) + g.range(1, 3);
        }
        x += xh * 4 + g.range(0, 6);
      }
      continue;
    }
    while (x + 30 < w - 10) {
      x = draw_word(p, g, x, y, xh, g.range(2, 7), pitch);
      if (pitch > 0) {
        x += pitch;
      } else {
        int sp = g.ri(8) == 0 ? g.range(xh / 4, xh / 2) : g.range(xh / 2, xh);
        x += sp + g.range(1, 3);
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
  v.push_back({"words_small", make_words_page(420, 210, 7, 21, 0, true)});
  v.push_back({"words_mid", make_words_page(720, 400, 11, 22, 0, true)});
  v.push_back({"words_big", make_words_page(1000, 520, 20, 23, 0, true)});
  v.push_back({"words_plain", make_words_page(640, 300, 13, 24, 0, false)});
  v.push_back({"words_fixed", make_words_page(700, 300, 12, 25, 15, false)});
  v.push_back({"words_fixed_small", make_words_page(500, 220, 8, 26, 10, false)});
  v.push_back({"fixed_big", make_words_page(900, 450, 18, 27, 24, false)});
  v.push_back({"fixed_tiny", make_words_page(360, 180, 6, 28, 8, false)});
  v.push_back({"fixed_mid", make_words_page(640, 320, 14, 29, 18, false)});
  return v;
}
// Writes the text of a child to its pipe and ends the child.
[[noreturn]] void finish_child(int fd, const std::string &text) {
  size_t off = 0;
  while (off < text.size()) {
    ssize_t n = write(fd, text.data() + off, text.size() - off);
    if (n <= 0) {
      _exit(4);
    }
    off += static_cast<size_t>(n);
  }
  close(fd);
  _exit(0);
}

// Forks a child that runs fn(text); the parent returns the text. When fn returns true (the child
// goes on into the real make_words) the call returns true in the child with fd set.
bool fork_child(const std::function<bool(int, std::string &)> &fn, std::string &parent_text) {
  int fds[2];
  if (pipe(fds) != 0) {
    std::cerr << "pipe failed\n";
    std::exit(3);
  }
  std::cout.flush();
  std::cerr.flush();
  pid_t pid = fork();
  if (pid < 0) {
    std::cerr << "fork failed\n";
    std::exit(3);
  }
  if (pid == 0) {
    if (std::getenv("TOSPACE_LOG") != nullptr) {
      fprintf(stderr, "child %d of %d: %s\n", static_cast<int>(getpid()), static_cast<int>(getppid()), g_label.c_str());
    }
    close(fds[0]);
    std::string text;
    bool cont = fn(fds[1], text);
    if (cont) {
      return true;  // the caller goes on with the real make_words; the hook ends the child
    }
    finish_child(fds[1], text);
  }
  close(fds[1]);
  std::string all;
  char buf[65536];
  ssize_t n;
  while ((n = read(fds[0], buf, sizeof(buf))) > 0) {
    all.append(buf, static_cast<size_t>(n));
  }
  close(fds[0]);
  int status = 0;
  waitpid(pid, &status, 0);
  if (!WIFEXITED(status) || WEXITSTATUS(status) != 0) {
    std::cerr << "scenario child failed (status " << status << ") " << g_label << "\n";
    std::exit(3);
  }
  parent_text = all;
  return false;
}

// ---- the state file ----------------------------------------------------------------------------------------------

// Marks blobs as leaders (BTFT_LEADER), the way the column finder does: kind 1 marks the blobs that
// are small in both directions, kind 2 the narrow ones, kind 3 runs of 6 of every 9. The rows keep
// their repeated-set mark cleared, so the real find_repeated_chars of compute_block_pitch works on
// them.
void mark_leaders(TO_BLOCK_LIST *blks, int kind) {
  for (TO_BLOCK *tb : blocks_of(blks)) {
    for (TO_ROW *row : rows_of(tb)) {
      int k = 0;
      for (BLOBNBOX *b : boxes_of(row)) {
        TBOX bb = b->bounding_box();
        bool leader = kind == 1   ? (bb.width() <= 0.5f * row->xheight && bb.height() <= 0.5f * row->xheight)
                      : kind == 2 ? (bb.width() <= 0.4f * row->xheight)
                                  : (k % 9 < 6);
        ++k;
        if (leader && b->cblob() != nullptr && !b->joined_to_prev()) {
          b->set_flow(BTFT_LEADER);
        }
      }
      row->clear_rep_chars_marked();
    }
  }
}

void write_state_file(std::ostream &out, const fs::path &dir, const std::string &name,
                      TO_BLOCK_LIST *blocks, float gradient, bool testing_on) {
  for (TO_BLOCK *tb : blocks_of(blocks)) {
    for (TO_ROW *row : rows_of(tb)) {
      if (row->rep_words.length() != 0) {
        std::cerr << "the state has repeated char marks\n";
        std::exit(2);
      }
    }
  }
  std::ostringstream text;
  text << "GR " << F(gradient) << ' ' << B(testing_on) << '\n';
  write_state(text, blocks);
  std::string s = text.str();
  Lines lines;
  std::istringstream in(s);
  std::string line;
  while (std::getline(in, line)) {
    lines.push_back(line);
  }
  std::ofstream f(dir / (name + ".txt"), std::ios::binary);
  f << s;
  out << "STATE " << name << ' ' << lines.size() << ' ' << hex64(hash_lines(lines)) << '\n';
}

// ---- dumps of the results ----------------------------------------------------------------------------------------

std::string cells_text(ICOORDELT_LIST *cells) {
  std::string s;
  ICOORDELT_IT it(cells);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    if (!s.empty()) {
      s += ",";
    }
    s += N(it.data()->x()) + ":" + N(it.data()->y());
  }
  return s.empty() ? "-" : s;
}

std::string segs_text(FPSEGPT_LIST *segs) {
  std::string s;
  FPSEGPT_IT it(segs);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    FPSEGPT *p = it.data();
    s += " " + N(p->position()) + "," + B(p->faked) + "," + N(p->fake_count) + "," + N(p->cheap_cuts()) + "," +
         D(p->cost_function()) + "," + D(p->sum()) + "," + D(p->squares());
  }
  return s.empty() ? " -" : s;
}

uint64_t boxes_hash(TO_ROW *r) {
  uint64_t h = kBasis;
  for (BLOBNBOX *b : boxes_of(r)) {
    TBOX bb = b->bounding_box();
    mix(h, bb.left());
    mix(h, bb.bottom());
    mix(h, bb.right());
    mix(h, bb.top());
    mix(h, b->joined_to_prev() ? 1 : 0);
    mix(h, b->repeated_set());
  }
  return h;
}

// The decisions of the blocks and rows after compute_fixed_pitch.
void result_lines(Lines &l, TO_BLOCK_LIST *blks) {
  std::vector<TO_BLOCK *> tbs = blocks_of(blks);
  for (size_t bi = 0; bi < tbs.size(); ++bi) {
    TO_BLOCK *t = tbs[bi];
    l.push_back("K " + N(static_cast<long long>(bi)) + " " + N(static_cast<int>(t->pitch_decision)) + " " +
                F(t->fixed_pitch) + " " + F(t->kern_size) + " " + F(t->space_size) + " " + N(t->min_space) + " " +
                N(t->max_nonspace) + " " + F(t->pr_space) + " " + F(t->pr_nonsp));
    std::vector<TO_ROW *> rows = rows_of(t);
    for (size_t ri = 0; ri < rows.size(); ++ri) {
      TO_ROW *r = rows[ri];
      std::string id = N(static_cast<long long>(bi)) + " " + N(static_cast<long long>(ri));
      l.push_back("R " + id + " " + N(static_cast<int>(r->pitch_decision)) + " " + F(r->fixed_pitch) + " " +
                  F(r->fp_space) + " " + F(r->fp_nonsp) + " " + F(r->pr_space) + " " + F(r->pr_nonsp) + " " +
                  F(r->kern_size) + " " + F(r->space_size) + " " + N(r->min_space) + " " + N(r->max_nonspace) + " " +
                  N(r->space_threshold) + " " + B(r->used_dm_model) + " " + N(r->projection_left) + " " +
                  N(r->projection_right) + " " + N(r->projection.get_total()) + " " + N(r->rep_words.length()) + " " +
                  B(r->rep_chars_marked()) + " " + N(r->num_repeated_sets()) + " " + N(r->blob_list()->length()) +
                  " " + N(r->char_cells.length()) + " " + hex64(boxes_hash(r)));
      if (!r->char_cells.empty()) {
        l.push_back("CE " + id + " " + cells_text(&r->char_cells));
      }
      WERD_IT wit(&r->rep_words);
      for (wit.mark_cycle_pt(); !wit.cycled_list(); wit.forward()) {
        l.push_back("RW " + id + " " + word_line(wit.data()));
      }
    }
  }
}

// ---- the scenarios ---------------------------------------------------------------------------------------------------

struct Scenario {
  const char *name;
  Settings settings;
  bool fuzz = false;  // the settings are drawn at random (fuzz_settings)
};

// The parameters of the random scenarios and the values they take.
struct FuzzParam {
  const char *name;
  std::vector<const char *> values;
};

const std::vector<FuzzParam> kFuzz = {
    {"pitsync_linear_version", {"0", "1", "2", "3", "4", "5", "6", "7"}},
    {"textord_fast_pitch_test", {"0", "1"}},
    {"textord_blockndoc_fixed", {"0", "1"}},
    {"textord_pitch_scalebigwords", {"0", "1"}},
    {"textord_pitch_range", {"1", "2", "3", "5"}},
    {"textord_projection_scale", {"0.05", "0.2", "0.6"}},
    {"textord_balance_factor", {"0", "0.5", "1", "2"}},
    {"words_default_fixed_limit", {"0.1", "0.3", "0.6"}},
    {"words_default_fixed_space", {"0.5", "0.75", "1"}},
    {"textord_words_pitchsd_threshold", {"0.1", "0.2", "0.5"}},
    {"textord_words_def_fixed", {"0.01", "0.016", "0.05"}},
    {"textord_words_def_prop", {"0.05", "0.09", "0.3"}},
    {"textord_fpiqr_ratio", {"1", "1.5", "3"}},
    {"textord_max_pitch_iqr", {"0.1", "0.2", "0.8"}},
    {"textord_words_veto_power", {"1", "5", "10"}},
    {"textord_pitch_rowsimilarity", {"0.05", "0.08", "0.3"}},
    {"pitsync_joined_edge", {"0.5", "0.75", "1"}},
    {"textord_dotmatrix_gap", {"1", "3", "8"}},
    {"textord_words_maxspace", {"1.5", "3.5", "6"}},
    {"textord_wordstats_smooth_factor", {"0.05", "0.1", "0.3"}},
    {"textord_min_xheight", {"2", "10", "20"}},
    {"words_initial_lower", {"0.25", "0.5", "0.8"}},
    {"words_initial_upper", {"0.6", "1", "1.5"}},
    {"textord_words_min_minspace", {"0.2", "0.5", "0.9"}},
    {"textord_words_default_maxspace", {"1.5", "3.5", "6"}},
};

// 4 to 10 random parameters of kFuzz.
Settings fuzz_settings(Rng &g) {
  Settings s;
  int k = g.range(4, 10);
  for (int i = 0; i < k; ++i) {
    int p = g.ri(static_cast<int>(kFuzz.size()));
    int v = g.ri(static_cast<int>(kFuzz[static_cast<size_t>(p)].values.size()));
    s.push_back({kFuzz[static_cast<size_t>(p)].name, kFuzz[static_cast<size_t>(p)].values[static_cast<size_t>(v)], ""});
  }
  return s;
}

const std::vector<Scenario> kPitchScenarios = {
    {"base", {}},
    {"v0", {{"pitsync_linear_version", "0", "6"}}},
    {"v1", {{"pitsync_linear_version", "1", "6"}}},
    {"v2", {{"pitsync_linear_version", "2", "6"}}},
    {"v3", {{"pitsync_linear_version", "3", "6"}}},
    {"v4", {{"pitsync_linear_version", "4", "6"}}},
    {"v5", {{"pitsync_linear_version", "5", "6"}}},
    {"v7", {{"pitsync_linear_version", "7", "6"}}},
    {"fast", {{"textord_fast_pitch_test", "1", "0"}}},
    {"fast5", {{"textord_fast_pitch_test", "1", "0"}, {"pitsync_linear_version", "5", "6"}}},
    {"fast1", {{"textord_fast_pitch_test", "1", "0"}, {"pitsync_linear_version", "1", "6"}}},
    {"fast0", {{"textord_fast_pitch_test", "1", "0"}, {"pitsync_linear_version", "0", "6"}}},
    {"doc", {{"textord_blockndoc_fixed", "1", "0"}}},
    {"doc_fast", {{"textord_blockndoc_fixed", "1", "0"}, {"textord_fast_pitch_test", "1", "0"}}},
    {"doc_v1", {{"textord_blockndoc_fixed", "1", "0"}, {"pitsync_linear_version", "1", "6"}}},
    {"scale", {{"textord_pitch_scalebigwords", "1", "0"}, {"pitsync_linear_version", "0", "6"}}},
    {"scale5", {{"textord_pitch_scalebigwords", "1", "0"}, {"pitsync_linear_version", "5", "6"}}},
    {"bal0", {{"textord_balance_factor", "0", "1"}}},
    {"bal2", {{"textord_balance_factor", "2", "1"}, {"pitsync_linear_version", "1", "6"}}},
    {"range1", {{"textord_pitch_range", "1", "2"}, {"pitsync_linear_version", "1", "6"}}},
    {"range5", {{"textord_pitch_range", "5", "2"}, {"pitsync_linear_version", "5", "6"}}},
    {"allprop", {{"textord_all_prop", "1", "0"}}},
    {"fuzz0", {}, true},
    {"fuzz1", {}, true},
    {"fuzz2", {}, true},
    {"fuzz3", {}, true},
    {"fuzz4", {}, true},
    {"fuzz5", {}, true},
    {"fuzz6", {}, true},
    {"fuzz7", {}, true},
};

// ---- the direct calls ------------------------------------------------------------------------------------------------

struct Combo {
  const char *version;
  const char *fast;
};

// Rows with blobs and a positive x-height, at most `limit` of every block.
std::vector<std::pair<std::pair<size_t, size_t>, TO_ROW *>> usable_rows(const std::vector<TO_BLOCK *> &tbs,
                                                                         size_t limit) {
  std::vector<std::pair<std::pair<size_t, size_t>, TO_ROW *>> v;
  for (size_t bi = 0; bi < tbs.size(); ++bi) {
    std::vector<TO_ROW *> rows = rows_of(tbs[bi]);
    size_t taken = 0;
    for (size_t ri = 0; ri < rows.size() && taken < limit; ++ri) {
      TO_ROW *r = rows[ri];
      if (r->xheight > 0 && !r->blob_list()->empty() && r->projection.get_total() > 0) {
        v.push_back({{bi, ri}, r});
        ++taken;
      }
    }
  }
  return v;
}

std::string row_id(const std::pair<size_t, size_t> &id) {
  return N(static_cast<long long>(id.first)) + " " + N(static_cast<long long>(id.second));
}

void set_combo(CCStruct &cc, const char *version, const char *fast) {
  apply_settings(cc, {{"pitsync_linear_version", version, ""}, {"textord_fast_pitch_test", fast, ""}}, true);
}

// The three pitches tried on a row.
void row_pitches(TO_ROW *row, float pitches[3]) {
  float xh = row->xheight;
  pitches[0] = row->fixed_pitch > 0 ? row->fixed_pitch : xh * 0.7f;
  pitches[1] = xh * 0.5f + 1.0f;
  pitches[2] = xh + 3.0f;
}

// compute_pitch_sd, tune_row_pitch and tune_row_pitch2 on every row.
void direct_tune(Lines &l, CCStruct &cc, const std::vector<TO_BLOCK *> &tbs) {
  const Combo combos[] = {{"6", "0"}, {"5", "0"}, {"4", "0"}, {"3", "0"}, {"2", "0"}, {"1", "0"},
                          {"0", "0"}, {"7", "0"}, {"6", "1"}, {"5", "1"}, {"1", "1"}};
  const Combo tune_combos[] = {{"6", "0"}, {"5", "0"}, {"1", "0"}, {"0", "0"}, {"6", "1"}, {"1", "1"}};
  for (auto &entry : usable_rows(tbs, 6)) {
    TO_ROW *row = entry.second;
    std::string id = row_id(entry.first);
    float pitches[3];
    row_pitches(row, pitches);
    for (int pi = 0; pi < 3; ++pi) {
      float p = pitches[pi];
      float space = p * 0.6f;
      for (const Combo &c : combos) {
        set_combo(cc, c.version, c.fast);
        float sp_sd = 0.0f;
        int16_t mc = 0;
        ICOORDELT_LIST cells;
        float sd = compute_pitch_sd(row, &row->projection, row->projection_left, row->projection_right, space, p,
                                    sp_sd, mc, &cells, false);
        l.push_back("CPS " + id + " " + N(pi) + " " + c.version + c.fast + " " + F(sd) + " " + F(sp_sd) + " " +
                    N(mc) + " " + cells_text(&cells));
        cells.clear();
      }
      for (const Combo &c : tune_combos) {
        set_combo(cc, c.version, c.fast);
        float ip = p;
        float sp_sd = 0.0f;
        int16_t mc = 0;
        ICOORDELT_LIST cells;
        float sd = tune_row_pitch(row, &row->projection, row->projection_left, row->projection_right, space, ip,
                                  sp_sd, mc, &cells, false);
        l.push_back("TRP " + id + " " + N(pi) + " " + c.version + c.fast + " " + F(sd) + " " + F(ip) + " " +
                    F(sp_sd) + " " + N(mc) + " " + cells_text(&cells));
        cells.clear();
      }
      for (const Combo &c : {Combo{"6", "0"}, Combo{"1", "0"}, Combo{"5", "1"}}) {
        set_combo(cc, c.version, c.fast);
        float ip = p;
        float sp_sd = 0.0f;
        int16_t mc = 0;
        ICOORDELT_LIST cells;
        float sd = tune_row_pitch2(row, &row->projection, row->projection_left, row->projection_right, space, ip,
                                   sp_sd, mc, &cells, false);
        l.push_back("TP2 " + id + " " + N(pi) + " " + c.version + c.fast + " " + F(sd) + " " + F(ip) + " " +
                    F(sp_sd) + " " + N(mc) + " " + cells_text(&cells));
        cells.clear();
      }
    }
  }
}

// check_pitch_sync, check_pitch_sync2 and check_pitch_sync3 on the whole blob list of the rows.
void direct_sync(Lines &l, CCStruct &cc, const std::vector<TO_BLOCK *> &tbs) {
  for (auto &entry : usable_rows(tbs, 4)) {
    TO_ROW *row = entry.second;
    std::string id = row_id(entry.first);
    float pitches[3];
    row_pitches(row, pitches);
    int16_t count = static_cast<int16_t>(row->blob_list()->length());
    float scale = row->xheight * textord_projection_scale;
    for (int pi = 0; pi < 3; ++pi) {
      int16_t p = static_cast<int16_t>(pitches[pi]);
      for (int16_t err : {2, 1, 3}) {
        BLOBNBOX_IT it(row->blob_list());
        {
          FPSEGPT_LIST segs;
          double s = check_pitch_sync(&it, count, p, err, &row->projection, &segs);
          l.push_back("SY1 " + id + " " + N(p) + " " + N(err) + " " + D(s) + segs_text(&segs));
        }
        for (const Combo &c : {Combo{"1", "0"}, Combo{"6", "0"}, Combo{"6", "1"}}) {
          set_combo(cc, c.version, c.fast);
          for (int range = 0; range < 3; ++range) {
            int16_t start = range == 0 ? 0 : (range == 1 ? 2 : 7);
            int16_t end = range == 0 ? 0 : (range == 1 ? 3 : 1);
            FPSEGPT_LIST segs;
            int16_t occ = -7;
            double s = check_pitch_sync2(&it, count, p, err, &row->projection, row->projection_left,
                                         row->projection_right, scale, occ, &segs, start, end);
            l.push_back("SY2 " + id + " " + N(p) + " " + N(err) + " " + c.version + c.fast + " " + N(start) + " " +
                        N(end) + " " + D(s) + " " + N(occ) + segs_text(&segs));
          }
        }
        for (int16_t zero : {0, 1}) {
          for (int16_t fast = 0; fast < 2; ++fast) {
            set_combo(cc, "6", fast ? "1" : "0");
            FPSEGPT_LIST segs;
            int16_t occ = -7;
            double s = check_pitch_sync3(row->projection_left, row->projection_right, zero, p, err, &row->projection,
                                         scale, occ, &segs, fast ? 3 : 0, fast ? 4 : 0);
            l.push_back("SY3 " + id + " " + N(p) + " " + N(err) + " " + N(zero) + " " + N(fast) + " " + D(s) + " " +
                        N(occ) + segs_text(&segs));
          }
        }
        set_combo(cc, "6", "0");
      }
    }
  }
}

struct Direct {
  const char *name;
  std::function<void(Lines &, CCStruct &, const std::vector<TO_BLOCK *> &)> fn;
};

const std::vector<Direct> kDirects = {
    {"tune", [](Lines &l, CCStruct &cc, const std::vector<TO_BLOCK *> &tbs) { direct_tune(l, cc, tbs); }},
    {"sync", [](Lines &l, CCStruct &cc, const std::vector<TO_BLOCK *> &tbs) { direct_sync(l, cc, tbs); }},
};

// ---- standalone rows ---------------------------------------------------------------------------------------------

// Runs fn in a child process. The text that fn returns is the result; when the child ends with an
// ASSERT_HOST (SIGABRT) the result is "ASSERT". Any other end is a failure of the harness.
std::string guarded(const std::function<std::string()> &fn) {
  int fds[2];
  if (pipe(fds) != 0) {
    std::cerr << "pipe failed\n";
    std::exit(3);
  }
  std::cout.flush();
  std::cerr.flush();
  pid_t pid = fork();
  if (pid < 0) {
    std::cerr << "fork failed\n";
    std::exit(3);
  }
  if (pid == 0) {
    close(fds[0]);
    std::string text = fn();
    size_t off = 0;
    while (off < text.size()) {
      ssize_t n = write(fds[1], text.data() + off, text.size() - off);
      if (n <= 0) {
        _exit(4);
      }
      off += static_cast<size_t>(n);
    }
    close(fds[1]);
    _exit(0);
  }
  close(fds[1]);
  std::string all;
  char buf[65536];
  ssize_t n;
  while ((n = read(fds[0], buf, sizeof(buf))) > 0) {
    all.append(buf, static_cast<size_t>(n));
  }
  close(fds[0]);
  int status = 0;
  waitpid(pid, &status, 0);
  if (WIFEXITED(status) && WEXITSTATUS(status) == 0) {
    return all;
  }
  if (WIFSIGNALED(status) && WTERMSIG(status) == SIGABRT) {
    return "ASSERT";
  }
  std::cerr << "standalone child failed (status " << status << ")\n";
  std::exit(3);
}

// A blob that is a filled rectangle: the outline walks right, up, left and down.
C_BLOB *make_rect_blob(int left, int bottom, int right, int top) {
  std::vector<DIR128> steps;
  for (int x = left; x < right; ++x) {
    steps.emplace_back(2 << (DIRBITS - 2));
  }
  for (int y = bottom; y < top; ++y) {
    steps.emplace_back(3 << (DIRBITS - 2));
  }
  for (int x = right; x > left; --x) {
    steps.emplace_back(0 << (DIRBITS - 2));
  }
  for (int y = top; y > bottom; --y) {
    steps.emplace_back(1 << (DIRBITS - 2));
  }
  return new C_BLOB(new C_OUTLINE(ICOORD(left, bottom), steps.data(), static_cast<int16_t>(steps.size())));
}

// The cut points and the cell search on rows of rectangles that have nothing to do with a page:
// narrow and very wide blobs, gaps of 0 to 24 pixels and every pitch from 3 on, so that the lattice
// of check_pitch_sync runs out of legal cuts (make_illegal_segment) and the asserts of the three
// functions fire (the result is then "ASSERT"). Every call runs in a child process.
void run_standalone(std::ostream &out) {
  CCStruct cc;
  Lines l;
  const int pitches[] = {3, 4, 5, 7, 10, 14, 20, 30};
  const int errors[] = {0, 1, 2, 3, 5};
  for (int k = 0; k < 40; ++k) {
    Rng g = make_rng(777, 50, k);
    TO_ROW row;
    row.xheight = 10.0f;
    row.set_limits(0.0f, 12.0f);
    BLOBNBOX_IT blob_it(row.blob_list());
    int n = g.range(2, 12);
    int x = g.range(0, 10);
    for (int i = 0; i < n; ++i) {
      int left = i == 0 ? x : x + g.range(0, 24);
      int w = g.range(2, 40);
      int h = g.range(6, 14);
      blob_it.add_to_end(new BLOBNBOX(make_rect_blob(left, 0, left + w, h)));
      x = left + w;
    }
    row.compute_vertical_projection();
    for (int pitch : pitches) {
      for (int err : errors) {
        std::string id = N(k) + " " + N(pitch) + " " + N(err);
        l.push_back("A " + id + " " + guarded([&]() {
          BLOBNBOX_IT it(row.blob_list());
          FPSEGPT_LIST segs;
          double s = check_pitch_sync(&it, static_cast<int16_t>(n), static_cast<int16_t>(pitch),
                                      static_cast<int16_t>(err), &row.projection, &segs);
          return D(s) + segs_text(&segs);
        }));
        for (int version : {1, 6}) {
          std::string v = N(version);
          l.push_back("B " + id + " " + v + " " + guarded([&]() {
            set_combo(cc, v.c_str(), "0");
            BLOBNBOX_IT it(row.blob_list());
            FPSEGPT_LIST segs;
            int16_t occ = -7;
            double s = check_pitch_sync2(&it, static_cast<int16_t>(n), static_cast<int16_t>(pitch),
                                         static_cast<int16_t>(err), &row.projection, row.projection_left,
                                         row.projection_right, 2.0f, occ, &segs, 0, 0);
            return D(s) + " " + N(occ) + segs_text(&segs);
          }));
        }
        l.push_back("C " + id + " " + guarded([&]() {
          FPSEGPT_LIST segs;
          int16_t occ = -7;
          double s = check_pitch_sync3(row.projection_left, row.projection_right, 0, static_cast<int16_t>(pitch),
                                       static_cast<int16_t>(err), &row.projection, 2.0f, occ, &segs, 0, 0);
          return D(s) + " " + N(occ) + segs_text(&segs);
        }));
      }
    }
  }
  emit(out, "standalone", l);
}

// ---- a configuration of one page ----------------------------------------------------------------------------------

struct Config {
  const char *name;
  int kind;  // see make_blocks
  PageSegMode psm;
  Settings pre;     // set before TextordPage, restored after
  int leaders = 0;  // 1: mark small blobs as leaders, 2: narrow blobs, 3: runs of blobs (see mark_leaders)
};

const std::vector<Config> kConfigs = {
    {"c1", 1, PSM_SINGLE_BLOCK, {}},
    {"c2", 5, PSM_SINGLE_BLOCK, {}},
    {"c3", 0, PSM_SINGLE_BLOCK, {{"textord_all_prop", "1", "0"}}},
};

// Configurations for the small pages: a single line and three with leader blobs.
const std::vector<Config> kSmallConfigs = {
    {"c4", 1, PSM_SINGLE_LINE, {}},
    {"r1", 1, PSM_SINGLE_BLOCK, {}, 1},
    {"r2", 1, PSM_SINGLE_BLOCK, {}, 2},
    {"r3", 1, PSM_SINGLE_BLOCK, {}, 3},
};

void run_config(std::ostream &out, const fs::path &state_dir, const std::string &key, const Pages &pg,
                const Config &cfg, int config_index, uint64_t seed) {
  CCStruct cc;
  Textord tx(&cc);
  std::string state_name = key + "." + cfg.name;
  out << "C " << cfg.name << '\n';
  tesseract::BLOCK_LIST *blocks = make_blocks(cfg.kind, pg.w, pg.h);
  TO_BLOCK_LIST tbs;
  BLOBNBOX_LIST diacritic_blobs;
  float gradient = -7.0f;
  Image grey(nullptr);
  Image thr(nullptr);
  apply_settings(cc, cfg.pre, true);

  g_hooks.before_cft = [&](tesseract::ICOORD page_tr, TO_BLOCK_LIST *blks, float grad, bool testing_on) {
    if (cfg.leaders != 0) {
      mark_leaders(blks, cfg.leaders);
    }
    write_state_file(out, state_dir, state_name, blks, grad, testing_on);
    int scn_index = 0;
    for (const Scenario &s : kPitchScenarios) {
      int idx = scn_index++;
      std::string text;
      g_label = state_name + " " + s.name;
      bool in_child = fork_child(
          [&](int fd, std::string &) -> bool {
            Rng g = make_rng(seed, config_index, idx);
            apply_settings(cc, s.fuzz ? fuzz_settings(g) : s.settings, true);
            real_compute_fixed_pitch(page_tr, blks, grad, testing_on);
            Lines l;
            result_lines(l, blks);
            std::ostringstream os;
            emit(os, std::string("pitch.") + s.name, l);
            finish_child(fd, os.str());
          },
          text);
      (void)in_child;
      out << text;
    }
    for (const Direct &d : kDirects) {
      std::string text;
      g_label = state_name + " direct " + d.name;
      fork_child(
          [&](int fd, std::string &) -> bool {
            real_compute_fixed_pitch(page_tr, blks, grad, testing_on);
            Lines l;
            d.fn(l, cc, blocks_of(blks));
            std::ostringstream os;
            emit(os, std::string("d_") + d.name, l);
            finish_child(fd, os.str());
          },
          text);
      out << text;
    }
  };
  try {
    tx.TextordPage(cfg.psm, FCOORD(1.0f, 0.0f), pg.w, pg.h, pg.img, thr, grey, false, &diacritic_blobs, blocks,
                   &tbs, &gradient);
  } catch (const Stop &) {
  }
  g_hooks = Hooks();
  apply_settings(cc, cfg.pre, false);
  out.flush();
}

void run_image(std::ostream &out, const fs::path &state_dir, const std::string &key, Pix *bin, uint64_t seed) {
  Pages pg;
  pg.bin = bin;
  pg.img = Image(bin);
  pg.w = static_cast<int>(pixGetWidth(bin));
  pg.h = static_cast<int>(pixGetHeight(bin));
  out << "I " << key << ' ' << pg.w << ' ' << pg.h << ' ' << seed << '\n';
  int index = 0;
  for (const Config &c : kConfigs) {
    run_config(out, state_dir, key, pg, c, index++, seed);
  }
  if (static_cast<long long>(pg.w) * pg.h <= 1500000) {
    for (const Config &c : kSmallConfigs) {
      run_config(out, state_dir, key, pg, c, index++, seed);
    }
  }
}

// The names of the "<prefix>*__0.pnm" or "mono__*.pnm" files of a directory, sorted.
std::vector<std::string> list_pages(const fs::path &dir, const std::string &prefix, const std::string &suffix,
                                    bool skip_rect) {
  std::vector<std::string> names;
  if (fs::exists(dir)) {
    for (const auto &e : fs::directory_iterator(dir)) {
      std::string name = e.path().filename().string();
      if (!e.is_regular_file() || e.path().extension() != ".pnm" || name.size() <= suffix.size() ||
          name.compare(name.size() - suffix.size(), suffix.size(), suffix) != 0 ||
          name.compare(0, prefix.size(), prefix) != 0) {
        continue;
      }
      if (skip_rect && name.rfind("rect__", 0) == 0) {
        continue;
      }
      names.push_back(name);
    }
  }
  std::sort(names.begin(), names.end());
  return names;
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 4) {
    std::cerr << "usage: harness BINARIZE_DIR MONO_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("TOPITCH_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path mono = argv[2];
  fs::path out_dir = argv[3];
  fs::path state_dir = out_dir / "states";
  fs::create_directories(state_dir);
  std::ofstream out(out_dir / "topitch-expected.txt");
  out << "TESS_TOPITCH_REFERENCE 2\n";

  const char *only = std::getenv("TOPITCH_ONLY");
  int images = 0;
  uint64_t seed = 1;
  std::vector<Synthetic> synthetic = make_synthetic();
  for (Synthetic &s : synthetic) {
    if (only == nullptr || ("synthetic__" + s.name).find(only) != std::string::npos) {
      run_image(out, state_dir, "synthetic__" + s.name, s.bin, seed);
      ++images;
    }
    ++seed;
    pixDestroy(&s.bin);
  }
  for (const std::string &name : list_pages(binarize, "", "__0.pnm", true)) {
    if (only != nullptr && name.find(only) == std::string::npos) {
      continue;
    }
    Pix *bin = pixRead((binarize / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    run_image(out, state_dir, name.substr(0, name.size() - 4), bin, seed++);
    ++images;
    pixDestroy(&bin);
  }
  for (const std::string &name : list_pages(mono, "mono__", ".pnm", false)) {
    if (only != nullptr && name.find(only) == std::string::npos) {
      continue;
    }
    Pix *bin = pixRead((mono / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    run_image(out, state_dir, name.substr(0, name.size() - 4), bin, seed++);
    ++images;
    pixDestroy(&bin);
  }
  out << "STANDALONE\n";
  run_standalone(out);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
