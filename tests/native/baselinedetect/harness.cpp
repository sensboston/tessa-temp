// Native reference for textord/baselinedetect.cpp (BaselineRow, BaselineBlock, BaselineDetect) and
// the parts of makerow.cpp that it calls (separate_underlines, pre_associate_blobs,
// vigorous_noise_removal, make_spline_rows, compute_row_xheight, compute_block_xheight) and of
// underlin.cpp (restore_underlined_blobs). Everything is the real upstream code: the real
// TextordPage runs find_components, make_rows (or make_single_row) on every page and builds the
// BaselineDetect object.
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with
//                 "rect__" are cropped variants and are skipped. Only method 0 is used.
//   OUT_DIR       receives baselinedetect-expected.txt and states/<name>.txt (the TO_BLOCKs, see below).
//
// How the run is cut (ld --wrap, see build.sh): textord.cpp constructs the BaselineDetect object
// right after make_rows (or make_single_row). The harness wraps that constructor. The wrapper
//   1. writes the state of the TO_BLOCK_LIST: every TO_BLOCK, TO_ROW, BLOBNBOX with its outlines and
//      all their members, to states/<image>.<config>.txt. The managed test rebuilds identical
//      TO_BLOCKs from that file (it checks the blob hashes and writes the state again to compare it
//      with the file), so it does not depend on the port of makerow or the layout stages;
//   2. forks one child per scenario. A fork gives every scenario the same untouched state. A child
//      calls the REAL constructor with the arguments of the run (or other ones), then calls the
//      real ComputeStraightBaselines and ComputeBaselineSplinesAndXheights with the parameters of
//      the scenario, or calls members directly, and writes the result: the members of every
//      BaselineBlock and BaselineRow, and the whole state of the TO_BLOCKs again.
//
// Scenarios (see kScenarios): the constructor alone; ComputeStraightBaselines with use_box_bottoms
// true and false; then ComputeBaselineSplinesAndXheights with enable_splines true and false,
// remove_noise true and false, and with textord_old_baselines true and false (the old baselines
// need textord/oldbasel, a separate port: the managed test skips the scenarios "_o1" while it has
// none); textord_restore_underlines off; other textord_* parameters; another page skew; and direct
// calls of the static and private members.
//
// Output: "I <key> <w> <h> <seed>" starts an image, "C <config>" a configuration, then sections. A
// section is "S <name> <count> <hash>" followed by the lines of the section: all of them when there
// are at most 40 (or when the environment variable BASELINEDETECT_FULL is set), otherwise the first
// 12 and the last 4. The hash covers every line. The managed test
// (tests/Tesseract.Managed.Tests/Textord/BaselineDetectDifferentialTests.cs) repeats every
// operation and must write the identical lines: keep both files in step.

#include "baselinedetect.h"
#include "blobbox.h"
#include "ccstruct.h"
#include "coutln.h"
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
#include "tordmain.h"
#include "tovars.h"
#include "werd.h"

#include <allheaders.h>

#include <sys/types.h>
#include <sys/wait.h>
#include <unistd.h>

#include <algorithm>
#include <cmath>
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

// ---- the wrapped call -------------------------------------------------------------------------------

namespace {
struct Stop {};

// Called instead of the BaselineDetect constructor; the hook may call the real constructor (in a
// forked child) and must return to stop the run.
std::function<void(void *, int, const tesseract::FCOORD *, tesseract::TO_BLOCK_LIST *)> g_ctor_hook;
}  // namespace

extern "C" {
void __real__ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE(
    void *, int, const tesseract::FCOORD *, tesseract::TO_BLOCK_LIST *);

void __wrap__ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE(
    void *self, int debug, const tesseract::FCOORD *skew, tesseract::TO_BLOCK_LIST *blocks) {
  if (g_ctor_hook) {
    g_ctor_hook(self, debug, skew, blocks);
  }
  throw Stop{};
}
}

static void real_ctor(void *self, int debug, const tesseract::FCOORD *skew, tesseract::TO_BLOCK_LIST *blocks) {
  __real__ZN9tesseract14BaselineDetectC1EiRKNS_6FCOORDEPNS_13TO_BLOCK_LISTE(self, debug, skew, blocks);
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

// ---- the state of the TO_BLOCKs: every member that the baseline stages read or write ----------------------------

// One line per blob box. In the state files (full) the outlines of the blob follow; in the results
// only the hash of the outlines is on the line.
void write_blobnbox_line(std::ostream &s, BLOBNBOX *b, bool full) {
  C_BLOB *cb = b->cblob();
  s << "BN " << box_text(b->bounding_box()) << ' ' << box_text(b->reduced_box()) << ' ' << B(b->joined_to_prev())
    << ' ' << B(b->red_box_set()) << ' ' << B(b->owns_cblob_) << ' ' << (cb != nullptr ? 1 : 0) << ' '
    << (cb != nullptr ? hex64(blob_hash(cb)) : std::string("-")) << ' ' << b->enclosed_area() << ' '
    << b->repeated_set() << ' ' << static_cast<int>(b->left_tab_type()) << ' '
    << static_cast<int>(b->right_tab_type()) << ' ' << static_cast<int>(b->region_type()) << ' '
    << static_cast<int>(b->flow()) << ' ' << static_cast<int>(b->special_text_type()) << ' ' << b->left_rule()
    << ' ' << b->right_rule() << ' ' << b->left_crossing_rule() << ' ' << b->right_crossing_rule() << ' '
    << b->base_char_top() << ' ' << b->base_char_bottom() << ' ' << b->baseline_position() << ' '
    << b->line_crossings() << ' ' << F(b->horz_stroke_width()) << ' ' << F(b->vert_stroke_width()) << ' '
    << F(b->area_stroke_width()) << ' ' << B(b->horz_possible()) << B(b->vert_possible()) << B(b->leader_on_left())
    << B(b->leader_on_right()) << ' ' << (b->owner() != nullptr ? 1 : 0) << ' '
    << (b->base_char_blob() != nullptr ? 1 : 0) << '\n';
  if (full && cb != nullptr) {
    write_cblob(s, cb);
  }
}

void write_blob_list(std::ostream &s, const char *name, BLOBNBOX_LIST *list, bool full) {
  s << "LS " << name << ' ' << list->length() << '\n';
  BLOBNBOX_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    write_blobnbox_line(s, it.data(), full);
  }
}

void write_to_row(std::ostream &s, TO_ROW *r, bool full) {
  s << "TR " << B(r->merged) << B(r->all_caps) << B(r->used_dm_model) << ' ' << r->projection_left << ' '
    << r->projection_right << ' ' << static_cast<int>(r->pitch_decision) << ' ' << F(r->fixed_pitch) << ' '
    << F(r->fp_space) << ' ' << F(r->fp_nonsp) << ' ' << F(r->pr_space) << ' ' << F(r->pr_nonsp) << ' '
    << F(r->spacing) << ' ' << F(r->xheight) << ' ' << r->xheight_evidence << ' ' << F(r->ascrise) << ' '
    << F(r->descdrop) << ' ' << F(r->body_size) << ' ' << r->min_space << ' ' << r->max_nonspace << ' '
    << r->space_threshold << ' ' << F(r->kern_size) << ' ' << F(r->space_size) << ' ' << r->rep_words.length()
    << ' ' << r->blob_list()->length() << ' ' << F(r->y_min) << ' ' << F(r->y_max) << ' ' << F(r->initial_y_min)
    << ' ' << F(r->m) << ' ' << F(r->c) << ' ' << F(r->error) << ' ' << F(r->para_c) << ' ' << F(r->para_error)
    << ' ' << F(r->y_origin) << ' ' << F(r->credibility) << ' ' << r->num_repeated_sets_ << '\n';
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
    write_blobnbox_line(s, b, full);
  }
}

void write_state(std::ostream &s, TO_BLOCK_LIST *blocks, bool full) {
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
    s << "TB " << static_cast<int>(t->pitch_decision) << ' ' << F(t->line_spacing) << ' ' << F(t->line_size) << ' '
      << F(t->max_blob_size) << ' ' << F(t->baseline_offset) << ' ' << F(t->xheight) << ' ' << F(t->fixed_pitch)
      << ' ' << F(t->kern_size) << ' ' << F(t->space_size) << ' ' << t->min_space << ' ' << t->max_nonspace << ' '
      << F(t->fp_space) << ' ' << F(t->fp_nonsp) << ' ' << F(t->pr_space) << ' ' << F(t->pr_nonsp) << ' ' << key
      << ' ' << box_text(blk->pdblk.bounding_box()) << ' ' << (pb != nullptr ? static_cast<int>(pb->isA()) : -1)
      << ' ' << (pb != nullptr ? box_text(*pb->bounding_box()) : std::string("-")) << ' ' << rows.size() << ' '
      << F(blk->classify_rotation().x()) << ' ' << F(blk->classify_rotation().y()) << ' '
      << F(blk->re_rotation().x()) << ' ' << F(blk->re_rotation().y()) << ' ' << F(blk->skew().x()) << ' '
      << F(blk->skew().y()) << ' ' << B(blk->right_to_left()) << ' ' << blk->x_height() << ' '
      << blk->row_list()->length() << '\n';
    write_blob_list(s, "blobs", &t->blobs, full);
    write_blob_list(s, "underlines", &t->underlines, full);
    write_blob_list(s, "noise", &t->noise_blobs, full);
    write_blob_list(s, "small", &t->small_blobs, full);
    write_blob_list(s, "large", &t->large_blobs, full);
    write_blob_list(s, "smallword", &t->small_word_blobs, full);
    for (TO_ROW *r : rows) {
      write_to_row(s, r, full);
    }
  }
}

// ---- the members of the BaselineDetect object ---------------------------------------------------------------------

void write_detect(std::ostream &s, BaselineDetect *bd) {
  s << "BD " << bd->blocks_.size() << ' ' << F(bd->page_skew_.x()) << ' ' << F(bd->page_skew_.y()) << ' '
    << bd->debug_level_ << '\n';
  for (size_t i = 0; i < bd->blocks_.size(); ++i) {
    BaselineBlock *bb = bd->blocks_[i];
    s << "BB " << i << ' ' << B(bb->non_text_block_) << B(bb->good_skew_angle_) << ' ' << D(bb->skew_angle_) << ' '
      << D(bb->line_spacing_) << ' ' << D(bb->line_offset_) << ' ' << D(bb->model_error_) << ' ' << bb->rows_.size()
      << ' ' << bb->debug_level_ << '\n';
    for (size_t j = 0; j < bb->rows_.size(); ++j) {
      BaselineRow *row = bb->rows_[j];
      s << "BR " << i << ' ' << j << ' ' << box_text(row->bounding_box_) << ' ' << F(row->baseline_pt1_.x()) << ' '
        << F(row->baseline_pt1_.y()) << ' ' << F(row->baseline_pt2_.x()) << ' ' << F(row->baseline_pt2_.y()) << ' '
        << row->displacement_modes_.size();
      for (double d : row->displacement_modes_) {
        s << ' ' << D(d);
      }
      s << ' ' << D(row->disp_quant_factor_) << ' ' << D(row->fit_halfrange_) << ' ' << D(row->max_baseline_error_)
        << ' ' << D(row->baseline_error_) << ' ' << B(row->good_baseline_) << ' ' << D(row->BaselineAngle()) << ' '
        << D(row->StraightYAtX(0.0)) << ' ' << D(row->StraightYAtX(1000.5)) << '\n';
    }
  }
}

// Does a row of the blocks have no blobs? SetupBlobDisplacements has undefined behavior then
// (IntCastRounded of FLT_MAX), so the scenarios that call it are skipped.
bool has_empty_row(TO_BLOCK_LIST *blocks) {
  for (TO_BLOCK *tb : blocks_of(blocks)) {
    for (TO_ROW *r : rows_of(tb)) {
      if (r->blob_list()->empty()) {
        return true;
      }
    }
  }
  return false;
}

Lines result_lines(BaselineDetect *bd, TO_BLOCK_LIST *blocks) {
  std::ostringstream s;
  write_detect(s, bd);
  write_state(s, blocks, false);
  Lines l;
  std::istringstream in(s.str());
  std::string line;
  while (std::getline(in, line)) {
    l.push_back(line);
  }
  return l;
}

void write_state_file(std::ostream &out, const fs::path &dir, const std::string &name, TO_BLOCK_LIST *blocks) {
  std::ostringstream text;
  write_state(text, blocks, true);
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


// Text lines of a slope: every glyph is drawn on the baseline y0 + round(slope * (x - x0)), so the
// lines are rotated by atan(slope) (positive: the baseline goes down to the right in the image).
// Columns of text have their own slope.
int skew_y(int y0, int x, int x0, double slope) {
  return y0 + static_cast<int>(std::lround(slope * (x - x0)));
}

int draw_word_skew(Pix *p, Rng &g, int x, int y0, int x0, double slope, int xh, int letters) {
  for (int i = 0; i < letters; ++i) {
    int kind = g.ri(10);
    int gw = std::max(4, xh * 2 / 3 + g.range(-1, 2));
    x += draw_glyph(p, x, skew_y(y0, x, x0, slope), xh, kind, gw) + g.range(1, 3);
  }
  return x;
}

struct Column {
  int x0;
  int x1;
  double slope;
};

Pix *make_skewed_page(int w, int h, int xh, uint64_t seed, const std::vector<Column> &columns, int line_gap_extra) {
  Pix *p = blank(w, h);
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x1234567)};
  g.next();
  g.next();
  int line_h = xh * 3 + 6 + line_gap_extra;
  for (const Column &c : columns) {
    for (int y = xh * 2 + 8; y + xh < h; y += line_h) {
      int x = c.x0 + g.range(6, 14);
      while (x + 30 < c.x1 - 6) {
        x = draw_word_skew(p, g, x, y, c.x0, c.slope, xh, g.range(2, 7));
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
  v.push_back({"skew_small", make_skewed_page(640, 360, 11, 31, {{0, 640, 0.02}}, 0)});
  v.push_back({"skew_neg", make_skewed_page(640, 360, 11, 32, {{0, 640, -0.035}}, 2)});
  v.push_back({"skew_cols", make_skewed_page(900, 420, 12, 33, {{0, 300, 0.03}, {300, 600, 0.0}, {600, 900, -0.025}}, 0)});
  v.push_back({"skew_big", make_skewed_page(1000, 520, 18, 34, {{0, 1000, 0.06}}, 4)});
  v.push_back({"skew_steep", make_skewed_page(640, 400, 11, 35, {{0, 640, 0.3}}, 6)});
  v.push_back({"skew_tiny", make_skewed_page(420, 230, 8, 36, {{0, 420, 0.008}}, 0)});
  return v;
}

// ---- the scenarios ---------------------------------------------------------------------------------------

struct Setting2 {
  const char *name;
  const char *value;
  const char *def;
};

// What a scenario does after the real constructor. kind: 0 nothing more, 1 ComputeStraightBaselines,
// 2 ComputeStraightBaselines and ComputeBaselineSplinesAndXheights, 3 direct calls (see direct_*),
// 4 like 2 with another page skew.
struct Scn {
  const char *name;
  int kind;
  bool use_box_bottoms;
  bool enable_splines;
  bool remove_noise;
  bool old_baselines;
  Settings settings;
  int direct = 0;  // kind 3: 1 SpacingModelError, 2 FitLineSpacingModel, 3 the row measures, 4 the adjustments
};

const Settings kFuzzA = {{"textord_min_blob_height_fraction", "0.5", "0.75"},
                         {"textord_underline_width", "1.5", "2.0"},
                         {"textord_max_blob_overlaps", "2", "4"},
                         {"textord_chop_width", "1.0", "1.5"},
                         {"textord_spline_minblobs", "4", "8"},
                         {"textord_spline_medianwin", "4", "6"}};
const Settings kFuzzB = {{"textord_spline_shift_fraction", "0.05", "0.02"},
                         {"textord_xheight_mode_fraction", "0.3", "0.4"},
                         {"textord_xheight_error_margin", "0.2", "0.1"},
                         {"textord_lms_line_trials", "6", "12"},
                         {"textord_min_xheight", "6", "10"},
                         {"textord_new_initial_xheight", "0", "1"},
                         {"textord_fix_xheight_bug", "0", "1"},
                         {"textord_ascx_ratio_min", "1.1", "1.25"},
                         {"textord_descx_ratio_max", "0.8", "0.6"}};

const std::vector<Scn> kScenarios = {
    {"ctor", 0, false, false, false, false, {}},
    {"st1", 1, true, false, false, false, {}},
    {"st0", 1, false, false, false, false, {}},
    {"sp_b1_s0", 2, true, false, false, false, {}},
    {"sp_b0_s0", 2, false, false, false, false, {}},
    {"sp_b1_s1_n0_o0", 2, true, true, false, false, {}},
    {"sp_b1_s1_n1_o0", 2, true, true, true, false, {}},
    {"sp_b0_s1_n0_o0", 2, false, true, false, false, {}},
    {"sp_b0_s1_n1_o0", 2, false, true, true, false, {}},
    {"sp_b1_s1_n0_o1", 2, true, true, false, true, {}},
    {"sp_b0_s1_n1_o1", 2, false, true, true, true, {}},
    {"restore0", 2, true, true, true, false, {{"textord_restore_underlines", "0", "1"}}},
    {"fuzzA", 2, false, true, true, false, kFuzzA},
    {"fuzzB", 2, true, true, false, false, kFuzzB},
    {"pageskew", 4, true, true, false, false, {}},
    {"d_sme", 3, false, false, false, false, {}, 1},
    {"d_fls", 3, false, false, false, false, {}, 2},
    {"d_rows", 3, true, false, false, false, {}, 3},
    {"d_adj", 3, true, false, false, false, {}, 4},
};

Settings with_old_baselines(const Scn &s) {
  Settings v = s.settings;
  v.push_back({"textord_old_baselines", s.old_baselines ? "1" : "0", "1"});
  return v;
}

void write_row_members(std::ostream &s, size_t i, size_t j, BaselineRow *row) {
  s << "BR " << i << ' ' << j << ' ' << box_text(row->bounding_box_) << ' ' << F(row->baseline_pt1_.x()) << ' '
    << F(row->baseline_pt1_.y()) << ' ' << F(row->baseline_pt2_.x()) << ' ' << F(row->baseline_pt2_.y()) << ' '
    << row->displacement_modes_.size();
  for (double d : row->displacement_modes_) {
    s << ' ' << D(d);
  }
  s << ' ' << D(row->disp_quant_factor_) << ' ' << D(row->fit_halfrange_) << ' ' << D(row->max_baseline_error_) << ' '
    << D(row->baseline_error_) << ' ' << B(row->good_baseline_) << ' ' << D(row->BaselineAngle()) << ' '
    << D(row->StraightYAtX(0.0)) << ' ' << D(row->StraightYAtX(1000.5)) << '\n';
}

void direct_sme(std::ostream &os, Rng g) {
  Lines l;
  for (int i = 0; i < 300; ++i) {
    double perp = g.range(-300000, 300000) / 100.0;
    double spacing = g.range(300, 20000) / 100.0;
    double offset = g.range(-1500, 1500) / 100.0;
    l.push_back(D(BaselineBlock::SpacingModelError(perp, spacing, offset)));
  }
  emit(os, "d_sme", l);
}

void direct_fls(std::ostream &os, BaselineDetect *bd, Rng g) {
  Lines l;
  if (bd->blocks_.empty()) {
    l.push_back("NOBLOCK");
    emit(os, "d_fls", l);
    return;
  }
  BaselineBlock *bb = bd->blocks_[0];
  for (int iter = 0; iter < 120; ++iter) {
    int n = g.range(0, 14);
    double base = g.range(-50000, 50000) / 100.0;
    double gap = g.range(2000, 12000) / 100.0;
    std::vector<double> positions;
    double at = base;
    for (int i = 0; i < n; ++i) {
      positions.push_back(at + g.range(-250, 250) / 100.0);
      at += gap * (g.ri(5) == 0 ? 2 : 1);
    }
    double m_in = iter % 9 == 0 ? 0.0 : gap * (90 + g.range(0, 20)) / 100.0;
    double m_out = -1.0;
    double c_out = -1.0;
    int idx = -7;
    double r = bb->FitLineSpacingModel(positions, m_in, &m_out, &c_out, &idx);
    l.push_back("F " + N(n) + " " + D(m_in) + " " + D(r) + " " + D(m_out) + " " + D(c_out) + " " + N(idx));
    double m2 = -1.0;
    double c2 = -1.0;
    double r2 = bb->FitLineSpacingModel(positions, m_in, &m2, &c2, nullptr);
    l.push_back("G " + D(r2) + " " + D(m2) + " " + D(c2));
  }
  emit(os, "d_fls", l);
}

void direct_rows(std::ostream &os, BaselineDetect *bd, Rng g) {
  Lines l;
  for (size_t i = 0; i < bd->blocks_.size(); ++i) {
    BaselineBlock *bb = bd->blocks_[i];
    for (size_t j = 0; j < bb->rows_.size(); ++j) {
      BaselineRow *r = bb->rows_[j];
      std::ostringstream s;
      s << "RW " << i << ' ' << j;
      for (int k = 0; k < 3; ++k) {
        float dx = 1.0f - g.range(0, 30) / 10000.0f;
        float dy = g.range(-300, 300) / 10000.0f;
        FCOORD dir(dx, dy);
        s << ' ' << D(r->PerpDisp(dir));
      }
      for (double x : {-50.5, 0.0, 17.0, 640.25}) {
        s << ' ' << D(r->StraightYAtX(x));
      }
      for (int k = 0; k < 2; ++k) {
        float px = static_cast<float>(g.range(0, 90000)) / 100.0f;
        float py = static_cast<float>(g.range(0, 60000)) / 100.0f;
        FCOORD pt(px, py);
        s << ' ' << F(r->PerpDistanceFromBaseline(pt));
      }
      if (j + 1 < bb->rows_.size()) {
        s << ' ' << D(r->SpaceBetween(*bb->rows_[j + 1]));
      }
      l.push_back(s.str());
    }
  }
  emit(os, "d_rows", l);
}

void direct_adj(std::ostream &os, BaselineDetect *bd, Rng g) {
  Lines l;
  for (size_t i = 0; i < bd->blocks_.size(); ++i) {
    BaselineBlock *bb = bd->blocks_[i];
    for (size_t j = 0; j < bb->rows_.size(); ++j) {
      BaselineRow *r = bb->rows_[j];
      FCOORD dir(1.0f, g.range(-40, 40) / 1000.0f);
      r->AdjustBaselineToParallel(0, dir);
      double spacing = g.range(500, 6000) / 100.0;
      double offset = g.range(0, 1000) / 100.0;
      double ret = r->AdjustBaselineToGrid(0, dir, spacing, offset);
      std::ostringstream s;
      s << "AD " << D(spacing) << ' ' << D(offset) << ' ' << D(ret) << '\n';
      write_row_members(s, i, j, r);
      std::string text = s.str();
      std::istringstream in(text);
      std::string line;
      while (std::getline(in, line)) {
        l.push_back(line);
      }
    }
  }
  emit(os, "d_adj", l);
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

// Forks a child that runs fn and returns its text; the parent returns the text. A fork gives every
// scenario the same untouched state.
std::string fork_child(const std::function<std::string()> &fn) {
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
  return all;
}

// Runs one scenario in the current process (a child) and returns its text.
std::string run_scenario(const Scn &s, CCStruct &cc, Textord &tx, ICOORD page_tr, void *self, int debug,
                         const FCOORD *skew, TO_BLOCK_LIST *blocks, bool empty_row, Rng g) {
  (void)tx;
  std::ostringstream os;
  if (empty_row && s.kind != 0 && s.direct != 1 && s.direct != 2) {
    emit(os, s.name, Lines{"SKIP empty_row"});
    return os.str();
  }
  apply_settings(cc, with_old_baselines(s), true);
  FCOORD other_skew(0.9998f, 0.02f);
  real_ctor(self, debug, s.kind == 4 ? &other_skew : skew, blocks);
  BaselineDetect *bd = reinterpret_cast<BaselineDetect *>(self);
  switch (s.kind) {
    case 0:
      break;
    case 1:
      bd->ComputeStraightBaselines(s.use_box_bottoms);
      break;
    case 2:
    case 4:
      bd->ComputeStraightBaselines(s.use_box_bottoms);
      bd->ComputeBaselineSplinesAndXheights(page_tr, s.enable_splines, s.remove_noise, false, &tx);
      break;
    default:
      if (s.direct == 3 || s.direct == 4) {
        bd->ComputeStraightBaselines(s.use_box_bottoms);
      }
      break;
  }
  if (s.kind == 3) {
    switch (s.direct) {
      case 1:
        direct_sme(os, g);
        break;
      case 2:
        direct_fls(os, bd, g);
        break;
      case 3:
        direct_rows(os, bd, g);
        break;
      default:
        direct_adj(os, bd, g);
        break;
    }
  }
  emit(os, std::string(s.name) + ".state", result_lines(bd, blocks));
  return os.str();
}

// ---- a configuration of one page -------------------------------------------------------------------------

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
    {"c5", 0, PSM_SINGLE_BLOCK_VERT_TEXT, {}},
};

// Configurations for the small pages: a single line, a single word and a single character (one row
// from make_single_row), raw line, and two with blobs marked as leaders (repeated char words).
const std::vector<Config> kSmallConfigs = {
    {"c4", 1, PSM_SINGLE_LINE, {}},
    {"w8", 0, PSM_SINGLE_WORD, {}},
    {"w10", 0, PSM_SINGLE_CHAR, {}},
    {"c13", 0, PSM_RAW_LINE, {}},
    {"r1", 1, PSM_SINGLE_BLOCK, {}, 1},
    {"r3", 1, PSM_SINGLE_BLOCK, {}, 3},
};

// Textord alone never marks blobs as leaders: the column finder does that in the automatic page
// segmentation. The leader configurations mark the blobs that are small in both directions (1),
// narrow (2) or in runs of 6 of every 9 (3) by their flow, so that mark_repeated_chars of
// compute_row_xheight finds repeated sets in the rows.
void mark_leaders(TO_BLOCK_LIST *blks, int kind) {
  for (TO_BLOCK *tb : blocks_of(blks)) {
    for (TO_ROW *row : rows_of(tb)) {
      int k = 0;
      for (BLOBNBOX *b : boxes_of(row)) {
        TBOX bb = b->bounding_box();
        float ref = 0.5f * tb->line_size;
        bool leader = kind == 1   ? (bb.width() <= ref && bb.height() <= ref)
                      : kind == 2 ? (bb.width() <= 0.4f * tb->line_size)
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
  ICOORD page_tr(static_cast<int16_t>(pg.w), static_cast<int16_t>(pg.h));

  g_ctor_hook = [&](void *self, int debug, const FCOORD *skew, TO_BLOCK_LIST *blks) {
    if (cfg.leaders != 0) {
      mark_leaders(blks, cfg.leaders);
    }
    write_state_file(out, state_dir, state_name, blks);
    bool empty_row = has_empty_row(blks);
    int scn_index = 0;
    for (const Scn &s : kScenarios) {
      int idx = scn_index++;
      g_label = state_name + " " + s.name;
      Rng g = make_rng(seed, config_index, idx);
      out << fork_child([&]() {
        return run_scenario(s, cc, tx, page_tr, self, debug, skew, blks, empty_row, g);
      });
    }
  };
  try {
    tx.TextordPage(cfg.psm, FCOORD(1.0f, 0.0f), pg.w, pg.h, pg.img, thr, grey, false, &diacritic_blobs, blocks,
                   &tbs, &gradient);
  } catch (const Stop &) {
  }
  g_ctor_hook = nullptr;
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

}  // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("BASELINEDETECT_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::path state_dir = out_dir / "states";
  fs::create_directories(state_dir);
  std::ofstream out(out_dir / "baselinedetect-expected.txt");

  int images = 0;
  uint64_t seed = 1;
  const char *only = std::getenv("BASELINEDETECT_ONLY");
  std::vector<Synthetic> synthetic = make_synthetic();
  for (Synthetic &s : synthetic) {
    if (only != nullptr && s.name.find(only) == std::string::npos) {
      pixDestroy(&s.bin);
      ++seed;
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
  for (const std::string &name : names) {
    if (only != nullptr && name.find(only) == std::string::npos) {
      ++seed;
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
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
