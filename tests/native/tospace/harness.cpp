// Native reference for textord/wordseg.cpp, textord/tospace.cpp and textord/gap_map.cpp. Everything
// is the real upstream code: the real TextordPage runs find_components, make_rows (or
// make_single_row), the baselines and the real compute_fixed_pitch on every page.
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped. Only method 0 is used.
//   OUT_DIR       receives tospace-expected.txt and states/<name>.txt (the TO_ROWs, see below).
//
// How the run is cut (ld --wrap, see build.sh): make_words of wordseg.cpp calls compute_fixed_pitch
// (topitch.cpp, ported later) and then to_spacing and make_real_words. The harness wraps
// compute_fixed_pitch: the wrapper calls the REAL compute_fixed_pitch with the same arguments, so
// nothing is substituted and the TO_ROWs are exactly what the real make_words works on. Then it
//   1. writes the state: every TO_BLOCK, TO_ROW (all the members the word segmentation reads, the
//      baseline spline, the repeated char words) and BLOBNBOX with its outlines, to
//      states/<image>.<config>.txt. The managed test rebuilds identical TO_ROWs from that file, so it
//      does not depend on the port of makerow, baselinedetect or topitch;
//   2. forks one child per scenario. A child sets its parameters and either returns from the
//      wrapper, so that the real make_words goes on with the real to_spacing and make_real_words
//      (then the second wrapper, of make_words, dumps the result and the child exits), or runs
//      direct calls of the functions of the three files. A fork gives every scenario the same
//      untouched state.
// make_single_word (PSM 8 and 10) is wrapped the same way: state, the real call, the result.
//
// Blocks with a row that the real make_real_words gives to fixed_pitch_words (topitch / fpchop,
// ported later) are not compared in the scenarios that do not force proportional words: the line
// "BKSKIP" stands for them. textord_force_make_prop_words, textord_chopper_test and the blocks that
// are not text compare every block.
//
// Output: "I <key> <w> <h> <seed>" starts an image, "C <config>" a configuration, then sections. A
// section is "S <name> <count> <hash>" followed by the lines of the section: all of them when there
// are at most 40 (or when the environment variable TOSPACE_FULL is set), otherwise the first 12 and
// the last 4. The hash covers every line. The managed test
// (tests/Tesseract.Managed.Tests/Textord/TospaceDifferentialTests.cs) repeats every operation and
// must write the identical lines: keep both files in step.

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

// ---- the wrapped calls ----------------------------------------------------------------------------

namespace {
struct Stop {};

struct Hooks {
  // After the real compute_fixed_pitch. Returns false to stop the run, true to go on with the real
  // make_words (to_spacing and make_real_words).
  std::function<bool(tesseract::ICOORD, tesseract::TO_BLOCK_LIST *)> after_cft;
  // After the real make_words.
  std::function<void(tesseract::TO_BLOCK_LIST *)> after_mw;
  // Around make_single_word: before the call and after it.
  std::function<void(bool, tesseract::TO_ROW_LIST *, tesseract::ROW_LIST *)> before_msw;
  std::function<void(bool, tesseract::TO_ROW_LIST *, tesseract::ROW_LIST *)> after_msw;
};
Hooks g_hooks;
}  // namespace

extern "C" {
void __real__ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb(
    tesseract::ICOORD, tesseract::TO_BLOCK_LIST *, float, bool);
void __real__ZN9tesseract10make_wordsEPNS_7TextordENS_6ICOORDEfPNS_13TO_BLOCK_LISTE(
    tesseract::Textord *, tesseract::ICOORD, float, tesseract::TO_BLOCK_LIST *);
void __real__ZN9tesseract16make_single_wordEbPNS_11TO_ROW_LISTEPNS_8ROW_LISTE(
    bool, tesseract::TO_ROW_LIST *, tesseract::ROW_LIST *);

void __wrap__ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb(
    tesseract::ICOORD page_tr, tesseract::TO_BLOCK_LIST *blocks, float gradient, bool testing_on) {
  __real__ZN9tesseract19compute_fixed_pitchENS_6ICOORDEPNS_13TO_BLOCK_LISTEfb(page_tr, blocks,
                                                                              gradient, testing_on);
  if (g_hooks.after_cft && !g_hooks.after_cft(page_tr, blocks)) {
    throw Stop{};
  }
}

void __wrap__ZN9tesseract10make_wordsEPNS_7TextordENS_6ICOORDEfPNS_13TO_BLOCK_LISTE(
    tesseract::Textord *textord, tesseract::ICOORD page_tr, float gradient,
    tesseract::TO_BLOCK_LIST *blocks) {
  __real__ZN9tesseract10make_wordsEPNS_7TextordENS_6ICOORDEfPNS_13TO_BLOCK_LISTE(textord, page_tr,
                                                                                gradient, blocks);
  if (g_hooks.after_mw) {
    g_hooks.after_mw(blocks);
  }
  throw Stop{};
}

void __wrap__ZN9tesseract16make_single_wordEbPNS_11TO_ROW_LISTEPNS_8ROW_LISTE(
    bool one_blob, tesseract::TO_ROW_LIST *rows, tesseract::ROW_LIST *real_rows) {
  if (g_hooks.before_msw) {
    g_hooks.before_msw(one_blob, rows, real_rows);
  }
  __real__ZN9tesseract16make_single_wordEbPNS_11TO_ROW_LISTEPNS_8ROW_LISTE(one_blob, rows,
                                                                          real_rows);
  if (g_hooks.after_msw) {
    g_hooks.after_msw(one_blob, rows, real_rows);
    throw Stop{};
  }
  // A direct call of the scenarios: no run to cut.
}
}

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
    << box_text(b->red_box) << ' ' << B(b->owns_cblob_) << ' ' << (b->cblob_ptr != nullptr ? 1 : 0)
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
    << r->blob_list()->length() << '\n';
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

// ---- dumps of the results ----------------------------------------------------------------------------------

std::string spacing_text(TO_ROW *r) {
  return N(r->min_space) + " " + N(r->max_nonspace) + " " + N(r->space_threshold) + " " +
         F(r->space_size) + " " + F(r->kern_size);
}

std::string to_row_result(TO_ROW *r) {
  return "TRR " + N(static_cast<int>(r->pitch_decision)) + " " + spacing_text(r) + " " +
         F(r->pr_space) + " " + F(r->pr_nonsp) + " " + F(r->fixed_pitch) + " " + F(r->xheight) +
         " " + N(r->blob_list()->length()) + " " + N(r->rep_words.length());
}

// Does the real make_real_words give a row of the block to fixed_pitch_words?
bool block_has_fixed_row(TO_BLOCK *tb) {
  if (textord_chopper_test || textord_force_make_prop_words) {
    return false;
  }
  POLY_BLOCK *pb = tb->block->pdblk.poly_block();
  if (pb != nullptr && !pb->IsText()) {
    return false;
  }
  for (TO_ROW *r : rows_of(tb)) {
    if (!r->blob_list()->empty() && (r->pitch_decision == PITCH_DEF_FIXED || r->pitch_decision == PITCH_CORR_FIXED)) {
      return true;
    }
  }
  return false;
}

void result_lines(Lines &l, const std::vector<TO_BLOCK *> &tbs, const std::vector<bool> &skipped) {
  for (size_t i = 0; i < tbs.size(); ++i) {
    TO_BLOCK *tb = tbs[i];
    if (skipped[i]) {
      l.push_back("BKSKIP " + N(i));
      continue;
    }
    l.push_back("BK " + N(i));
    for (TO_ROW *r : rows_of(tb)) {
      l.push_back(to_row_result(r));
    }
    tesseract::BLOCK *blk = tb->block;
    l.push_back("RB " + B(blk->prop()) + " " + N(blk->fixed_pitch()) + " " + N(blk->kern()) + " " +
                N(blk->space()) + " " + N(blk->row_list()->length()));
    ROW_IT ri(blk->row_list());
    for (ri.mark_cycle_pt(); !ri.cycled_list(); ri.forward()) {
      l.push_back(row_line(ri.data()));
      WERD_IT wi(ri.data()->word_list());
      for (wi.mark_cycle_pt(); !wi.cycled_list(); wi.forward()) {
        l.push_back(word_line(wi.data()));
      }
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
  return v;
}

// ---- the scenarios ---------------------------------------------------------------------------------------

struct Scenario {
  const char *name;
  Settings settings;
  bool fuzz = false;  // the settings are drawn at random (fuzz_settings)
  int rep_mode = 0;   // 1 or 2: mutate_reps before the words are made
};

// The parameters of the random scenarios and the values they take.
struct FuzzParam {
  const char *name;
  std::vector<const char *> values;
};

const std::vector<FuzzParam> kFuzz = {
    {"tosp_old_to_method", {"0", "1"}},
    {"tosp_old_to_constrain_sp_kn", {"0", "1"}},
    {"tosp_only_use_prop_rows", {"0", "1"}},
    {"tosp_force_wordbreak_on_punct", {"0", "1"}},
    {"tosp_use_pre_chopping", {"0", "1"}},
    {"tosp_old_to_bug_fix", {"0", "1"}},
    {"tosp_block_use_cert_spaces", {"0", "1"}},
    {"tosp_row_use_cert_spaces", {"0", "1"}},
    {"tosp_narrow_blobs_not_cert", {"0", "1"}},
    {"tosp_row_use_cert_spaces1", {"0", "1"}},
    {"tosp_recovery_isolated_row_stats", {"0", "1"}},
    {"tosp_only_small_gaps_for_kern", {"0", "1"}},
    {"tosp_all_flips_fuzzy", {"0", "1"}},
    {"tosp_fuzzy_limit_all", {"0", "1"}},
    {"tosp_stats_use_xht_gaps", {"0", "1"}},
    {"tosp_use_xht_gaps", {"0", "1"}},
    {"tosp_only_use_xht_gaps", {"0", "1"}},
    {"tosp_rule_9_test_punct", {"0", "1"}},
    {"tosp_flip_fuzz_kn_to_sp", {"0", "1"}},
    {"tosp_flip_fuzz_sp_to_kn", {"0", "1"}},
    {"tosp_improve_thresh", {"0", "1"}},
    {"gapmap_use_ends", {"0", "1"}},
    {"gapmap_no_isolated_quanta", {"0", "1"}},
    {"tosp_enough_space_samples_for_median", {"1", "2", "3", "6"}},
    {"tosp_redo_kern_limit", {"3", "10", "30"}},
    {"tosp_few_samples", {"5", "40", "100"}},
    {"tosp_short_row", {"5", "20", "60"}},
    {"tosp_sanity_method", {"0", "1", "2"}},
    {"tosp_threshold_bias1", {"0", "0.3", "0.7"}},
    {"tosp_threshold_bias2", {"0", "0.5", "1.5", "2.5"}},
    {"tosp_narrow_fraction", {"0.1", "0.3", "0.6"}},
    {"tosp_narrow_aspect_ratio", {"0.2", "0.48", "0.9"}},
    {"tosp_wide_fraction", {"0", "0.3", "0.52", "0.8"}},
    {"tosp_wide_aspect_ratio", {"0", "0.6", "1.5"}},
    {"tosp_fuzzy_space_factor", {"0.3", "0.6", "1.0"}},
    {"tosp_fuzzy_space_factor1", {"0.3", "0.5", "0.8"}},
    {"tosp_fuzzy_space_factor2", {"0.5", "0.72", "1.1"}},
    {"tosp_gap_factor", {"0.5", "0.83", "1.2"}},
    {"tosp_kern_gap_factor1", {"1", "2", "4"}},
    {"tosp_kern_gap_factor2", {"0.8", "1.3", "3"}},
    {"tosp_kern_gap_factor3", {"0", "1.5", "2.5", "5"}},
    {"tosp_ignore_big_gaps", {"-1", "0", "1.2", "2.5", "1000"}},
    {"tosp_ignore_very_big_gaps", {"1.5", "3.5", "10"}},
    {"tosp_rep_space", {"0.5", "1.6", "5"}},
    {"tosp_enough_small_gaps", {"0.3", "0.65", "0.95"}},
    {"tosp_table_kn_sp_ratio", {"1", "2.25", "4"}},
    {"tosp_table_xht_sp_ratio", {"0.1", "0.33", "0.8"}},
    {"tosp_table_fuzzy_kn_sp_ratio", {"0", "1.5", "3", "6"}},
    {"tosp_fuzzy_kn_fraction", {"0", "0.2", "0.5", "0.9"}},
    {"tosp_fuzzy_sp_fraction", {"0", "0.2", "0.5", "0.9"}},
    {"tosp_min_sane_kn_sp", {"1", "1.5", "3"}},
    {"tosp_init_guess_kn_mult", {"1.2", "2.2", "4"}},
    {"tosp_init_guess_xht_mult", {"0.1", "0.28", "0.5"}},
    {"tosp_max_sane_kn_thresh", {"1", "5", "10"}},
    {"tosp_flip_caution", {"0", "1.5", "5"}},
    {"tosp_large_kerning", {"0.05", "0.19", "0.5"}},
    {"tosp_dont_fool_with_small_kerns", {"-1", "0", "1", "3"}},
    {"tosp_near_lh_edge", {"0", "0.2", "0.6"}},
    {"tosp_silly_kn_sp_gap", {"0.05", "0.2", "0.5"}},
    {"tosp_pass_wide_fuzz_sp_to_context", {"0", "0.4", "0.75", "1.5"}},
};

// 4 to 10 random parameters of kFuzz, and the forced proportional words.
Settings fuzz_settings(Rng &g) {
  Settings s;
  s.push_back({"textord_force_make_prop_words", "1", "0"});
  int k = g.range(4, 10);
  for (int i = 0; i < k; ++i) {
    int p = g.ri(static_cast<int>(kFuzz.size()));
    int v = g.ri(static_cast<int>(kFuzz[static_cast<size_t>(p)].values.size()));
    s.push_back({kFuzz[static_cast<size_t>(p)].name, kFuzz[static_cast<size_t>(p)].values[static_cast<size_t>(v)], ""});
  }
  return s;
}

// Every scenario below the first one forces the proportional words, so that the blocks with rows of
// fixed pitch are compared as well.
const std::vector<Scenario> kWordScenarios = {
    {"base", {}},
    {"force", {{"textord_force_make_prop_words", "1", "0"}}},
    {"chop", {{"textord_chopper_test", "1", "0"}}},
    {"oldto",
     {{"textord_force_make_prop_words", "1", "0"},
      {"tosp_old_to_method", "1", "0"},
      {"tosp_old_to_constrain_sp_kn", "1", "0"},
      {"tosp_old_to_bug_fix", "1", "0"}}},
    {"prechop",
     {{"textord_force_make_prop_words", "1", "0"},
      {"tosp_use_pre_chopping", "1", "0"},
      {"tosp_improve_thresh", "1", "0"}}},
    {"noxht",
     {{"textord_force_make_prop_words", "1", "0"},
      {"tosp_stats_use_xht_gaps", "0", "1"},
      {"tosp_use_xht_gaps", "0", "1"},
      {"tosp_only_small_gaps_for_kern", "1", "0"},
      {"tosp_threshold_bias1", "0.4", "0"},
      {"tosp_threshold_bias2", "0.5", "0"},
      {"tosp_sanity_method", "0", "1"}}},
    {"flips",
     {{"textord_force_make_prop_words", "1", "0"},
      {"tosp_force_wordbreak_on_punct", "1", "0"},
      {"tosp_all_flips_fuzzy", "1", "0"},
      {"tosp_flip_fuzz_sp_to_kn", "0", "1"},
      {"tosp_flip_fuzz_kn_to_sp", "0", "1"},
      {"tosp_rule_9_test_punct", "1", "0"},
      {"tosp_only_use_xht_gaps", "1", "0"},
      {"tosp_dont_fool_with_small_kerns", "1.5", "-1"},
      {"tosp_row_use_cert_spaces1", "0", "1"},
      {"tosp_recovery_isolated_row_stats", "0", "1"}}},
    {"gapmap",
     {{"textord_force_make_prop_words", "1", "0"},
      {"gapmap_use_ends", "1", "0"},
      {"gapmap_no_isolated_quanta", "1", "0"},
      {"tosp_ignore_big_gaps", "0", "-1"},
      {"tosp_only_use_prop_rows", "0", "1"}}},
    {"certs",
     {{"textord_force_make_prop_words", "1", "0"},
      {"tosp_ignore_big_gaps", "1.5", "-1"},
      {"tosp_wide_aspect_ratio", "0.7", "0"},
      {"tosp_narrow_blobs_not_cert", "0", "1"},
      {"tosp_block_use_cert_spaces", "0", "1"},
      {"tosp_row_use_cert_spaces", "0", "1"},
      {"tosp_fuzzy_limit_all", "0", "1"},
      {"tosp_near_lh_edge", "0.3", "0"},
      {"tosp_flip_caution", "3", "0"}}},
    {"widefrac",
     {{"textord_force_make_prop_words", "1", "0"},
      {"tosp_wide_fraction", "0", "0.52"},
      {"tosp_use_pre_chopping", "1", "0"},
      {"tosp_old_to_method", "1", "0"},
      {"tosp_ignore_big_gaps", "1000", "-1"}}},
    {"bias2",
     {{"textord_force_make_prop_words", "1", "0"},
      {"tosp_threshold_bias2", "2.5", "0"},
      {"tosp_rep_space", "5", "1.6"},
      {"tosp_pass_wide_fuzz_sp_to_context", "0", "0.75"}}},
    {"repbol", {{"textord_force_make_prop_words", "1", "0"}}, false, 1},
    {"repeol", {{"textord_force_make_prop_words", "1", "0"}}, false, 2},
    {"fuzz0", {}, true},
    {"fuzz1", {}, true},
    {"fuzz2", {}, true},
    {"fuzz3", {}, true},
    {"fuzz4", {}, true},
    {"fuzz5", {}, true},
    {"fuzz6", {}, true},
    {"fuzz7", {}, true},
    {"fuzz8", {}, true},
    {"fuzz9", {}, true},
};

std::string gapmap_text(size_t i, GAPMAP &gm) {
  uint64_t h = kBasis;
  if (gm.map != nullptr) {
    for (int k = 0; k <= gm.map_max; ++k) {
      mix(h, gm.map[k]);
    }
  }
  return "GM " + N(i) + " " + N(gm.total_rows) + " " + N(gm.min_left) + " " + N(gm.max_right) + " " +
         N(gm.bucket_size) + " " + N(gm.map_max) + " " + B(gm.any_tabs) + " " + hex64(h);
}

// Rows with repeated char words in places that the layout of the pages does not give: with mode 1 the
// blobs up to the end of the second repeated word are cut off, so that the row starts after two of
// them (the repeated word at the start of the row, followed by another); with mode 2 the blobs from
// the start of the last but one repeated word on are cut off, so that two of them are after the
// last blob. Only rows with at least three repeated words are changed.
void mutate_reps(const std::vector<TO_BLOCK *> &tbs, int mode) {
  for (TO_BLOCK *tb : tbs) {
    for (TO_ROW *row : rows_of(tb)) {
      if (row->rep_words.length() < 3 || row->blob_list()->empty()) {
        continue;
      }
      std::vector<WERD *> reps;
      WERD_IT wit(&row->rep_words);
      for (wit.mark_cycle_pt(); !wit.cycled_list(); wit.forward()) {
        reps.push_back(wit.data());
      }
      int limit = mode == 1 ? reps[1]->bounding_box().right() : reps[reps.size() - 2]->bounding_box().left();
      BLOBNBOX_IT it(row->blob_list());
      for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
        TBOX b = it.data()->bounding_box();
        bool cut = mode == 1 ? b.left() <= limit : b.right() >= limit;
        if (cut) {
          it.extract();
        }
      }
      BLOBNBOX_IT first(row->blob_list());
      while (!first.empty()) {
        first.move_to_first();
        if (!first.data()->joined_to_prev()) {
          break;
        }
        first.extract();
      }
    }
  }
}

// The calls that make_real_words and the stages before it make, done by hand: the gap map and the
// block statistics (read only), then the queries of table_gap.
void observe(std::ostream &os, const std::string &prefix, Textord &tx, const std::vector<TO_BLOCK *> &tbs, Rng &g) {
  Lines l;
  for (size_t i = 0; i < tbs.size(); ++i) {
    GAPMAP gm(tbs[i]);
    l.push_back(gapmap_text(i, gm));
    bool old_prop = false;
    int16_t space_w = 0;
    int16_t non_w = 0;
    tx.block_spacing_stats(tbs[i], &gm, old_prop, space_w, non_w);
    l.push_back("BS " + N(i) + " " + B(old_prop) + " " + N(space_w) + " " + N(non_w));
    TBOX bb = tbs[i]->block->pdblk.bounding_box();
    for (int q = 0; q < 12; ++q) {
      int left = g.range(bb.left() - 10, bb.right());
      int width = g.range(0, 60);
      bool r = gm.table_gap(static_cast<int16_t>(left), static_cast<int16_t>(left + width));
      l.push_back("TG " + N(i) + " " + N(left) + " " + N(left + width) + " " + B(r));
    }
  }
  emit(os, prefix + "obs", l);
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

// ---- the direct calls ------------------------------------------------------------------------------------

TBOX rnd_box(Rng &g) {
  int l = g.range(0, 500);
  int b = g.range(-10, 60);
  int w = g.range(1, 30);
  int h = g.range(1, 40);
  return mk_box(l, b, l + w, b + h);
}

// row_words, row_words2 and set_row_spaces on every row.
void direct_rows(std::ostream &os, CCStruct &cc, const std::vector<TO_BLOCK *> &tbs) {
  Lines l;
  const int widths[3] = {20, 60, 150};
  const Settings variants[4] = {
      {},
      {{"textord_words_initial_lower", "0.1", "0.25"},
       {"textord_words_initial_upper", "0.5", "0.15"},
       {"words_initial_lower", "0.1", "0.25"},
       {"words_initial_upper", "0.5", "0.15"}},
      {{"textord_words_min_minspace", "0.05", "0.3"},
       {"textord_words_minlarge", "1.0", "0.75"},
       {"textord_wordstats_smooth_factor", "0.3", "0.05"},
       {"textord_words_definite_spread", "0.1", "0.3"},
       {"textord_spacesize_ratioprop", "1.2", "2.0"}},
      {{"textord_words_min_minspace", "0.8", "0.3"},
       {"textord_words_minlarge", "0.1", "0.75"},
       {"textord_words_initial_lower", "0.6", "0.25"},
       {"textord_words_initial_upper", "0.05", "0.15"},
       {"words_initial_lower", "0.6", "0.25"},
       {"words_initial_upper", "0.05", "0.15"},
       {"textord_wordstats_smooth_factor", "0", "0.05"}}};
  for (int v = 0; v < 4; ++v) {
    apply_settings(cc, variants[v], true);
    for (size_t b = 0; b < tbs.size(); ++b) {
      std::vector<TO_ROW *> rows = rows_of(tbs[b]);
      for (size_t r = 0; r < rows.size(); ++r) {
        for (int mw : widths) {
          int32_t n1 = row_words(tbs[b], rows[r], mw, false);
          l.push_back("RW1 " + N(v) + " " + N(b) + " " + N(r) + " " + N(mw) + " " + N(n1) + " " +
                      spacing_text(rows[r]));
          int32_t n2 = row_words2(tbs[b], rows[r], mw, false);
          l.push_back("RW2 " + N(v) + " " + N(b) + " " + N(r) + " " + N(mw) + " " + N(n2) + " " +
                      spacing_text(rows[r]));
        }
      }
      set_row_spaces(tbs[b], false);
      for (size_t r = 0; r < rows.size(); ++r) {
        l.push_back("SRS " + N(v) + " " + N(b) + " " + N(r) + " " + spacing_text(rows[r]));
      }
    }
    apply_settings(cc, variants[v], false);
  }
  emit(os, "rows", l);
}

// The gap map of every block and many queries.
void direct_gapmap(std::ostream &os, CCStruct &cc, const std::vector<TO_BLOCK *> &tbs, Rng &g) {
  Lines l;
  const Settings variants[3] = {{}, {{"gapmap_use_ends", "1", "0"}}, {{"gapmap_use_ends", "1", "0"}, {"gapmap_no_isolated_quanta", "1", "0"}}};
  for (const Settings &v : variants) {
    apply_settings(cc, v, true);
    for (size_t i = 0; i < tbs.size(); ++i) {
      GAPMAP gm(tbs[i]);
      l.push_back(gapmap_text(i, gm));
      TBOX bb = tbs[i]->block->pdblk.bounding_box();
      for (int q = 0; q < 40; ++q) {
        int left = g.range(bb.left() - 30, bb.right() + 30);
        int width = g.range(0, 90);
        if (g.ri(10) == 0) {
          width = g.range(0, 3000);
        }
        bool r = gm.table_gap(static_cast<int16_t>(left), static_cast<int16_t>(left + width));
        l.push_back("TG " + N(i) + " " + N(left) + " " + N(left + width) + " " + B(r));
      }
    }
    apply_settings(cc, v, false);
  }
  // Rows whose last blob has been moved: left of the first one (a trailing space from a negative
  // quantum) in a third of the rows, next to the first one in another third or in all of them (a short
  // map, the clipped quanta); then rows with no x-height (the bucket size 1). The first blob of a row
  // is never moved: min_left comes from it, and upstream writes before the map when a blob is left of it.
  for (int mutation = 0; mutation < 4; ++mutation) {
    Settings ends = {{"gapmap_use_ends", "1", "0"}};
    apply_settings(cc, ends, true);
    for (size_t i = 0; i < tbs.size(); ++i) {
      std::vector<TO_ROW *> rows = rows_of(tbs[i]);
      for (size_t r = 0; r < rows.size(); ++r) {
        std::vector<BLOBNBOX *> boxes = boxes_of(rows[r]);
        if (boxes.empty()) {
          continue;
        }
        if (mutation == 3) {
          rows[r]->xheight = 0.0f;
        } else if (mutation == 0 && r % 3 == 1) {
          TBOX first = boxes[0]->bounding_box();
          boxes.back()->box = mk_box(first.left() - 60, first.bottom(), first.left() - 40, first.top());
        } else if ((mutation == 1 && r % 3 == 2) || mutation == 2) {
          TBOX first = boxes[0]->bounding_box();
          boxes.back()->box = mk_box(first.left() + 1, first.bottom(), first.left() + 3, first.top());
        }
      }
      GAPMAP gm(tbs[i]);
      l.push_back("MU " + N(mutation) + " " + gapmap_text(i, gm));
      TBOX bb = tbs[i]->block->pdblk.bounding_box();
      for (int q = 0; q < 20; ++q) {
        int left = g.range(bb.left() - 100, bb.right() + 30);
        int width = g.range(0, 90);
        bool res = gm.table_gap(static_cast<int16_t>(left), static_cast<int16_t>(left + width));
        l.push_back("TG " + N(i) + " " + N(left) + " " + N(left + width) + " " + B(res));
      }
    }
    apply_settings(cc, ends, false);
  }
  emit(os, "gapmap", l);
}

std::string break_text(bool ret, uint8_t blanks, bool fsp, bool fnon, bool pgws, bool bang) {
  return B(ret) + " " + N(blanks) + " " + B(fsp) + B(fnon) + B(pgws) + B(bang);
}

// make_a_word_break on random arguments for the rows of the page, after the real to_spacing.
void direct_breaks(std::ostream &os, CCStruct &cc, Textord &tx, const std::vector<TO_BLOCK *> &tbs,
                   Rng &g) {
  std::vector<TO_ROW *> rows;
  for (TO_BLOCK *tb : tbs) {
    for (TO_ROW *r : rows_of(tb)) {
      rows.push_back(r);
    }
  }
  Lines l;
  if (rows.empty()) {
    emit(os, "breaks", l);
    return;
  }
  const Settings variants[6] = {
      {},
      {{"tosp_old_to_method", "1", "0"}},
      {{"tosp_use_xht_gaps", "0", "1"}, {"tosp_force_wordbreak_on_punct", "1", "0"}},
      {{"tosp_only_use_xht_gaps", "1", "0"},
       {"tosp_all_flips_fuzzy", "1", "0"},
       {"tosp_flip_fuzz_sp_to_kn", "0", "1"},
       {"tosp_flip_fuzz_kn_to_sp", "0", "1"},
       {"tosp_rule_9_test_punct", "1", "0"},
       {"tosp_dont_fool_with_small_kerns", "1.5", "-1"},
       {"tosp_flip_caution", "3", "0"}},
      {{"tosp_all_flips_fuzzy", "1", "0"}},
      {{"tosp_pass_wide_fuzz_sp_to_context", "0", "0.75"}, {"tosp_kern_gap_factor3", "0", "2.5"}}};
  for (int v = 0; v < 6; ++v) {
    apply_settings(cc, variants[v], true);
    for (int n = 0; n < 600; ++n) {
      TO_ROW *row = rows[static_cast<size_t>(g.ri(static_cast<int>(rows.size())))];
      // Sometimes the row has no space size or a small one (the blanks of a gap from the gap itself).
      int space_mode = g.ri(6);
      float saved_space = row->space_size;
      if (space_mode == 0) {
        row->space_size = 0.0f;
      } else if (space_mode == 1) {
        row->space_size = 1.0f;
      }
      int real_gap = g.range(-3, 70);
      int within_gap = g.ri(3) == 0 ? real_gap : g.range(-3, 70);
      int prev_gap = g.ri(8) == 0 ? INT16_MAX : g.range(-3, 70);
      int next_gap = g.ri(8) == 0 ? INT16_MAX : g.range(-3, 70);
      TBOX blob_box = rnd_box(g);
      TBOX prev_box = g.ri(10) == 0 ? TBOX() : rnd_box(g);
      TBOX next_box = g.ri(10) == 0 ? TBOX() : rnd_box(g);
      uint8_t blanks = static_cast<uint8_t>(g.range(0, 5));
      bool fsp = g.ri(2) == 1;
      bool fnon = g.ri(2) == 1;
      bool pgws = g.ri(2) == 1;
      bool bang = g.ri(12) == 0;
      bool ret = tx.make_a_word_break(row, blob_box, static_cast<int16_t>(prev_gap), prev_box,
                                      static_cast<int16_t>(real_gap), static_cast<int16_t>(within_gap),
                                      next_box, static_cast<int16_t>(next_gap), blanks, fsp, fnon, pgws,
                                      bang);
      row->space_size = saved_space;
      l.push_back("MB " + N(v) + " " + N(n) + " " + break_text(ret, blanks, fsp, fnon, pgws, bang));
    }
    apply_settings(cc, variants[v], false);
  }
  emit(os, "breaks", l);
}

// The blob measures, the reduced boxes and ignore_big_gap.
void direct_blobs(std::ostream &os, CCStruct &cc, Textord &tx, const std::vector<TO_BLOCK *> &tbs,
                  Rng &g) {
  Lines l;
  for (size_t b = 0; b < tbs.size() && b < 3; ++b) {
    std::vector<TO_ROW *> rows = rows_of(tbs[b]);
    for (size_t r = 0; r < rows.size() && r < 30; ++r) {
      std::vector<BLOBNBOX *> boxes = boxes_of(rows[r]);
      for (size_t i = 0; i < boxes.size() && i < 30; ++i) {
        BLOBNBOX *bn = boxes[i];
        TBOX bb = bn->bounding_box();
        std::string t = "BB " + N(b) + " " + N(r) + " " + N(i) + " " + B(tx.narrow_blob(rows[r], bb)) +
                        B(tx.wide_blob(rows[r], bb)) + B(tx.suspected_punct_blob(rows[r], bb));
        if (bn->cblob() != nullptr) {
          int16_t lax = 0;
          TBOX rb = tx.reduced_box_for_blob(bn, rows[r], &lax);
          t += " " + box_text(rb) + " " + N(lax);
        }
        l.push_back(t);
      }
      // reduced_box_next and box_next along the row (the first sets the cached reduced boxes).
      if (!rows[r]->blob_list()->empty()) {
        BLOBNBOX_IT it(rows[r]->blob_list());
        it.mark_cycle_pt();
        int count = 0;
        do {
          TBOX bx = tx.reduced_box_next(rows[r], &it);
          if (count < 40) {
            l.push_back("RN " + N(b) + " " + N(r) + " " + N(count) + " " + box_text(bx));
          }
          ++count;
        } while (!it.cycled_list());
        BLOBNBOX_IT it2(rows[r]->blob_list());
        it2.mark_cycle_pt();
        count = 0;
        do {
          TBOX bx = box_next(&it2);
          if (count < 40) {
            l.push_back("XN " + N(b) + " " + N(r) + " " + N(count) + " " + box_text(bx));
          }
          ++count;
        } while (!it2.cycled_list());
      }
      WERD_IT wit(&rows[r]->rep_words);
      for (wit.mark_cycle_pt(); !wit.cycled_list(); wit.forward()) {
        l.push_back("FM " + N(b) + " " + N(r) + " " + F(tx.find_mean_blob_spacing(wit.data())));
      }
    }
  }
  {
    WERD empty_word;
    l.push_back("FM0 " + F(tx.find_mean_blob_spacing(&empty_word)));
  }
  // ignore_big_gap with the four kinds of tosp_ignore_big_gaps.
  const char *values[4] = {"-1", "0", "1.5", "1000"};
  for (const char *v : values) {
    Settings s = {{"tosp_ignore_big_gaps", v, "-1"}};
    apply_settings(cc, s, true);
    for (size_t b = 0; b < tbs.size(); ++b) {
      std::vector<TO_ROW *> rows = rows_of(tbs[b]);
      if (rows.empty()) {
        continue;
      }
      GAPMAP gm(tbs[b]);
      for (int q = 0; q < 25; ++q) {
        TO_ROW *row = rows[static_cast<size_t>(g.ri(static_cast<int>(rows.size())))];
        int32_t row_length = g.range(0, 4000);
        int left = g.range(0, 800);
        int right = left + g.range(-2, 120);
        bool res = tx.ignore_big_gap(row, row_length, &gm, static_cast<int16_t>(left),
                                     static_cast<int16_t>(right));
        l.push_back("IG " + std::string(v) + " " + N(b) + " " + N(q) + " " + B(res));
      }
    }
    apply_settings(cc, s, false);
  }
  emit(os, "blobs", l);
}

// make_rep_words on the first row with repeated char words, then make_real_word on the blobs of the
// first rows.
void direct_realwords(std::ostream &os, Textord &tx, const std::vector<TO_BLOCK *> &tbs, Rng &g) {
  Lines l;
  for (size_t b = 0; b < tbs.size(); ++b) {
    for (TO_ROW *r : rows_of(tbs[b])) {
      if (!r->rep_words.empty()) {
        ROW *row = make_rep_words(r, tbs[b]);
        l.push_back("MR " + N(b) + " " + (row != nullptr ? row_line(row) : std::string("-")));
        if (row != nullptr) {
          WERD_IT wi(row->word_list());
          for (wi.mark_cycle_pt(); !wi.cycled_list(); wi.forward()) {
            l.push_back(word_line(wi.data()));
          }
        }
        break;
      }
    }
    for (TO_ROW *r : rows_of(tbs[b])) {
      if (r->rep_words.empty()) {
        ROW *row = make_rep_words(r, tbs[b]);
        l.push_back("MR0 " + N(b) + " " + (row != nullptr ? row_line(row) : std::string("-")));
        break;
      }
    }
  }
  for (size_t b = 0; b < tbs.size(); ++b) {
    for (TO_ROW *r : rows_of(tbs[b])) {
      if (r->blob_list()->empty()) {
        ROW *p = tx.make_prop_words(r);
        ROW *q = tx.make_blob_words(r);
        l.push_back("MP0 " + N(b) + " " + (p != nullptr ? row_line(p) : std::string("-")) + " " +
                    (q != nullptr ? row_line(q) : std::string("-")));
        break;
      }
    }
  }
  int done = 0;
  for (size_t b = 0; b < tbs.size() && done < 6; ++b) {
    for (TO_ROW *r : rows_of(tbs[b])) {
      if (r->blob_list()->empty() || done >= 6) {
        continue;
      }
      BLOBNBOX_IT it(r->blob_list());
      std::vector<BLOBNBOX *> boxes = boxes_of(r);
      // The pre-chopped blobs of the fixed pitch rows have no C_BLOB: make_real_word would join an
      // outline to a word without blobs. The callers of make_real_word never do that.
      bool usable = !boxes[0]->joined_to_prev();
      for (BLOBNBOX *bn : boxes) {
        usable = usable && bn->cblob() != nullptr;
      }
      if (!usable) {
        continue;
      }
      ++done;
      size_t at = 0;
      bool bol = true;
      while (at < boxes.size()) {
        // A word ends before a blob that is not joined to the previous one: the callers of
        // make_real_word cut the list there, and a joined blob needs the blob before it.
        size_t end = std::min(boxes.size(), at + static_cast<size_t>(g.range(1, 4)));
        while (end < boxes.size() && boxes[end]->joined_to_prev()) {
          ++end;
        }
        int n = static_cast<int>(end - at);
        uint8_t blanks = static_cast<uint8_t>(g.range(0, 3));
        WERD *w = make_real_word(&it, n, bol, blanks);
        l.push_back("RWD " + N(b) + " " + N(n) + " " + word_line(w));
        at = end;
        bol = false;
      }
    }
  }
  emit(os, "realwords", l);
}

// make_single_word on the rows of the first block.
void direct_single(std::ostream &os, const std::vector<TO_BLOCK *> &tbs, bool one_blob) {
  Lines l;
  if (!tbs.empty()) {
    make_single_word(one_blob, tbs[0]->get_rows(), tbs[0]->block->row_list());
    tesseract::BLOCK *blk = tbs[0]->block;
    l.push_back("RB " + N(blk->row_list()->length()));
    ROW_IT ri(blk->row_list());
    for (ri.mark_cycle_pt(); !ri.cycled_list(); ri.forward()) {
      l.push_back(row_line(ri.data()));
      WERD_IT wi(ri.data()->word_list());
      for (wi.mark_cycle_pt(); !wi.cycled_list(); wi.forward()) {
        l.push_back(word_line(wi.data()));
      }
    }
    for (TO_ROW *r : rows_of(tbs[0])) {
      l.push_back("TRR " + N(r->blob_list()->length()));
    }
  }
  emit(os, one_blob ? "single_one" : "single_all", l);
}

// ---- statistics of random gaps -----------------------------------------------------------------------

// improve_row_threshold, old_to_method and stats_count_under on random rows and histograms.
void run_standalone(std::ostream &out) {
  CCStruct cc;
  Textord tx(&cc);
  Rng g = make_rng(777, 0, 0);
  Lines l;
  const char *bias2v[3] = {"0", "0.5", "1.5"};
  const char *sanev[3] = {"0", "1", "2"};
  const char *enoughv[2] = {"1", "3"};
  const char *redov[2] = {"3", "10"};
  for (int t = 0; t < 3000; ++t) {
    const char *bug = g.ri(2) == 1 ? "1" : "0";
    const char *constrain = g.ri(2) == 1 ? "1" : "0";
    const char *bias2 = bias2v[g.ri(3)];
    const char *small = g.ri(2) == 1 ? "1" : "0";
    const char *sane = sanev[g.ri(3)];
    const char *enough = enoughv[g.ri(2)];
    const char *redo = redov[g.ri(2)];
    Settings v = {{"tosp_old_to_bug_fix", bug, "0"},
                  {"tosp_old_to_constrain_sp_kn", constrain, "0"},
                  {"tosp_threshold_bias2", bias2, "0"},
                  {"tosp_only_small_gaps_for_kern", small, "0"},
                  {"tosp_sanity_method", sane, "1"},
                  {"tosp_enough_space_samples_for_median", enough, "3"},
                  {"tosp_redo_kern_limit", redo, "10"}};
    apply_settings(cc, v, true);
    int xh = g.range(4, 30);
    int kn10 = g.range(1, 100);
    int sp10 = g.range(30, 300);
    int thr = g.range(0, 40);
    int nk = g.range(0, 70);
    int nsp = g.range(0, 12);
    int bsw = g.range(-1, 40);
    int bnw = g.range(0, 10);
    STATS all(0, 127);
    STATS spaces(0, 127);
    STATS smalls(0, 127);
    for (int i = 0; i < nk; ++i) {
      int value = g.range(0, 9);
      smalls.add(value, 1);
      all.add(value, 1);
    }
    for (int i = 0; i < nsp; ++i) {
      int value = g.range(9, 40);
      spaces.add(value, 1);
      all.add(value, 1);
    }
    TO_ROW row;
    row.xheight = static_cast<float>(xh);
    row.kern_size = static_cast<float>(kn10) / 10.0f;
    row.space_size = static_cast<float>(sp10) / 10.0f;
    row.space_threshold = thr;
    tx.improve_row_threshold(&row, &all);
    std::string t1 = N(row.space_threshold);
    tx.old_to_method(&row, &all, &spaces, &smalls, static_cast<int16_t>(bsw), static_cast<int16_t>(bnw));
    l.push_back("ST " + N(t) + " " + t1 + " " + N(row.space_threshold) + " " + F(row.space_size) + " " +
                F(row.kern_size) + " " + N(tx.stats_count_under(&all, static_cast<int16_t>(thr))));
    apply_settings(cc, v, false);
  }
  emit(out, "stats", l);
}

// ---- a configuration of one page -------------------------------------------------------------------------

struct Config {
  const char *name;
  int kind;  // see make_blocks
  PageSegMode psm;
  Settings pre;  // set before TextordPage, restored after
  int leaders = 0;  // 1: mark small blobs as leaders, 2: narrow blobs, 3: runs of blobs (see mark_leaders)
};

const std::vector<Config> kConfigs = {
    {"c1", 1, PSM_SINGLE_BLOCK, {}},
    {"c2", 5, PSM_SINGLE_BLOCK, {}},
    {"c3", 0, PSM_SINGLE_BLOCK, {{"textord_all_prop", "1", "0"}}},
};

// Configurations for the small pages: a single line (make_words on one row), a single word and a
// single character (make_single_word), and two with repeated char words (see mark_leaders).
const std::vector<Config> kSmallConfigs = {
    {"c4", 1, PSM_SINGLE_LINE, {}},
    {"w8", 0, PSM_SINGLE_WORD, {}},
    {"w10", 0, PSM_SINGLE_CHAR, {}},
    {"r1", 1, PSM_SINGLE_BLOCK, {}, 1},
    {"r2", 1, PSM_SINGLE_BLOCK, {}, 2},
    {"r3", 1, PSM_SINGLE_BLOCK, {}, 3},
};

// Textord alone never makes repeated char words: the blobs have to be marked BTFT_LEADER first, which
// the column finder does in the automatic page segmentation. The leader configurations mark the
// blobs that are small in both directions (1), narrow (2) or in runs of 6 of every 9 (3), clear the
// mark of the rows and call the
// real find_repeated_chars, which is what compute_block_pitch does with such marks. The result is a
// state with repeated char words in the rows, like the one the real make_words gets after layout
// analysis.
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
    find_repeated_chars(tb);
  }
}

void write_state_file(std::ostream &out, const fs::path &dir, const std::string &name,
                      TO_BLOCK_LIST *blocks) {
  std::ostringstream text;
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

// The scenarios that call the functions directly (the state is the one after compute_fixed_pitch;
// the first one also runs the real to_spacing).
struct Direct {
  const char *name;
  std::function<void(std::ostream &, CCStruct &, Textord &, TO_BLOCK_LIST *, const std::vector<TO_BLOCK *> &, Rng &)> fn;
};

const std::vector<Direct> kDirects = {
    {"rows",
     [](std::ostream &os, CCStruct &cc, Textord &, TO_BLOCK_LIST *, const std::vector<TO_BLOCK *> &tbs, Rng &) {
       direct_rows(os, cc, tbs);
     }},
    {"gapmap",
     [](std::ostream &os, CCStruct &cc, Textord &, TO_BLOCK_LIST *, const std::vector<TO_BLOCK *> &tbs, Rng &g) {
       direct_gapmap(os, cc, tbs, g);
     }},
    {"breaks",
     [](std::ostream &os, CCStruct &cc, Textord &tx, TO_BLOCK_LIST *blks, const std::vector<TO_BLOCK *> &tbs, Rng &g) {
       tx.to_spacing(blks);
       direct_breaks(os, cc, tx, tbs, g);
     }},
    {"blobs",
     [](std::ostream &os, CCStruct &cc, Textord &tx, TO_BLOCK_LIST *, const std::vector<TO_BLOCK *> &tbs, Rng &g) {
       direct_blobs(os, cc, tx, tbs, g);
     }},
    {"realwords",
     [](std::ostream &os, CCStruct &, Textord &tx, TO_BLOCK_LIST *, const std::vector<TO_BLOCK *> &tbs, Rng &g) {
       direct_realwords(os, tx, tbs, g);
     }},
    {"single_one",
     [](std::ostream &os, CCStruct &, Textord &, TO_BLOCK_LIST *, const std::vector<TO_BLOCK *> &tbs, Rng &) {
       direct_single(os, tbs, true);
     }},
    {"single_all",
     [](std::ostream &os, CCStruct &, Textord &, TO_BLOCK_LIST *, const std::vector<TO_BLOCK *> &tbs, Rng &) {
       direct_single(os, tbs, false);
     }},
};

void run_config(std::ostream &out, const fs::path &state_dir, const std::string &key, const Pages &pg,
                const Config &cfg, int config_index, uint64_t seed) {
  CCStruct cc;
  Textord tx(&cc);
  std::string state_name = key + "." + cfg.name;
  out << "C " << cfg.name << '\n';
  bool single_word = cfg.psm == PSM_SINGLE_WORD || cfg.psm == PSM_SINGLE_CHAR;
  tesseract::BLOCK_LIST *blocks = make_blocks(cfg.kind, pg.w, pg.h);
  TO_BLOCK_LIST tbs;
  BLOBNBOX_LIST diacritic_blobs;
  float gradient = -7.0f;
  Image grey(nullptr);
  Image thr(nullptr);
  apply_settings(cc, cfg.pre, true);

  if (single_word) {
    g_hooks.before_msw = [&](bool, TO_ROW_LIST *, ROW_LIST *) {
      write_state_file(out, state_dir, state_name, &tbs);
    };
    g_hooks.after_msw = [&](bool one_blob, TO_ROW_LIST *, ROW_LIST *) {
      Lines l;
      std::vector<TO_BLOCK *> v = blocks_of(&tbs);
      if (!v.empty()) {
        tesseract::BLOCK *blk = v[0]->block;
        ROW_IT ri(blk->row_list());
        for (ri.mark_cycle_pt(); !ri.cycled_list(); ri.forward()) {
          l.push_back(row_line(ri.data()));
          WERD_IT wi(ri.data()->word_list());
          for (wi.mark_cycle_pt(); !wi.cycled_list(); wi.forward()) {
            l.push_back(word_line(wi.data()));
          }
        }
        for (TO_ROW *r : rows_of(v[0])) {
          l.push_back("TRR " + N(r->blob_list()->length()));
        }
      }
      emit(out, one_blob ? "single_one" : "single_all", l);
    };
  } else {
    g_hooks.after_cft = [&](tesseract::ICOORD, TO_BLOCK_LIST *blks) -> bool {
      if (cfg.leaders != 0) {
        mark_leaders(blks, cfg.leaders);
      }
      write_state_file(out, state_dir, state_name, blks);
      std::vector<TO_BLOCK *> tbv = blocks_of(blks);
      int scn_index = 0;
      for (const Scenario &s : kWordScenarios) {
        int idx = scn_index++;
        std::string text;
        std::string prefix = std::string(s.name) + ".";
        g_label = state_name + " " + s.name;
        bool in_child = fork_child(
            [&](int fd, std::string &) -> bool {
              Rng g = make_rng(seed, config_index, idx);
              apply_settings(cc, s.fuzz ? fuzz_settings(g) : s.settings, true);
              std::ostringstream *os = new std::ostringstream;
              if (s.rep_mode != 0) {
                mutate_reps(tbv, s.rep_mode);
              }
              std::vector<bool> skipped;
              for (TO_BLOCK *tb : tbv) {
                skipped.push_back(block_has_fixed_row(tb));
              }
              observe(*os, prefix, tx, tbv, g);
              g_hooks.after_mw = [os, fd, prefix, skipped](TO_BLOCK_LIST *b) {
                Lines l;
                result_lines(l, blocks_of(b), skipped);
                emit(*os, prefix + "words", l);
                finish_child(fd, os->str());
              };
              return true;
            },
            text);
        if (in_child) {
          return true;
        }
        out << text;
      }
      for (const Direct &d : kDirects) {
        int idx = scn_index++;
        std::string text;
        g_label = state_name + " direct " + d.name;
        bool in_child = fork_child(
            [&](int fd, std::string &) -> bool {
              Rng g = make_rng(seed, config_index, idx);
              std::ostringstream os;
              std::ostringstream inner;
              d.fn(inner, cc, tx, blks, tbv, g);
              // The sections of a direct scenario carry the name of the scenario.
              std::string body = inner.str();
              std::string named;
              std::istringstream in(body);
              std::string line;
              while (std::getline(in, line)) {
                if (line.rfind("S ", 0) == 0) {
                  named += "S d_" + std::string(d.name) + "." + line.substr(2) + "\n";
                } else {
                  named += line + "\n";
                }
              }
              finish_child(fd, named);
              return false;
            },
            text);
        if (in_child) {
          return true;
        }
        out << text;
      }
      return false;
    };
  }
  try {
    tx.TextordPage(cfg.psm, FCOORD(1.0f, 0.0f), pg.w, pg.h, pg.img, thr, grey, false,
                   &diacritic_blobs, blocks, &tbs, &gradient);
  } catch (const Stop &) {
  }
  g_hooks = Hooks();
  apply_settings(cc, cfg.pre, false);
  out.flush();
}

void run_image(std::ostream &out, const fs::path &state_dir, const std::string &key, Pix *bin,
               uint64_t seed) {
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

}  // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("TOSPACE_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::path state_dir = out_dir / "states";
  fs::create_directories(state_dir);
  std::ofstream out(out_dir / "tospace-expected.txt");

  int images = 0;
  uint64_t seed = 1;
  std::vector<Synthetic> synthetic = make_synthetic();
  for (Synthetic &s : synthetic) {
    if (std::getenv("TOSPACE_ONLY") != nullptr) {
      pixDestroy(&s.bin);
      continue;
    }
    run_image(out, state_dir, "synthetic__" + s.name, s.bin, seed++);
    ++images;
    pixDestroy(&s.bin);
  }
  std::vector<std::string> names;
  if (fs::exists(binarize)) {
    for (const auto &e : fs::directory_iterator(binarize)) {
      std::string name = e.path().filename().string();
      // One thresholding method per page.
      if (e.is_regular_file() && e.path().extension() == ".pnm" && name.rfind("rect__", 0) != 0 &&
          name.size() > 7 && name.compare(name.size() - 7, 7, "__0.pnm") == 0) {
        names.push_back(name);
      }
    }
  }
  std::sort(names.begin(), names.end());
  const char *only = std::getenv("TOSPACE_ONLY");
  for (const std::string &name : names) {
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
  out << "STANDALONE\n";
  run_standalone(out);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
