// Native reference for page results: ccstruct/pageres.cpp (PAGE_RES, BLOCK_RES, ROW_RES, WERD_RES,
// PAGE_RES_IT), boxword.cpp, rejctmap.cpp, seam.cpp, split.cpp and blamer.cpp. Everything is the real
// upstream code.
//
// Usage: harness BINARIZE_DIR WERD_DIR ENG_TRAINEDDATA ARA_TRAINEDDATA OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh); files starting with "rect__" are
//                 cropped variants and are skipped. Only method 0 is used (as the werd harness).
//   WERD_DIR      the output of the werd harness: its synthetic/<name>.pnm page images are read.
//   *_TRAINEDDATA the models whose LSTM unicharsets (eng and ara) are used for the recognition results.
//   OUT_DIR       receives pageres-expected.txt.
//
// For every image (and for both unicharsets) the harness runs block_edges, builds C_BLOBs, sorts them in
// text-line order, builds WERDs, ROWs and BLOCKs and then, in this order:
//   pages   PAGE_RES with and without merge_similar_words (ROW_RES combinations), PAGE_RES_IT walks
//           (forward, forward_with_empties, forward_paragraph, forward_block, restart_row, start_block,
//           cmp);
//   words   SetupForRecognition on every word (normal, fake, empty and non-text words), then synthetic
//           recognition results made with an LCG (BLOB_CHOICE lists in the ratings matrix, WERD_CHOICEs
//           with random states): LogNewRawChoice, LogNewCookedChoice, FilterWordChoices,
//           ComputeAdaptionThresholds, ReplaceBestChoice (RebuildBestState, SetupBoxWord,
//           SetScriptPositions), BestChoiceToCorrectText, FakeClassifyWord, InsertSeam, the blob
//           mergers (MergeAdjacentBlobs, ConditionalBlobMerge, fix_quotes, fix_hyphens,
//           merge_tess_fails), copies (copy constructor, operator=, deep_copy, InitForRetryRecognition,
//           ConsumeWordResults) and the REJMAP operations on the reject maps of the words;
//   seams   SPLIT and SEAM operations on copies of the chopped blobs;
//   edits   PAGE_RES_IT InsertSimpleCloneWord, ReplaceCurrentWord, DeleteCurrentWord,
//           MakeCurrentWordFuzzy, ResetWordIterator, rej_stat_word, and the page walks after them.
// After the images the harness runs the standalone cases: REJ and REJMAP, BoxWord, SEAM on synthetic
// outlines and BlamerBundle.
//
// Output: "I <key> <lang> <w> <h> <outlines>" starts an image, then sections. A section is
// "S <name> <count> <hash>" followed by the lines of the section: all of them when there are at most 40
// (or when the environment variable PAGERES_FULL is set), otherwise the first 12 and the last 4. The hash
// covers every line. The managed test (tests/Tesseract.Managed.Tests/CCStruct/PageResDifferentialTests.cs)
// repeats every operation and must write the identical lines; the operations are mirrored there: keep both
// files in step. Where a function takes several random draws, the draws are made in separate statements
// (the order of evaluation of arguments is unspecified).
#include "blamer.h"
#include "blobs.h"
#include "boxword.h"
#include "coutln.h"
#include "crakedge.h"
#include "edgloop.h"
#include "image.h"
#include "matrix.h"
#include "normalis.h"
#include "ocrblock.h"
#include "ocrpara.h"
#include "ocrrow.h"
#include "pageres.h"
#include "pdblock.h"
#include "points.h"
#include "polyblk.h"
#include "ratngs.h"
#include "rect.h"
#include "rejctmap.h"
#include "scanedg.h"
#include "seam.h"
#include "serialis.h"
#include "split.h"
#include "stepblob.h"
#include "tessdatamanager.h"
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
#include <functional>
#include <iostream>
#include <list>
#include <map>
#include <sstream>
#include <string>
#include <utility>
#include <vector>

using namespace tesseract;
namespace fs = std::filesystem;

namespace {

constexpr uint64_t kBasis = UINT64_C(14695981039346656037);
constexpr int kMaxBlobs = 700;      // blobs used per image
constexpr int kMaxSetupWords = 120; // words that get SetupForRecognition
constexpr int kMaxHeavyWords = 14;  // words that get the copies, mergers and seams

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

void mixf(uint64_t &h, float f) {
  mix(h, static_cast<int64_t>(fbits(f)));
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

std::string F(float f) {
  return hex32(fbits(f));
}

std::string hexbytes(const std::string &s) {
  std::string r;
  for (unsigned char c : s) {
    char buf[4];
    snprintf(buf, sizeof(buf), "%02x", c);
    r += buf;
  }
  return r;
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

// The sections of a run, in the order of their first use.
struct Sections {
  std::list<std::pair<std::string, Lines>> list;
  Lines &operator[](const std::string &name) {
    for (auto &p : list) {
      if (p.first == name) {
        return p.second;
      }
    }
    list.push_back(std::make_pair(name, Lines()));
    return list.back().second;
  }
  void write(std::ostream &out) {
    for (auto &p : list) {
      emit(out, p.first, p.second);
    }
    list.clear();
  }
};

// ---- dump helpers ---------------------------------------------------------------------------------

std::string box_text(const TBOX &b) {
  return N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());
}

void mix_box(uint64_t &h, const TBOX &b) {
  mix(h, b.left());
  mix(h, b.bottom());
  mix(h, b.right());
  mix(h, b.top());
}

void mix_edgept(uint64_t &h, const EDGEPT *p) {
  mix(h, p->pos.x);
  mix(h, p->pos.y);
  mix(h, p->vec.x);
  mix(h, p->vec.y);
  mix(h, p->is_hidden ? 1 : 0);
  mix(h, p->runlength);
  mix(h, p->dir);
  mix(h, p->fixed ? 1 : 0);
  mix(h, p->start_step);
  mix(h, p->step_count);
  mix(h, p->src_outline != nullptr ? 1 : 0);
}

uint64_t tessline_hash(const TESSLINE *o) {
  uint64_t h = kBasis;
  mix(h, o->topleft.x);
  mix(h, o->topleft.y);
  mix(h, o->botright.x);
  mix(h, o->botright.y);
  mix(h, o->start.x);
  mix(h, o->start.y);
  mix(h, o->is_hole ? 1 : 0);
  int n = 0;
  if (o->loop != nullptr) {
    const EDGEPT *p = o->loop;
    do {
      mix_edgept(h, p);
      p = p->next;
      ++n;
    } while (p != o->loop && n < 100000);
  }
  mix(h, n);
  return h;
}

uint64_t tblob_hash(const TBLOB *b) {
  uint64_t h = kBasis;
  int n = 0;
  for (const TESSLINE *o = b->outlines; o != nullptr && n < 100000; o = o->next) {
    mix(h, static_cast<int64_t>(tessline_hash(o)));
    ++n;
  }
  mix(h, n);
  mix_box(h, b->bounding_box());
  return h;
}

uint64_t denorm_hash(const DENORM &d) {
  uint64_t h = kBasis;
  mixf(h, d.x_origin_);
  mixf(h, d.y_origin_);
  mixf(h, d.x_scale_);
  mixf(h, d.y_scale_);
  mixf(h, d.final_xshift_);
  mixf(h, d.final_yshift_);
  mix(h, d.inverse() ? 1 : 0);
  mix(h, d.rotation_ != nullptr ? 1 : 0);
  if (d.rotation_ != nullptr) {
    mixf(h, d.rotation_->x());
    mixf(h, d.rotation_->y());
  }
  mix(h, d.x_map_ != nullptr ? 1 : 0);
  mix(h, d.y_map_ != nullptr ? 1 : 0);
  mix(h, d.block_ != nullptr ? 1 : 0);
  int depth = 0;
  for (const DENORM *p = d.predecessor_; p != nullptr && depth < 50; p = p->predecessor_) {
    ++depth;
  }
  mix(h, depth);
  static const int pts[6][2] = {{0, 0}, {10, 20}, {-5, 7}, {100, 100}, {300, -40}, {7, 64}};
  for (const auto &p : pts) {
    TPOINT in(static_cast<TDimension>(p[0]), static_cast<TDimension>(p[1]));
    TPOINT out;
    d.NormTransform(nullptr, in, &out);
    mix(h, out.x);
    mix(h, out.y);
    d.DenormTransform(nullptr, in, &out);
    mix(h, out.x);
    mix(h, out.y);
    FCOORD fin(static_cast<float>(p[0]) + 0.25f, static_cast<float>(p[1]) - 0.5f);
    FCOORD fout;
    d.NormTransform(nullptr, fin, &fout);
    mixf(h, fout.x());
    mixf(h, fout.y());
  }
  return h;
}

uint64_t twerd_hash(const TWERD *w) {
  uint64_t h = kBasis;
  mix(h, w->latin_script ? 1 : 0);
  mix(h, static_cast<int64_t>(w->blobs.size()));
  for (const TBLOB *b : w->blobs) {
    mix(h, static_cast<int64_t>(tblob_hash(b)));
    mix(h, static_cast<int64_t>(denorm_hash(b->denorm())));
  }
  return h;
}

std::string boxword_text(const BoxWord *b) {
  if (b == nullptr) {
    return "null";
  }
  std::string s = N(b->length()) + ":" + box_text(b->bounding_box());
  for (unsigned i = 0; i < b->length(); ++i) {
    s += ";" + box_text(b->BlobBox(i));
  }
  return s;
}

std::string rej_text(const REJ &r) {
  std::string s;
  for (int f = R_TESS_FAILURE; f <= R_MINIMAL_REJ_ACCEPT; ++f) {
    s += r.flag(static_cast<REJ_FLAGS>(f)) ? '1' : '0';
  }
  s += r.display_char();
  s += r.perm_rejected() ? 'p' : '-';
  s += r.rejected() ? 'r' : '-';
  s += r.accept_if_good_quality() ? 'g' : '-';
  s += r.recoverable() ? 'v' : '-';
  return s;
}

std::string rejmap_text(const REJMAP &m) {
  std::string s = N(m.length()) + "/" + N(m.accept_count()) + "/" + N(m.reject_count()) + "/" +
                  (m.recoverable_rejects() ? "1" : "0") + (m.quality_recoverable_rejects() ? "1" : "0");
  for (unsigned i = 0; i < m.length(); ++i) {
    s += " " + rej_text(m[i]);
  }
  return s;
}

std::string choice_text(const WERD_CHOICE *c) {
  if (c == nullptr) {
    return "null";
  }
  std::string s = "len=" + N(c->length()) + " r=" + F(c->rating()) + " c=" + F(c->certainty()) +
                  " p=" + N(c->permuter()) + " af=" + F(c->adjust_factor()) +
                  " da=" + N(c->dangerous_ambig_found() ? 1 : 0) +
                  " so=" + N(c->unichars_in_script_order() ? 1 : 0) + " xh=" + F(c->min_x_height()) +
                  "," + F(c->max_x_height()) + " ids=";
  for (unsigned i = 0; i < c->length(); ++i) {
    s += (i ? "," : "") + N(c->unichar_id(i));
  }
  s += " st=";
  for (unsigned i = 0; i < c->length(); ++i) {
    s += (i ? "," : "") + N(c->state(i));
  }
  s += " ce=";
  for (unsigned i = 0; i < c->length(); ++i) {
    s += (i ? "," : "") + F(c->certainty(i));
  }
  s += " sp=";
  for (unsigned i = 0; i < c->length(); ++i) {
    s += (i ? "," : "") + N(c->BlobPosition(i));
  }
  s += " u=" + hexbytes(c->unichar_string());
  return s;
}

uint64_t choice_hash(const WERD_CHOICE *c) {
  return hash_str(choice_text(c));
}

std::string blobchoice_text(BLOB_CHOICE *b) {
  return N(b->unichar_id()) + ":" + F(b->rating()) + ":" + F(b->certainty()) + ":" +
         N(b->fontinfo_id()) + ":" + N(b->fontinfo_id2()) + ":" + N(b->script_id()) + ":" +
         N(b->matrix_cell().col) + "/" + N(b->matrix_cell().row) + ":" + F(b->min_xheight()) + ":" +
         F(b->max_xheight()) + ":" + F(b->yshift()) + ":" + N(b->classifier());
}

uint64_t matrix_hash(MATRIX *m) {
  if (m == nullptr) {
    return 0;
  }
  uint64_t h = kBasis;
  mix(h, m->dimension());
  mix(h, m->bandwidth());
  for (int col = 0; col < m->dimension(); ++col) {
    for (int row = col; row < m->dimension() && row < col + m->bandwidth(); ++row) {
      BLOB_CHOICE_LIST *list = m->get(col, row);
      if (list == nullptr) {
        mix(h, -1);
      } else {
        mix(h, list->length());
        BLOB_CHOICE_IT it(list);
        for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
          mix(h, static_cast<int64_t>(hash_str(blobchoice_text(it.data()))));
        }
      }
    }
  }
  return h;
}

std::string seam_text(const SEAM *s) {
  if (s == nullptr) {
    return "null";
  }
  std::string t = F(s->priority_) + "@" + N(s->location_.x) + "," + N(s->location_.y) + "/" +
                  N(s->widthp_) + "/" + N(s->widthn_) + "/" + N(s->num_splits_);
  for (int i = 0; i < s->num_splits_; ++i) {
    const SPLIT &sp = s->splits_[i];
    t += "[" + N(sp.point1->pos.x) + "," + N(sp.point1->pos.y) + "-" + N(sp.point2->pos.x) + "," +
         N(sp.point2->pos.y) + "]";
  }
  return t;
}

std::string ints_text(const std::vector<int> &v) {
  std::string s;
  for (size_t i = 0; i < v.size(); ++i) {
    s += (i ? "," : "") + N(v[i]);
  }
  return s;
}

std::string word_line(WERD *w) {
  if (w == nullptr) {
    return "null";
  }
  uint64_t hc = kBasis;
  C_BLOB_IT it(w->cblob_list());
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    mix_box(hc, it.data()->bounding_box());
    mix(hc, it.data()->out_list()->length());
  }
  uint64_t hr = kBasis;
  C_BLOB_IT rit(w->rej_cblob_list());
  for (rit.mark_cycle_pt(); !rit.cycled_list(); rit.forward()) {
    mix_box(hr, rit.data()->bounding_box());
  }
  int flags = 0;
  for (int f = W_SEGMENTED; f <= W_INVERSE; ++f) {
    if (w->flag(static_cast<WERD_FLAGS>(f))) {
      flags |= 1 << f;
    }
  }
  return N(w->space()) + " " + N(flags) + " " + N(w->script_id()) + " " +
         box_text(w->bounding_box()) + " " + N(w->cblob_list()->length()) + " " +
         N(w->rej_cblob_list()->length()) + " " + hex64(hc) + " " + hex64(hr);
}

// Everything in a WERD_RES, as one line.
std::string wr_text(WERD_RES *r) {
  if (r == nullptr) {
    return "null";
  }
  std::string s = "word=" + word_line(r->word);
  s += " bln=" + boxword_text(r->bln_boxes);
  s += " row=" + N(r->blob_row != nullptr ? 1 : 0);
  s += " dn=" + hex64(denorm_hash(r->denorm));
  s += " uch=" + N(r->uch_set != nullptr ? static_cast<int>(r->uch_set->size()) : -1);
  s += " chop=" + (r->chopped_word != nullptr ? hex64(twerd_hash(r->chopped_word)) + "/" + N(r->chopped_word->NumBlobs()) : std::string("null"));
  s += " seams=" + N(r->seam_array.size());
  for (const SEAM *sm : r->seam_array) {
    s += ";" + seam_text(sm);
  }
  s += " bw=" + ints_text(r->blob_widths) + " bg=" + ints_text(r->blob_gaps);
  s += " ts=" + N(r->timesteps.size()) + "," + N(r->segmented_timesteps.size()) + "," +
       N(r->CTC_symbol_choices.size()) + "," + N(r->leading_space ? 1 : 0) + "," + N(r->end);
  s += " rat=" + (r->ratings != nullptr ? hex64(matrix_hash(r->ratings)) : std::string("null"));
  int best_index = -1;
  {
    int k = 0;
    WERD_CHOICE_IT it(&r->best_choices);
    for (it.mark_cycle_pt(); !it.cycled_list(); it.forward(), ++k) {
      if (it.data() == r->best_choice) {
        best_index = k;
      }
    }
  }
  s += " best=" + N(best_index) + "/" + choice_text(r->best_choice);
  s += " raw=" + choice_text(r->raw_choice);
  s += " ep=" + choice_text(r->ep_choice);
  s += " cooked=" + N(r->best_choices.length());
  {
    WERD_CHOICE_IT it(&r->best_choices);
    for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
      s += ";" + hex64(choice_hash(it.data()));
    }
  }
  s += " bb=" + (r->blamer_bundle != nullptr ? std::string(r->blamer_bundle->IncorrectReason()) + "/" + hexbytes(r->blamer_bundle->debug()) : std::string("null"));
  s += " rb=" + (r->rebuild_word != nullptr ? hex64(twerd_hash(r->rebuild_word)) + "/" + N(r->rebuild_word->NumBlobs()) : std::string("null"));
  s += " box=" + boxword_text(r->box_word);
  s += " bs=" + ints_text(r->best_state);
  s += " ct=";
  for (size_t i = 0; i < r->correct_text.size(); ++i) {
    s += (i ? "," : "") + hexbytes(r->correct_text[i]);
  }
  s += " rej=" + rejmap_text(r->reject_map);
  s += " fl=" + N(r->tess_failed) + N(r->tess_accepted) + N(r->tess_would_adapt) + N(r->done) +
       N(r->small_caps) + N(r->underlined) + N(r->odd_size) + N(r->budget_skipped) +
       N(r->guessed_x_ht) + N(r->guessed_caps_ht) + N(r->combination) + N(r->part_of_combo) +
       N(r->reject_spaces) + N(r->fontinfo != nullptr) + N(r->fontinfo2 != nullptr);
  s += " fc=" + N(r->fontinfo_id_count) + "," + N(r->fontinfo_id2_count) + " cr=" + N(r->unlv_crunch_mode);
  s += " h=" + F(r->x_height) + "," + F(r->caps_height) + "," + F(r->baseline_shift) + "," + F(r->space_certainty);
  return s;
}

std::string wr_short(WERD_RES *r) {
  return hex64(hash_str(wr_text(r)));
}

// ---- page structure --------------------------------------------------------------------------------

void copy_outlines(C_OUTLINE_LIST *src, C_OUTLINE_LIST *dest) {
  C_OUTLINE_IT from(src);
  C_OUTLINE_IT to(dest);
  for (from.mark_cycle_pt(); !from.cycled_list(); from.forward()) {
    to.add_to_end(C_OUTLINE::deep_copy(from.data()));
  }
}

struct Page {
  BLOCK_LIST blocks;
  std::vector<WERD *> words; // all the words on the rows, in order
};

// The blobs in text-line order: a total order of (band, x middle, box, index).
struct BlobKey {
  int band;
  int xm;
  TBOX box;
  int index;
  C_BLOB *blob;
};

bool key_less(const BlobKey &a, const BlobKey &b) {
  if (a.band != b.band) {
    return a.band > b.band;
  }
  if (a.xm != b.xm) {
    return a.xm < b.xm;
  }
  if (a.box.left() != b.box.left()) {
    return a.box.left() < b.box.left();
  }
  if (a.box.bottom() != b.box.bottom()) {
    return a.box.bottom() < b.box.bottom();
  }
  if (a.box.right() != b.box.right()) {
    return a.box.right() < b.box.right();
  }
  if (a.box.top() != b.box.top()) {
    return a.box.top() < b.box.top();
  }
  return a.index < b.index;
}

// Builds words, rows and blocks from copies of the blobs in good. The random draws are made in a fixed
// order.
Page *build_page(C_BLOB_LIST *good, Rng &g) {
  Page *page = new Page;
  std::vector<BlobKey> keys;
  {
    C_BLOB_IT it(good);
    int index = 0;
    for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
      if (index >= kMaxBlobs) {
        break;
      }
      C_BLOB *copy = C_BLOB::deep_copy(it.data());
      TBOX b = copy->bounding_box();
      BlobKey k;
      k.band = ((b.bottom() + b.top()) / 2) / 40;
      k.xm = (b.left() + b.right()) / 2;
      k.box = b;
      k.index = index;
      k.blob = copy;
      keys.push_back(k);
      ++index;
    }
  }
  std::sort(keys.begin(), keys.end(), key_less);
  // Words.
  size_t pos = 0;
  while (pos < keys.size()) {
    int size = g.range(1, 5);
    C_BLOB_LIST group;
    C_BLOB_IT git(&group);
    for (int i = 0; i < size && pos < keys.size(); ++i, ++pos) {
      git.add_to_end(keys[pos].blob);
    }
    int blanks = g.range(0, 3);
    WERD *word = new WERD(&group, static_cast<uint8_t>(blanks), nullptr);
    int rep = g.ri(14);
    int fuzzy = g.ri(5);
    int inverse = g.ri(12);
    word->set_flag(W_REP_CHAR, rep == 0);
    word->set_flag(W_FUZZY_NON, fuzzy == 0);
    word->set_flag(W_INVERSE, inverse == 0);
    page->words.push_back(word);
  }
  // Rows.
  std::vector<ROW *> rows;
  pos = 0;
  while (pos < page->words.size()) {
    size_t group = static_cast<size_t>(g.range(1, 7));
    group = std::min(group, page->words.size() - pos);
    TBOX box;
    for (size_t i = 0; i < group; ++i) {
      box += page->words[pos + i]->bounding_box();
    }
    int left = box.left();
    int right = box.right();
    int segs = g.range(1, 3);
    std::vector<int32_t> xstarts(segs + 1);
    for (int i = 0; i <= segs; ++i) {
      xstarts[i] = left + (right - left + 1) * i / segs;
    }
    std::vector<double> coeffs(segs * 3);
    for (int i = 0; i < segs; ++i) {
      int slope = g.range(-2, 2);
      coeffs[i * 3] = 0.0;
      coeffs[i * 3 + 1] = slope / 64.0;
      coeffs[i * 3 + 2] = box.bottom();
    }
    int height = box.top() - box.bottom();
    float x_height = std::max(2.0f, height * 0.6f);
    float asc = height * 0.25f;
    float desc = -(height * 0.15f);
    int wild = g.ri(4);
    if (wild == 0) {
      int xh = g.range(4, 60);
      int a = g.range(0, 40);
      int d = g.range(0, 40);
      x_height = xh / 2.0f;
      asc = a / 4.0f;
      desc = -d / 4.0f;
    }
    int kern = g.range(0, 5);
    int space = g.range(3, 20);
    ROW *row = new ROW(segs, xstarts.data(), coeffs.data(), x_height, asc, desc,
                       static_cast<int16_t>(kern), static_cast<int16_t>(space));
    WERD_IT wit(row->word_list());
    for (size_t i = 0; i < group; ++i) {
      wit.add_to_end(page->words[pos + i]);
    }
    row->recalc_bounding_box();
    int body = g.ri(5);
    if (body == 0) {
      int bs = g.range(4, 60);
      row->set_body_size(bs / 2.0f);
    }
    int with_empty = g.ri(9);
    if (with_empty == 0) {
      C_BLOB_LIST none;
      WERD *empty = new WERD(&none, 1, nullptr);
      wit.add_to_end(empty);
    }
    rows.push_back(row);
    pos += group;
  }
  // Blocks: up to four, one of them without rows, one that is not text, rotations and paragraphs.
  BLOCK_IT bit(&page->blocks);
  size_t rpos = 0;
  int nblocks = std::min<int>(4, static_cast<int>(rows.size()));
  int index = 0;
  int empty_at = g.ri(3);
  PARA *para = nullptr;
  auto add_block = [&](size_t group, int idx, bool is_empty) {
    TBOX box;
    for (size_t i = 0; i < group; ++i) {
      box += rows[rpos + i]->bounding_box();
    }
    int xmin = std::max<int>(box.left() - 5, -32000);
    int ymin = std::max<int>(box.bottom() - 5, -32000);
    int xmax = std::min<int>(box.right() + 5, 32000);
    int ymax = std::min<int>(box.top() + 5, 32000);
    if (is_empty) {
      xmin = 0;
      ymin = 0;
      xmax = 10;
      ymax = 10;
    }
    std::string name = "block" + N(idx);
    BLOCK *block = new BLOCK(name.c_str(), idx % 2 == 0, 1, 5, static_cast<TDimension>(xmin),
                             static_cast<TDimension>(ymin), static_cast<TDimension>(xmax),
                             static_cast<TDimension>(ymax));
    int rot = g.ri(5);
    if (rot == 1) {
      block->set_re_rotation(FCOORD(0.0f, 1.0f));
    } else if (rot == 2) {
      block->set_re_rotation(FCOORD(-1.0f, 0.0f));
    } else if (rot == 3) {
      block->set_re_rotation(FCOORD(0.0f, -1.0f));
    }
    int nontext = g.ri(7);
    if (nontext == 0 && !is_empty) {
      ICOORDELT_LIST *points = new ICOORDELT_LIST;
      ICOORDELT_IT pit(points);
      int pts[4][2] = {{xmin, ymin}, {xmin, ymax}, {xmax, ymax}, {xmax, ymin}};
      for (auto &p : pts) {
        pit.add_to_end(new ICOORDELT(static_cast<TDimension>(p[0]), static_cast<TDimension>(p[1])));
      }
      block->pdblk.set_poly_block(new POLY_BLOCK(points, PT_FLOWING_IMAGE));
    }
    ROW_IT rit(block->row_list());
    PARA_IT para_it(block->para_list());
    for (size_t i = 0; i < group; ++i) {
      ROW *row = rows[rpos + i];
      int newpara = g.ri(3);
      int nopara = g.ri(6);
      if (para == nullptr || newpara == 0) {
        para = new PARA;
        para_it.add_to_end(para);
      }
      if (nopara != 0) {
        row->set_para(para);
      }
      rit.add_to_end(row);
    }
    bit.add_to_end(block);
    rpos += group;
  };
  while (rpos < rows.size() && index < nblocks) {
    if (index == empty_at) {
      add_block(0, index, true);
      ++index;
      continue;
    }
    size_t group = (index == nblocks - 1) ? rows.size() - rpos
                                          : std::max<size_t>(1, (rows.size() - rpos) / (nblocks - index));
    group = std::min(group, rows.size() - rpos);
    add_block(group, index, false);
    ++index;
    para = nullptr;
  }
  if (empty_at >= index) {
    add_block(0, index, true);
  }
  return page;
}

// The page as lines: blocks, rows and words of the results.
Lines page_lines(PAGE_RES *p) {
  Lines lines;
  lines.push_back("page " + N(p->char_count) + " " + N(p->rej_count) + " " + N(p->rejected) + " " +
                  ints_text(p->blame_reasons) + " " + N(p->misadaption_log.size()));
  BLOCK_RES_IT bit(&p->block_res_list);
  int bi = 0;
  for (bit.mark_cycle_pt(); !bit.cycled_list(); bit.forward(), ++bi) {
    BLOCK_RES *b = bit.data();
    lines.push_back("block " + N(bi) + " " + N(b->char_count) + " " + N(b->rej_count) + " " +
                    N(b->font_class) + " " + N(b->row_count) + " " + F(b->x_height) + " " +
                    N(b->font_assigned) + " rows=" + N(b->row_res_list.length()));
    ROW_RES_IT rit(&b->row_res_list);
    int ri = 0;
    for (rit.mark_cycle_pt(); !rit.cycled_list(); rit.forward(), ++ri) {
      ROW_RES *r = rit.data();
      lines.push_back(" row " + N(ri) + " " + N(r->char_count) + " " + N(r->rej_count) + " " +
                      N(r->whole_word_rej_count) + " words=" + N(r->word_res_list.length()) + " rw=" +
                      N(r->row->word_list()->length()));
      WERD_RES_IT wit(&r->word_res_list);
      int wi = 0;
      for (wit.mark_cycle_pt(); !wit.cycled_list(); wit.forward(), ++wi) {
        lines.push_back("  w " + N(wi) + " " + wr_short(wit.data()));
      }
    }
  }
  return lines;
}

// The index of a word result in the page: "block.row.word" or "-".
struct WordIndex {
  std::vector<std::pair<const WERD_RES *, std::string>> words;
  std::vector<std::pair<const ROW_RES *, std::string>> rows;
  std::vector<std::pair<const BLOCK_RES *, std::string>> blocks;
  explicit WordIndex(PAGE_RES *p) {
    BLOCK_RES_IT bit(&p->block_res_list);
    int bi = 0;
    for (bit.mark_cycle_pt(); !bit.cycled_list(); bit.forward(), ++bi) {
      blocks.push_back(std::make_pair(bit.data(), N(bi)));
      ROW_RES_IT rit(&bit.data()->row_res_list);
      int ri = 0;
      for (rit.mark_cycle_pt(); !rit.cycled_list(); rit.forward(), ++ri) {
        rows.push_back(std::make_pair(rit.data(), N(bi) + "." + N(ri)));
        WERD_RES_IT wit(&rit.data()->word_res_list);
        int wi = 0;
        for (wit.mark_cycle_pt(); !wit.cycled_list(); wit.forward(), ++wi) {
          words.push_back(std::make_pair(wit.data(), N(bi) + "." + N(ri) + "." + N(wi)));
        }
      }
    }
  }
  std::string word(const WERD_RES *w) const {
    if (w == nullptr) {
      return "-";
    }
    for (const auto &e : words) {
      if (e.first == w) {
        return e.second;
      }
    }
    return "?";
  }
  std::string row(const ROW_RES *r) const {
    if (r == nullptr) {
      return "-";
    }
    for (const auto &e : rows) {
      if (e.first == r) {
        return e.second;
      }
    }
    return "?";
  }
  std::string block(const BLOCK_RES *b) const {
    if (b == nullptr) {
      return "-";
    }
    for (const auto &e : blocks) {
      if (e.first == b) {
        return e.second;
      }
    }
    return "?";
  }
};

std::string it_text(PAGE_RES_IT &it, PAGE_RES *p, const WordIndex &idx, WERD_CHOICE *const *prev_best) {
  std::string s = idx.block(it.prev_block()) + "|" + idx.row(it.prev_row()) + "|" + idx.word(it.prev_word()) +
                  " " + idx.block(it.block()) + "|" + idx.row(it.row()) + "|" + idx.word(it.word()) + " " +
                  idx.block(it.next_block()) + "|" + idx.row(it.next_row()) + "|" + idx.word(it.next_word());
  if (prev_best != nullptr) {
    s += " pb=" + hex64(choice_hash(*prev_best));
  }
  (void)p;
  return s;
}

// ---- unicharset and random results -----------------------------------------------------------------

struct Ctx {
  const UNICHARSET *u;
  Rng g;
  std::vector<UNICHAR_ID> special;
};

UNICHAR_ID pick_id(Ctx &c) {
  int r = c.g.ri(8);
  if (r == 0 && !c.special.empty()) {
    int i = c.g.ri(static_cast<int>(c.special.size()));
    return c.special[i];
  }
  if (r == 1) {
    return 0;
  }
  int span = static_cast<int>(c.u->size()) - 3;
  int off = c.g.ri(span);
  return 3 + off;
}

BLOB_CHOICE *random_blob_choice(Ctx &c, int col, int row) {
  UNICHAR_ID id = pick_id(c);
  int r = c.g.range(1, 2000);
  int ce = c.g.range(1, 600);
  int script = c.g.range(0, 5);
  int minx = c.g.range(0, 20);
  int maxx = c.g.range(20, 80);
  int ys = c.g.range(-8, 8);
  int cls = c.g.ri(5);
  BLOB_CHOICE *bc = new BLOB_CHOICE(id, r / 16.0f, -ce / 32.0f, script, minx / 2.0f, maxx / 2.0f, ys / 4.0f,
                                    static_cast<BlobChoiceClassifier>(cls));
  bc->set_matrix_cell(col, row);
  return bc;
}

// The comparison of BLOB_CHOICE::SortByRating for ELIST::sort.
int by_rating(const BLOB_CHOICE *a, const BLOB_CHOICE *b) {
  return a->rating() < b->rating() ? -1 : 1;
}

// Fills the ratings matrix of a word with random choice lists.
void fill_ratings(Ctx &c, WERD_RES *wr) {
  MATRIX *m = wr->ratings;
  for (int col = 0; col < m->dimension(); ++col) {
    for (int row = col; row < m->dimension() && row < col + m->bandwidth(); ++row) {
      int fill = c.g.ri(3);
      if (row == col || fill == 0) {
        int k = c.g.range(1, 4);
        BLOB_CHOICE_LIST *list = new BLOB_CHOICE_LIST;
        BLOB_CHOICE_IT it(list);
        for (int j = 0; j < k; ++j) {
          it.add_to_end(random_blob_choice(c, col, row));
        }
        list->sort(&by_rating);
        m->put(col, row, list);
      }
    }
  }
}

WERD_CHOICE *random_word_choice(Ctx &c, WERD_RES *wr) {
  MATRIX *m = wr->ratings;
  int n = m->dimension();
  WERD_CHOICE *wc = new WERD_CHOICE(c.u, n);
  int pos = 0;
  while (pos < n) {
    int maxlen = std::min(3, n - pos);
    int len = c.g.range(1, maxlen);
    BLOB_CHOICE_LIST *list = m->get(pos, pos + len - 1);
    UNICHAR_ID id;
    float rating;
    float certainty;
    int use_list = c.g.ri(4);
    if (list != nullptr && !list->empty() && use_list != 0) {
      BLOB_CHOICE_IT it(list);
      int skip = c.g.ri(list->length());
      for (int i = 0; i < skip; ++i) {
        it.forward();
      }
      id = it.data()->unichar_id();
      rating = it.data()->rating();
      certainty = it.data()->certainty();
    } else {
      id = pick_id(c);
      int rep = c.g.ri(5);
      if (rep == 0 && wc->length() > 0) {
        id = wc->unichar_id(wc->length() - 1);
      }
      int r = c.g.range(1, 2000);
      int ce = c.g.range(1, 600);
      rating = r / 16.0f;
      certainty = -ce / 32.0f;
    }
    wc->append_unichar_id_space_allocated(id, len, rating, certainty);
    pos += len;
  }
  int perm = c.g.range(0, 12);
  int af = c.g.range(0, 64);
  int da = c.g.ri(5);
  wc->set_permuter(static_cast<uint8_t>(perm));
  wc->set_adjust_factor(af / 32.0f);
  wc->set_dangerous_ambig_found_(da == 0);
  return wc;
}

// Random results for a word that has been set up: the choices logged, the best choice replaced.
void make_results(Ctx &c, WERD_RES *wr, Lines &L, const std::string &tag) {
  int ncand = c.g.range(1, 6);
  int maxc = c.g.range(1, 5);
  fill_ratings(c, wr);
  L.push_back(tag + " ratings " + hex64(matrix_hash(wr->ratings)));
  for (int i = 0; i < ncand; ++i) {
    WERD_CHOICE *wc = random_word_choice(c, wr);
    bool is_new_raw = wr->LogNewRawChoice(wc);
    WERD_CHOICE *copy = new WERD_CHOICE(*wc);
    bool kept = wr->LogNewCookedChoice(maxc, false, copy);
    L.push_back(tag + " cand " + N(i) + " " + N(is_new_raw) + " " + N(kept) + " " + hex64(choice_hash(wc)));
    delete wc;
  }
  L.push_back(tag + " logged " + wr_text(wr));
}

// ---- recognition of one word -----------------------------------------------------------------------

void rej_ops(Ctx &c, REJMAP &m, Lines &L, const std::string &tag);
bool pick_points(Rng &g, TBLOB *blob, EDGEPT **p1, EDGEPT **p2);

// The heavy scenario of one set-up word with results.
void heavy_word(Ctx &c, WERD_RES *wr, Sections &S, const std::string &tag) {
  Lines &L = S["heavy"];
  L.push_back(tag + " amb " + N(wr->IsAmbiguous()) + " " + N(wr->StatesAllValid()));
  int th = c.g.range(0, 80);
  L.push_back(tag + " altworse " + N(wr->AlternativeChoiceAdjustmentsWorseThan(th / 32.0f)));
  {
    std::vector<float> thr(wr->best_choice->length() + 1, 7.5f);
    int cs = c.g.range(1, 40);
    int mn = c.g.range(1, 100);
    int mx = c.g.range(100, 300);
    int mg = c.g.range(0, 30);
    wr->ComputeAdaptionThresholds(cs / 4.0f, mn / 8.0f, mx / 8.0f, mg / 32.0f, thr.data());
    std::string t;
    for (size_t i = 0; i < thr.size(); ++i) {
      t += (i ? "," : "") + F(thr[i]);
    }
    L.push_back(tag + " thresholds " + t);
  }
  // Copies before anything changes the choices.
  {
    WERD_RES copy(*wr);
    L.push_back(tag + " copy " + wr_text(&copy));
    WERD_RES *deep = WERD_RES::deep_copy(wr);
    L.push_back(tag + " deep " + wr_text(deep));
    WERD_RES assigned;
    assigned = *wr;
    L.push_back(tag + " assigned " + wr_text(&assigned));
    WERD_RES retry;
    retry.InitForRetryRecognition(*wr);
    L.push_back(tag + " retry " + wr_text(&retry));
    delete deep;
  }
  wr->FilterWordChoices(0);
  L.push_back(tag + " filtered " + wr_text(wr));
  {
    std::string t;
    int len = static_cast<int>(wr->best_choice->length());
    for (int i = -1; i <= len; ++i) {
      BLOB_CHOICE *bc = wr->GetBlobChoice(static_cast<unsigned>(i));
      BLOB_CHOICE_LIST *bl = (i >= 0 && i < len) ? wr->GetBlobChoices(i) : nullptr;
      t += " " + N(i) + ":" + (bc != nullptr ? blobchoice_text(bc) : std::string("null")) + ":" +
           (bl != nullptr ? N(bl->length()) : std::string("-"));
    }
    L.push_back(tag + " blobchoices" + t);
  }
  {
    std::string t;
    int n = static_cast<int>(wr->blob_widths.size());
    for (int a = 0; a < n; a += 2) {
      for (int b = a; b < n && b < a + 4; ++b) {
        t += " " + N(wr->GetBlobsWidth(a, b));
      }
      t += " g" + N(wr->GetBlobsGap(a));
    }
    t += " g" + N(wr->GetBlobsGap(static_cast<unsigned>(n + 3)));
    L.push_back(tag + " widths" + t);
  }
  {
    std::string t;
    int n = static_cast<int>(wr->seam_array.size());
    for (int a = -1; a <= n + 1; ++a) {
      for (int k = 0; k <= 3; ++k) {
        t += N(wr->PiecesAllNatural(a, k));
      }
      t += ".";
    }
    L.push_back(tag + " natural " + t);
  }
  // Replace the best choice with one of the alternatives.
  {
    int pick = c.g.ri(wr->best_choices.length());
    WERD_CHOICE_IT it(&wr->best_choices);
    for (int i = 0; i < pick; ++i) {
      it.forward();
    }
    wr->ReplaceBestChoice(it.data());
    L.push_back(tag + " replaced " + N(pick) + " " + wr_text(wr));
  }
  wr->BestChoiceToCorrectText();
  L.push_back(tag + " correct " + wr_text(wr));
  {
    std::string t;
    unsigned len = wr->best_choice->length();
    for (unsigned i = 0; i <= len; ++i) {
      for (int rtl = 0; rtl < 2; ++rtl) {
        const char *s = wr->BestUTF8(i, rtl != 0);
        t += (s != nullptr ? hexbytes(s) : std::string("null")) + ",";
      }
      const char *r = wr->RawUTF8(i);
      t += (r != nullptr ? hexbytes(r) : std::string("null")) + ":" + N(wr->SymbolDirection(i)) + " ";
    }
    t += N(wr->AnyRtlCharsInWord()) + N(wr->AnyLtrCharsInWord()) + N(wr->UnicharsInReadingOrder());
    L.push_back(tag + " utf8 " + t);
    if (wr->combination) {
      WERD_RES *c1 = WERD_RES::deep_copy(wr);
      WERD_RES *c2 = WERD_RES::deep_copy(wr);
      c1->word->set_flag(W_BOL, false);
      c2->word->set_flag(W_EOL, true);
      c1->copy_on(c2);
      L.push_back(tag + " copyon " + word_line(c1->word));
    }
  }
  rej_ops(c, wr->reject_map, L, tag + " wordrej");
  // The mergers, each on a deep copy.
  {
    WERD_RES *m1 = WERD_RES::deep_copy(wr);
    m1->fix_quotes();
    L.push_back(tag + " fix_quotes " + wr_text(m1));
    WERD_RES *m2 = WERD_RES::deep_copy(wr);
    m2->fix_hyphens();
    L.push_back(tag + " fix_hyphens " + wr_text(m2));
    WERD_RES *m3 = WERD_RES::deep_copy(wr);
    m3->merge_tess_fails();
    L.push_back(tag + " merge_tess_fails " + wr_text(m3));
    WERD_RES *m4 = WERD_RES::deep_copy(wr);
    int mode = c.g.ri(3);
    bool merged = m4->ConditionalBlobMerge(
        [&](UNICHAR_ID a, UNICHAR_ID b) -> UNICHAR_ID {
          if (mode == 0) {
            return a == b ? a : INVALID_UNICHAR_ID;
          }
          if (mode == 1) {
            return (a + b) % 3 == 0 ? (a + b) / 2 : INVALID_UNICHAR_ID;
          }
          return a < b ? b : INVALID_UNICHAR_ID;
        },
        mode == 2 ? std::function<bool(const TBOX &, const TBOX &)>()
                  : std::function<bool(const TBOX &, const TBOX &)>(
                        [&](const TBOX &a, const TBOX &b) { return a.right() + 3 >= b.left(); }));
    L.push_back(tag + " cond " + N(mode) + " " + N(merged) + " " + wr_text(m4));
    WERD_RES *m5 = WERD_RES::deep_copy(wr);
    if (m5->best_choice->length() >= 2) {
      int at = c.g.ri(static_cast<int>(m5->best_choice->length()) - 1);
      m5->MergeAdjacentBlobs(static_cast<unsigned>(at));
      L.push_back(tag + " merge " + N(at) + " " + wr_text(m5));
    }
    WERD_RES *m6 = WERD_RES::deep_copy(wr);
    m6->CloneChoppedToRebuild();
    L.push_back(tag + " clone " + wr_text(m6));
    int sp = c.g.ri(4);
    m6->SetAllScriptPositions(static_cast<ScriptPos>(sp));
    L.push_back(tag + " allscript " + N(sp) + " " + wr_text(m6));
    WERD_RES *m7 = WERD_RES::deep_copy(wr);
    m7->ClearResults();
    L.push_back(tag + " clearresults " + wr_text(m7));
    WERD_RES *m8 = WERD_RES::deep_copy(wr);
    m8->ClearWordChoices();
    m8->ClearRatings();
    L.push_back(tag + " clearchoices " + wr_text(m8));
    // Consume the results of a copy into a word set up the same way.
    WERD_RES *m9 = WERD_RES::deep_copy(wr);
    WERD_RES *target = new WERD_RES(wr->word);
    target->CopySimpleFields(*wr);
    target->ConsumeWordResults(m9);
    L.push_back(tag + " consume " + wr_text(target) + " | " + wr_text(m9));
    delete m1;
    delete m2;
    delete m3;
    delete m4;
    delete m5;
    delete m6;
    delete m7;
    delete m8;
    delete m9;
    delete target;
  }
  // InsertSeam on the word itself: first a seam without splits, then one with a real split.
  {
    int n = static_cast<int>(wr->chopped_word->NumBlobs());
    int at = c.g.ri(n);
    int lx = c.g.range(0, 100);
    int ly = c.g.range(0, 100);
    TPOINT loc(static_cast<TDimension>(lx), static_cast<TDimension>(ly));
    int pr = c.g.range(0, 50);
    wr->InsertSeam(at, new SEAM(pr / 8.0f, loc));
    L.push_back(tag + " insertseam " + N(at) + " " + wr_text(wr));
    int n2 = static_cast<int>(wr->chopped_word->NumBlobs());
    int at2 = c.g.ri(n2);
    EDGEPT *p1 = nullptr;
    EDGEPT *p2 = nullptr;
    if (pick_points(c.g, wr->chopped_word->blobs[at2], &p1, &p2)) {
      int pr2 = c.g.range(0, 50);
      wr->InsertSeam(at2, new SEAM(pr2 / 8.0f, loc, SPLIT(p1, p2)));
      L.push_back(tag + " insertseam2 " + N(at2) + " " + wr_text(wr));
    }
  }
}

// ---- REJ and REJMAP ---------------------------------------------------------------------------------

void rej_ops(Ctx &c, REJMAP &m, Lines &L, const std::string &tag) {
  L.push_back(tag + " " + rejmap_text(m));
  if (m.length() == 0) {
    return;
  }
  for (int i = 0; i < 6; ++i) {
    unsigned pos = static_cast<unsigned>(c.g.ri(static_cast<int>(m.length())));
    int op = c.g.ri(28);
    REJ &r = m[pos];
    switch (op) {
      case 0: r.setrej_tess_failure(); break;
      case 1: r.setrej_small_xht(); break;
      case 2: r.setrej_edge_char(); break;
      case 3: r.setrej_1Il_conflict(); break;
      case 4: r.setrej_postNN_1Il(); break;
      case 5: r.setrej_rej_cblob(); break;
      case 6: r.setrej_mm_reject(); break;
      case 7: r.setrej_bad_repetition(); break;
      case 8: r.setrej_poor_match(); break;
      case 9: r.setrej_not_tess_accepted(); break;
      case 10: r.setrej_contains_blanks(); break;
      case 11: r.setrej_bad_permuter(); break;
      case 12: r.setrej_hyphen(); break;
      case 13: r.setrej_dubious(); break;
      case 14: r.setrej_no_alphanums(); break;
      case 15: r.setrej_mostly_rej(); break;
      case 16: r.setrej_xht_fixup(); break;
      case 17: r.setrej_bad_quality(); break;
      case 18: r.setrej_doc_rej(); break;
      case 19: r.setrej_block_rej(); break;
      case 20: r.setrej_row_rej(); break;
      case 21: r.setrej_unlv_rej(); break;
      case 22: r.setrej_hyphen_accept(); break;
      case 23: r.setrej_nn_accept(); break;
      case 24: r.setrej_mm_accept(); break;
      case 25: r.setrej_quality_accept(); break;
      case 26: r.setrej_minimal_rej_accept(); break;
      default: break;
    }
    L.push_back(tag + " set " + N(op) + "@" + N(pos) + " " + rejmap_text(m));
  }
  int wop = c.g.ri(12);
  switch (wop) {
    case 0: m.rej_word_small_xht(); break;
    case 1: m.rej_word_tess_failure(); break;
    case 2: m.rej_word_not_tess_accepted(); break;
    case 3: m.rej_word_contains_blanks(); break;
    case 4: m.rej_word_bad_permuter(); break;
    case 5: m.rej_word_xht_fixup(); break;
    case 6: m.rej_word_no_alphanums(); break;
    case 7: m.rej_word_mostly_rej(); break;
    case 8: m.rej_word_bad_quality(); break;
    case 9: m.rej_word_doc_rej(); break;
    case 10: m.rej_word_block_rej(); break;
    default: m.rej_word_row_rej(); break;
  }
  L.push_back(tag + " word " + N(wop) + " " + rejmap_text(m));
  REJMAP copy(m);
  L.push_back(tag + " copy " + rejmap_text(copy));
  unsigned rp = static_cast<unsigned>(c.g.ri(static_cast<int>(copy.length())));
  copy.remove_pos(rp);
  L.push_back(tag + " remove " + N(rp) + " " + rejmap_text(copy));
}

// ---- seams ------------------------------------------------------------------------------------------

// Two edge points of a blob that are far enough apart on one outline.
bool pick_points(Rng &g, TBLOB *blob, EDGEPT **p1, EDGEPT **p2) {
  for (TESSLINE *o = blob->outlines; o != nullptr; o = o->next) {
    int n = 0;
    EDGEPT *p = o->loop;
    do {
      ++n;
      p = p->next;
    } while (p != o->loop && n < 1000);
    if (n >= 8 && n < 1000) {
      int a = g.ri(n);
      int gap = g.range(3, n - 3);
      EDGEPT *q = o->loop;
      for (int i = 0; i < a; ++i) {
        q = q->next;
      }
      EDGEPT *r = q;
      for (int i = 0; i < gap; ++i) {
        r = r->next;
      }
      *p1 = q;
      *p2 = r;
      return true;
    }
  }
  return false;
}

void seam_scenarios(Ctx &c, TWERD *src, Lines &L, const std::string &tag) {
  TWERD *w = new TWERD(*src);
  int nb = static_cast<int>(w->NumBlobs());
  L.push_back(tag + " start " + hex64(twerd_hash(w)));
  std::vector<SEAM *> seams;
  start_seam_list(w, &seams);
  {
    std::string t;
    for (SEAM *s : seams) {
      t += ";" + seam_text(s);
    }
    L.push_back(tag + " startseams " + N(seams.size()) + t);
  }
  // Pieces: join and break the whole word, then a random range.
  if (nb >= 2) {
    SEAM::JoinPieces(seams, w->blobs, 0, nb - 1);
    L.push_back(tag + " joined " + hex64(tblob_hash(w->blobs[0])));
    SEAM::BreakPieces(seams, w->blobs, 0, nb - 1);
    L.push_back(tag + " broken " + hex64(twerd_hash(w)));
  }
  for (int bi = 0; bi < nb && bi < 4; ++bi) {
    TBLOB *blob = new TBLOB(*w->blobs[bi]);
    EDGEPT *p1 = nullptr;
    EDGEPT *p2 = nullptr;
    if (!pick_points(c.g, blob, &p1, &p2)) {
      L.push_back(tag + " nopoints " + N(bi));
      continue;
    }
    std::string t = tag + " b" + N(bi);
    SPLIT sp(p1, p2);
    L.push_back(t + " split " + box_text(sp.bounding_box()) + " " + box_text(sp.Box12()) + " " +
                box_text(sp.Box21()) + " " + N(sp.UsesPoint(p1)) + N(sp.UsesPoint(p1->next)) + " " +
                N(sp.ContainedByBlob(*blob)) + " " + N(sp.ContainedByOutline(*blob->outlines)));
    int minp = c.g.range(1, 6);
    int mina = c.g.range(0, 200);
    L.push_back(t + " health " + N(sp.IsLittleChunk(minp, mina)) + " " + N(sp.IsHealthy(*blob, minp, mina)));
    {
      int xmin = c.g.range(-10, 20);
      int xmax = c.g.range(30, 120);
      int ok = c.g.range(0, 20);
      int cmw = c.g.range(0, 30);
      int ck = c.g.range(0, 16);
      int wk = c.g.range(0, 16);
      L.push_back(t + " priority " + F(sp.FullPriority(xmin, xmax, ok / 4.0, cmw, ck / 4.0, wk / 4.0)));
    }
    // Hide and Reveal.
    sp.Hide();
    L.push_back(t + " hidden " + hex64(tblob_hash(blob)));
    sp.Reveal();
    L.push_back(t + " revealed " + hex64(tblob_hash(blob)));
    // SplitOutline and UnsplitOutlines on a copy.
    {
      TBLOB *copy = new TBLOB(*blob);
      EDGEPT *c1 = nullptr;
      EDGEPT *c2 = nullptr;
      // The same points in the copy: walk the first outline with the same offsets.
      TESSLINE *o = blob->outlines;
      TESSLINE *co = copy->outlines;
      int idx1 = -1;
      int idx2 = -1;
      {
        int k = 0;
        EDGEPT *q = o->loop;
        do {
          if (q == p1) {
            idx1 = k;
          }
          if (q == p2) {
            idx2 = k;
          }
          ++k;
          q = q->next;
        } while (q != o->loop);
      }
      if (idx1 >= 0 && idx2 >= 0) {
        c1 = co->loop;
        for (int i = 0; i < idx1; ++i) {
          c1 = c1->next;
        }
        c2 = co->loop;
        for (int i = 0; i < idx2; ++i) {
          c2 = c2->next;
        }
        SPLIT csp(c1, c2);
        csp.SplitOutlineList(copy->outlines);
        copy->ComputeBoundingBoxes();
        L.push_back(t + " splitlist " + hex64(tblob_hash(copy)) + " " + N(copy->NumOutlines()));
        csp.UnsplitOutlineList(copy);
        copy->ComputeBoundingBoxes();
        L.push_back(t + " unsplitlist " + hex64(tblob_hash(copy)) + " " + N(copy->NumOutlines()));
        copy->EliminateDuplicateOutlines();
        L.push_back(t + " dedup " + hex64(tblob_hash(copy)) + " " + N(copy->NumOutlines()));
        // make_edgept and remove_edgept next to the first point.
        EDGEPT *mid = make_edgept(static_cast<TDimension>(c1->pos.x + 1), static_cast<TDimension>(c1->pos.y + 1), c1->next, c1);
        L.push_back(t + " makeedgept " + hex64(tblob_hash(copy)));
        remove_edgept(mid);
        L.push_back(t + " removeedgept " + hex64(tblob_hash(copy)));
      }
    }
    // Seams with one, two and three splits.
    {
      TPOINT loc(static_cast<TDimension>((p1->pos.x + p2->pos.x) / 2), static_cast<TDimension>((p1->pos.y + p2->pos.y) / 2));
      int pr = c.g.range(0, 40);
      SEAM seam(pr / 4.0f, loc, sp);
      L.push_back(t + " seam " + seam_text(&seam) + " " + box_text(seam.bounding_box()) + " " +
                  N(seam.HasAnySplits()) + N(seam.ContainedByBlob(*blob)) + N(seam.UsesPoint(p1)) +
                  N(seam.SharesPosition(seam)) + N(seam.OverlappingSplits(seam)));
      int minp2 = c.g.range(1, 6);
      int mina2 = c.g.range(0, 200);
      L.push_back(t + " seamhealth " + N(seam.IsHealthy(*blob, minp2, mina2)));
      {
        int xmin = c.g.range(-10, 20);
        int xmax = c.g.range(30, 120);
        int ok = c.g.range(0, 20);
        int cmw = c.g.range(0, 30);
        int ck = c.g.range(0, 16);
        int wk = c.g.range(0, 16);
        L.push_back(t + " seampriority " + F(seam.FullPriority(xmin, xmax, ok / 4.0, cmw, ck / 4.0, wk / 4.0)));
      }
      // A second and a third seam made from other outlines or the same points, combined.
      SEAM other(1.5f, TPOINT(static_cast<TDimension>(loc.x + 1), loc.y), SPLIT(p2, p1));
      int maxd = c.g.range(0, 6);
      int maxp = c.g.range(0, 100);
      bool can = seam.CombineableWith(other, maxd, maxp / 4.0f);
      L.push_back(t + " combineable " + N(can) + " " + N(seam.OverlappingSplits(other)) + N(seam.SharesPosition(other)));
      SEAM combined(seam);
      combined.CombineWith(other);
      L.push_back(t + " combined " + seam_text(&combined));
      {
        int xmin = c.g.range(-10, 20);
        int xmax = c.g.range(30, 120);
        int ok = c.g.range(0, 20);
        L.push_back(t + " combinedpriority " + F(combined.FullPriority(xmin, xmax, ok / 4.0, 10, 1.5, 0.5)) + " " +
                    hex64(tblob_hash(blob)));
      }
      SEAM nosplit(0.5f, loc);
      combined.CombineWith(nosplit);
      L.push_back(t + " combined2 " + seam_text(&combined) + " " + N(combined.CombineableWith(nosplit, 100, 1000.0f)));
      // FindBlobWidth and PrepareToInsertSeam with the word's seams.
      std::vector<SEAM *> with = seams;
      SEAM *ins = new SEAM(seam);
      int at = c.g.ri(nb);
      bool prep = ins->PrepareToInsertSeam(seams, w->blobs, at, true);
      L.push_back(t + " prepare " + N(at) + " " + N(prep) + " " + seam_text(ins));
      bool prep2 = ins->PrepareToInsertSeam(seams, w->blobs, at, false);
      bool fbw = ins->FindBlobWidth(w->blobs, bi, true);
      L.push_back(t + " findwidth " + N(prep2) + " " + N(fbw) + " " + seam_text(ins));
      with.insert(with.begin() + at, ins);
      std::string wt;
      for (SEAM *s : with) {
        wt += ";" + seam_text(s);
      }
      L.push_back(t + " withseams" + wt);
      ins->Finalize();
      L.push_back(t + " finalized " + hex64(tblob_hash(blob)) + " " + N(p1->IsChopPt()) + N(p2->IsChopPt()));
      // Hide and Reveal through the seam, ApplySeam and UndoSeam on copies.
      seam.Hide();
      L.push_back(t + " seamhidden " + hex64(tblob_hash(blob)));
      seam.Reveal();
      L.push_back(t + " seamrevealed " + hex64(tblob_hash(blob)));
      int italic = c.g.ri(2);
      TBLOB *ab = new TBLOB(*blob);
      // Points of the copy at the same positions as p1 and p2.
      {
        TESSLINE *o = blob->outlines;
        TESSLINE *co = ab->outlines;
        int idx1 = -1;
        int idx2 = -1;
        int k = 0;
        EDGEPT *q = o->loop;
        do {
          if (q == p1) {
            idx1 = k;
          }
          if (q == p2) {
            idx2 = k;
          }
          ++k;
          q = q->next;
        } while (q != o->loop);
        if (idx1 >= 0 && idx2 >= 0) {
          EDGEPT *c1 = co->loop;
          for (int i = 0; i < idx1; ++i) {
            c1 = c1->next;
          }
          EDGEPT *c2 = co->loop;
          for (int i = 0; i < idx2; ++i) {
            c2 = c2->next;
          }
          SEAM aseam(seam.priority(), loc, SPLIT(c1, c2));
          TBLOB *other_blob = new TBLOB;
          aseam.ApplySeam(italic != 0, ab, other_blob);
          L.push_back(t + " applied " + N(italic) + " " + hex64(tblob_hash(ab)) + " " + hex64(tblob_hash(other_blob)));
          aseam.UndoSeam(ab, other_blob);
          L.push_back(t + " undone " + hex64(tblob_hash(ab)));
        }
      }
    }
  }
  // JoinPieces and BreakPieces for a random range with the no-split seams.
  if (nb >= 3) {
    int first = c.g.ri(nb - 1);
    int last = c.g.range(first + 1, nb - 1);
    SEAM::JoinPieces(seams, w->blobs, first, last);
    L.push_back(tag + " rangejoin " + N(first) + " " + N(last) + " " + hex64(tblob_hash(w->blobs[first])));
    SEAM::BreakPieces(seams, w->blobs, first, last);
    L.push_back(tag + " rangebreak " + hex64(twerd_hash(w)));
  }
}


// ---- page walks and edits -----------------------------------------------------------------------------

PAGE_RES_IT at(PAGE_RES *p, int k) {
  PAGE_RES_IT it(p);
  for (int i = 0; i < k && it.word() != nullptr; ++i) {
    it.forward();
  }
  return it;
}

int count_words(PAGE_RES *p) {
  int n = 0;
  PAGE_RES_IT it(p);
  while (it.word() != nullptr) {
    ++n;
    it.forward();
  }
  return n;
}

// Walks the page with one of the forward functions, one line per step.
Lines walk(PAGE_RES *p, WERD_CHOICE **prev, int mode) {
  Lines lines;
  PAGE_RES_IT it(p);
  if (mode == 1 || mode == 2 || mode == 3) {
    it.restart_page_with_empties();
  }
  for (int step = 0; step < 3000; ++step) {
    WordIndex idx(p);
    lines.push_back(N(step) + " " + it_text(it, p, idx, prev));
    if (mode == 0) {
      if (it.word() == nullptr) {
        break;
      }
      it.forward();
    } else {
      if (it.block() == nullptr) {
        break;
      }
      if (mode == 1) {
        it.forward_with_empties();
      } else if (mode == 2) {
        it.forward_paragraph();
      } else {
        it.forward_block();
      }
    }
  }
  return lines;
}

WERD *make_fake_word(const std::vector<TBOX> &boxes) {
  C_BLOB_LIST blobs;
  C_BLOB_IT it(&blobs);
  for (const TBOX &b : boxes) {
    it.add_after_then_move(C_BLOB::FakeBlob(b));
  }
  return new WERD(&blobs, 1, nullptr);
}

WERD_RES *lstm_word(const std::vector<TBOX> &boxes, const UNICHARSET &u) {
  WERD_RES *r = new WERD_RES(make_fake_word(boxes));
  r->combination = true;
  r->SetupFake(u);
  return r;
}

WERD_RES *whole_word(const WERD_RES &input, const UNICHARSET &u) {
  WERD_RES *r = new WERD_RES;
  r->InitForRetryRecognition(input);
  r->SetupFake(u);
  return r;
}

// True if MakeCurrentWordFuzzy can run without failing an assertion.
bool can_fuzzy(PAGE_RES_IT &it) {
  WERD_RES *wr = it.word();
  WERD *rw = wr->word;
  if (rw->flag(W_FUZZY_SP) || rw->flag(W_FUZZY_NON)) {
    return true;
  }
  if (!wr->combination) {
    return true;
  }
  WERD_RES_IT wit(&it.row()->word_res_list);
  for (wit.mark_cycle_pt(); !wit.cycled_list() && wit.data() != wr; wit.forward()) {
  }
  wit.forward();
  WERD_RES *next = wit.data();
  if (!next->part_of_combo) {
    return false;
  }
  return !(next->word->flag(W_FUZZY_SP) || next->word->flag(W_FUZZY_NON));
}

void edits(Ctx &c, PAGE_RES *res, WERD_CHOICE **prev, Sections &S) {
  const UNICHARSET &u = *c.u;
  Lines &L = S["edits"];
  for (int round = 0; round < 14; ++round) {
    int n = count_words(res);
    if (n == 0) {
      break;
    }
    int k = c.g.ri(n);
    PAGE_RES_IT it = at(res, k);
    WERD_RES *cur = it.word();
    bool has_blobs = !cur->word->cblob_list()->empty();
    int op = c.g.ri(7);
    std::string desc = "r" + N(round) + " k" + N(k) + " op" + N(op);
    if (op == 0 && has_blobs) {
      TBOX wb = cur->word->bounding_box();
      int dx = c.g.range(0, 3);
      int l = wb.left() + dx;
      int r = wb.right() + dx + 1;
      std::vector<TBOX> boxes;
      boxes.push_back(TBOX(static_cast<TDimension>(l), wb.bottom(), static_cast<TDimension>(r), wb.top()));
      WERD *nw = make_fake_word(boxes);
      WERD_RES *nr = it.InsertSimpleCloneWord(*cur, nw);
      nr->SetupFake(u);
      desc += " insert";
    } else if ((op == 1 || op == 2) && has_blobs) {
      int count = c.g.range(1, 3);
      int whole = c.g.ri(3);
      PointerVector<WERD_RES> words;
      TBOX wb = cur->word->bounding_box();
      int width = wb.width();
      if (whole == 0) {
        words.push_back(whole_word(*cur, u));
      }
      for (int j = 0; j < count; ++j) {
        int x0 = wb.left() + width * j / count;
        int x1 = wb.left() + width * (j + 1) / count;
        int m = c.g.range(1, 3);
        std::vector<TBOX> boxes;
        for (int b = 0; b < m; ++b) {
          int l = x0 + (x1 - x0) * b / m;
          int r = x0 + (x1 - x0) * (b + 1) / m;
          if (r <= l) {
            r = l + 1;
          }
          boxes.push_back(TBOX(static_cast<TDimension>(l), wb.bottom(), static_cast<TDimension>(r), wb.top()));
        }
        words.push_back(lstm_word(boxes, u));
      }
      it.ReplaceCurrentWord(&words);
      desc += " replace" + N(count) + "/" + N(whole);
    } else if (op == 3) {
      it.DeleteCurrentWord();
      desc += " delete";
    } else if (op == 4) {
      if (can_fuzzy(it)) {
        it.MakeCurrentWordFuzzy();
        desc += " fuzzy";
      }
    } else if (op == 5) {
      int len = c.g.range(0, 5);
      cur->reject_map.initialise(static_cast<unsigned>(len));
      rej_ops(c, cur->reject_map, S["edits_rej"], desc);
      it.rej_stat_word();
      desc += " rejstat";
    } else if (op == 6) {
      PointerVector<WERD_RES> none;
      it.ReplaceCurrentWord(&none);
      desc += " replace0";
    }
    WordIndex idx(res);
    L.push_back(desc + " | " + it_text(it, res, idx, prev) + " | " + hex64(hash_lines(page_lines(res))));
  }
  S["edits_final"] = page_lines(res);
}

// ---- recognition of a page ---------------------------------------------------------------------------

void recognize_page(Ctx &c, PAGE_RES *res, Sections &S) {
  PAGE_RES_IT it(res);
  int count = 0;
  int heavy = 0;
  for (WERD_RES *w = it.word(); w != nullptr && count < kMaxSetupWords; w = it.forward()) {
    ROW *row = it.row()->row;
    BLOCK *block = it.block()->block;
    int nm = c.g.ri(4);
    int norm_mode = nm == 0 ? 0 : 1;
    int ub = c.g.ri(4);
    int grow = c.g.range(0, 10);
    TBOX wb = w->word->bounding_box();
    TBOX nb = wb;
    nb.pad(grow, grow / 2);
    int nu = c.g.ri(5);
    int bd = c.g.ri(3);
    int dt = c.g.ri(2);
    bool ok = w->SetupForRecognition(*c.u, nullptr, Image(), norm_mode, ub == 0 ? &nb : nullptr, nu == 0,
                                     bd == 0, dt == 0, row, block);
    std::string tag = "w" + N(count);
    S["setup"].push_back(tag + " " + N(norm_mode) + " " + N(ok) + " " + wr_text(w));
    if (ok && w->chopped_word->NumBlobs() > 0) {
      make_results(c, w, S["recog"], tag);
      if (heavy < kMaxHeavyWords) {
        seam_scenarios(c, w->chopped_word, S["seams"], tag);
        heavy_word(c, w, S, tag);
        ++heavy;
      } else {
        int pick = c.g.ri(w->best_choices.length());
        WERD_CHOICE_IT cit(&w->best_choices);
        for (int i = 0; i < pick; ++i) {
          cit.forward();
        }
        w->ReplaceBestChoice(cit.data());
        w->BestChoiceToCorrectText();
        S["replace"].push_back(tag + " " + N(pick) + " " + wr_text(w));
      }
    }
    ++count;
  }
}

// ---- images --------------------------------------------------------------------------------------------

void run_image(std::ostream &out, const std::string &key, const std::string &lang, const UNICHARSET &u,
               Pix *bin, uint64_t seed) {
  int w = pixGetWidth(bin);
  int h = pixGetHeight(bin);
  PDBLK blk(0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
  C_OUTLINE_LIST base;
  C_OUTLINE_IT oit(&base);
  Image img(bin);
  block_edges(img, &blk, &oit);
  int n = base.length();
  out << "I " << key << ' ' << lang << ' ' << w << ' ' << h << ' ' << n << '\n';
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
  Ctx c;
  c.u = &u;
  c.g = Rng{seed * UINT64_C(0xD1B54A32D192ED03) + UINT64_C(0x1234)};
  c.g.next();
  c.g.next();
  static const char *special_chars[] = {"\"", "'", "`", "-", "~", "\xe2\x80\x98", "\xe2\x80\x99"};
  for (const char *sc : special_chars) {
    if (u.contains_unichar(sc)) {
      c.special.push_back(u.unichar_to_id(sc));
    }
  }
  Sections S;
  // Two identical structures, one for each merge mode.
  Rng gm = g;
  Page *page_m = build_page(&good, gm);
  Rng gn = g;
  Page *page_n = build_page(&good, gn);
  g = gm;
  WERD_CHOICE *prev_m = nullptr;
  WERD_CHOICE *prev_n = nullptr;
  PAGE_RES *res_m = new PAGE_RES(true, &page_m->blocks, &prev_m);
  PAGE_RES *res_n = new PAGE_RES(false, &page_n->blocks, &prev_n);
  S["page_merge"] = page_lines(res_m);
  S["page_nomerge"] = page_lines(res_n);
  for (int mode = 0; mode < 4; ++mode) {
    S["walk" + N(mode)] = walk(res_m, &prev_m, mode);
  }
  S["walk_nomerge"] = walk(res_n, &prev_n, 0);
  {
    // restart_row, start_block, cmp from several positions.
    Lines &L = S["positions"];
    int words = count_words(res_m);
    for (int i = 0; i < 6 && words > 0; ++i) {
      int k = g.ri(words);
      PAGE_RES_IT it = at(res_m, k);
      WordIndex idx(res_m);
      std::string before = it_text(it, res_m, idx, &prev_m);
      WERD_RES *r = it.restart_row();
      std::string after_row = it_text(it, res_m, idx, &prev_m) + " " + idx.word(r);
      PAGE_RES_IT it2 = at(res_m, k);
      WERD_RES *b1 = it2.start_block(true);
      std::string after_block = it_text(it2, res_m, idx, &prev_m) + " " + idx.word(b1);
      PAGE_RES_IT it3 = at(res_m, k);
      WERD_RES *b2 = it3.start_block(false);
      std::string after_block2 = it_text(it3, res_m, idx, &prev_m) + " " + idx.word(b2);
      int k2 = g.ri(words);
      PAGE_RES_IT other = at(res_m, k2);
      PAGE_RES_IT start = at(res_m, k);
      L.push_back(N(k) + "/" + N(k2) + " " + before + " | " + after_row + " | " + after_block + " | " +
                  after_block2 + " | cmp " + N(start.cmp(other)) + N(other.cmp(start)) + N(start.cmp(start)) +
                  " eq " + N(start == other) + N(start != other) + N(start == start));
    }
    PAGE_RES_IT end(res_m);
    while (end.word() != nullptr) {
      end.forward();
    }
    PAGE_RES_IT first(res_m);
    L.push_back("end " + N(first.cmp(end)) + N(end.cmp(first)) + N(end.cmp(end)));
  }
  // Recognition.
  recognize_page(c, res_m, S);
  S["recognized_page"] = page_lines(res_m);
  S["walk_recognized"] = walk(res_m, &prev_m, 0);
  edits(c, res_m, &prev_m, S);
  S["walk_edited"] = walk(res_m, &prev_m, 1);
  S.write(out);
  out << "ENDIMAGE\n";
}

// ---- standalone: REJ and REJMAP ------------------------------------------------------------------------

void set_flag_by_number(REJ &r, int f) {
  switch (f) {
    case 0: r.setrej_tess_failure(); break;
    case 1: r.setrej_small_xht(); break;
    case 2: r.setrej_edge_char(); break;
    case 3: r.setrej_1Il_conflict(); break;
    case 4: r.setrej_postNN_1Il(); break;
    case 5: r.setrej_rej_cblob(); break;
    case 6: r.setrej_mm_reject(); break;
    case 7: r.setrej_bad_repetition(); break;
    case 8: r.setrej_poor_match(); break;
    case 9: r.setrej_not_tess_accepted(); break;
    case 10: r.setrej_contains_blanks(); break;
    case 11: r.setrej_bad_permuter(); break;
    case 12: r.setrej_hyphen(); break;
    case 13: r.setrej_dubious(); break;
    case 14: r.setrej_no_alphanums(); break;
    case 15: r.setrej_mostly_rej(); break;
    case 16: r.setrej_xht_fixup(); break;
    case 17: r.setrej_bad_quality(); break;
    case 18: r.setrej_doc_rej(); break;
    case 19: r.setrej_block_rej(); break;
    case 20: r.setrej_row_rej(); break;
    case 21: r.setrej_unlv_rej(); break;
    case 22: r.setrej_hyphen_accept(); break;
    case 23: r.setrej_nn_accept(); break;
    case 24: r.setrej_mm_accept(); break;
    case 25: r.setrej_quality_accept(); break;
    default: r.setrej_minimal_rej_accept(); break;
  }
}

void run_rej(std::ostream &out) {
  Ctx c;
  c.u = nullptr;
  Sections S;
  Lines &L = S["rej"];
  for (int scenario = 0; scenario < 60; ++scenario) {
    c.g = Rng{static_cast<uint64_t>(scenario + 1) * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x77)};
    c.g.next();
    c.g.next();
    int len = c.g.range(0, 12);
    REJMAP m;
    m.initialise(static_cast<unsigned>(len));
    rej_ops(c, m, L, "s" + N(scenario));
    REJMAP assigned;
    assigned = m;
    L.push_back("s" + N(scenario) + " assigned " + rejmap_text(assigned));
    assigned.initialise(2);
    L.push_back("s" + N(scenario) + " reinit " + rejmap_text(assigned) + " " + rejmap_text(m));
  }
  // Every single flag, and every flag followed by every accept flag.
  {
    Lines &F2 = S["rej_flags"];
    for (int f = 0; f < 27; ++f) {
      REJMAP m;
      m.initialise(1);
      set_flag_by_number(m[0], f);
      F2.push_back(N(f) + " " + rejmap_text(m));
      for (int f2 = 0; f2 < 27; ++f2) {
        REJMAP m2;
        m2.initialise(1);
        set_flag_by_number(m2[0], f);
        set_flag_by_number(m2[0], f2);
        F2.push_back(N(f) + "+" + N(f2) + " " + rejmap_text(m2));
      }
    }
  }
  out << "I rej - - 0 0 0\n";
  S.write(out);
  out << "ENDIMAGE\n";
}

// ---- standalone: BoxWord ---------------------------------------------------------------------------------

TBLOB *rect_blob(const TBOX &b) {
  EDGEPT *pts[4];
  for (int i = 0; i < 4; ++i) {
    pts[i] = new EDGEPT;
  }
  pts[0]->pos = TPOINT(b.left(), b.bottom());
  pts[1]->pos = TPOINT(b.left(), b.top());
  pts[2]->pos = TPOINT(b.right(), b.top());
  pts[3]->pos = TPOINT(b.right(), b.bottom());
  for (int i = 0; i < 4; ++i) {
    pts[i]->next = pts[(i + 1) % 4];
    pts[i]->prev = pts[(i + 3) % 4];
  }
  TBLOB *blob = new TBLOB;
  blob->outlines = TESSLINE::BuildFromOutlineList(pts[0]);
  return blob;
}

TBOX random_box(Rng &g, int lo, int hi) {
  int x = g.range(lo, hi);
  int y = g.range(lo, hi);
  int w = g.range(1, 30);
  int hh = g.range(1, 30);
  return TBOX(static_cast<TDimension>(x), static_cast<TDimension>(y), static_cast<TDimension>(x + w),
              static_cast<TDimension>(y + hh));
}

void run_boxword(std::ostream &out) {
  Sections S;
  Lines &L = S["boxword"];
  for (int scenario = 0; scenario < 50; ++scenario) {
    Rng g{static_cast<uint64_t>(scenario + 1) * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x99)};
    g.next();
    g.next();
    std::string tag = "s" + N(scenario);
    BoxWord bw;
    int n = g.range(0, 8);
    for (int i = 0; i < n; ++i) {
      int at_index = g.ri(i + 3);
      TBOX b = random_box(g, -20, 100);
      bw.InsertBox(static_cast<unsigned>(at_index), b);
    }
    L.push_back(tag + " built " + boxword_text(&bw));
    if (bw.length() > 0) {
      int idx = g.ri(static_cast<int>(bw.length()));
      TBOX b = random_box(g, 0, 50);
      bw.ChangeBox(static_cast<unsigned>(idx), b);
      L.push_back(tag + " change " + N(idx) + " " + boxword_text(&bw));
    }
    {
      BoxWord copy(bw);
      BoxWord assigned;
      assigned = bw;
      int s = g.range(0, 10);
      int e = g.range(0, 10);
      copy.MergeBoxes(static_cast<unsigned>(s), static_cast<unsigned>(e));
      L.push_back(tag + " merge " + N(s) + " " + N(e) + " " + boxword_text(&copy) + " | " + boxword_text(&assigned));
    }
    if (bw.length() > 0) {
      int idx = g.ri(static_cast<int>(bw.length()));
      BoxWord copy(bw);
      copy.DeleteBox(static_cast<unsigned>(idx));
      L.push_back(tag + " delete " + N(idx) + " " + boxword_text(&copy));
      copy.DeleteAllBoxes();
      L.push_back(tag + " deleteall " + boxword_text(&copy));
    }
    // A TWERD of rectangles (normalized) for ProcessMatchedBlobs and CopyFromNormalized.
    {
      TWERD tw;
      for (unsigned i = 0; i < bw.length(); ++i) {
        int same = g.ri(2);
        TBOX rb = random_box(g, 0, 40);
        TBOX b = same == 0 ? bw.BlobBox(i) : rb;
        tw.blobs.push_back(rect_blob(b));
      }
      std::string t;
      bw.ProcessMatchedBlobs(tw, [&](int i) { t += N(i) + ","; });
      L.push_back(tag + " matched " + t);
      TWERD norm(tw);
      int xo = g.range(0, 30);
      int yo = g.range(0, 30);
      int sc = g.range(1, 8);
      for (TBLOB *b : norm.blobs) {
        b->Normalize(nullptr, nullptr, nullptr, static_cast<float>(xo), static_cast<float>(yo), sc / 2.0f,
                     sc / 2.0f, 5.0f, 64.0f, false, Image());
      }
      BoxWord *from = BoxWord::CopyFromNormalized(&norm);
      L.push_back(tag + " fromnormalized " + boxword_text(from));
      // ClipToOriginalWord with a word of fake blobs.
      C_BLOB_LIST blobs;
      C_BLOB_IT bit(&blobs);
      int nb = g.range(0, 6);
      for (int i = 0; i < nb; ++i) {
        TBOX b = random_box(g, -10, 90);
        bit.add_after_then_move(C_BLOB::FakeBlob(b));
      }
      WERD word(&blobs, 1, nullptr);
      BLOCK block("b", true, 1, 5, 0, 0, 100, 100);
      int rot = g.ri(4);
      int use_block = g.ri(3);
      static const float rots[4][2] = {{1.0f, 0.0f}, {0.0f, 1.0f}, {-1.0f, 0.0f}, {0.0f, -1.0f}};
      block.set_re_rotation(FCOORD(rots[rot][0], rots[rot][1]));
      from->ClipToOriginalWord(use_block == 0 ? nullptr : &block, &word);
      L.push_back(tag + " clip " + N(rot) + " " + N(use_block) + " " + boxword_text(from));
    }
  }
  out << "I boxword - - 0 0 0\n";
  S.write(out);
  out << "ENDIMAGE\n";
}

// ---- standalone: BlamerBundle ----------------------------------------------------------------------------

std::string blamer_text(const BlamerBundle &b) {
  std::string s = std::string(b.IncorrectReason()) + " tc=" + N(b.truth_has_char_boxes_) +
                  N(b.segsearch_is_looking_for_blame_) + N(b.best_choice_is_dict_and_top_choice_) +
                  " tol=" + N(b.norm_box_tolerance_);
  s += " tw=" + boxword_text(&b.truth_word_) + " nw=" + boxword_text(&b.norm_truth_word_);
  s += " tt=";
  for (size_t i = 0; i < b.truth_text_.size(); ++i) {
    s += (i ? "," : "") + hexbytes(b.truth_text_[i]);
  }
  s += " dbg=" + hexbytes(b.debug_) + " mis=" + hexbytes(b.misadaption_debug_);
  s += " cols=" + ints_text(b.correct_segmentation_cols_) + " rows=" + ints_text(b.correct_segmentation_rows_);
  s += " best=" + F(b.best_correctly_segmented_rating_);
  uint64_t lh = kBasis;
  for (int i = 0; b.lattice_data_ != nullptr && i < b.lattice_size_; ++i) {
    mix(lh, static_cast<unsigned char>(b.lattice_data_[i]));
  }
  s += " lat=" + N(b.lattice_size_) + "/" + (b.lattice_data_ != nullptr ? hex64(lh) : std::string("null"));
  s += " has=" + N(b.HasDebugInfo()) + N(b.NoTruth()) + " ts=" + hexbytes(b.TruthString()) + " csl=" +
       N(b.correct_segmentation_length()) + " gsg=" + N(b.GuidedSegsearchStillGoing());
  return s;
}

void run_blamer(std::ostream &out, const UNICHARSET &u, const std::string &lang, uint64_t seed) {
  Ctx c;
  c.u = &u;
  c.g = Rng{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0x5555)};
  c.g.next();
  c.g.next();
  Sections S;
  Lines &L = S["blamer"];
  int span = std::min<int>(static_cast<int>(u.size()) - 3, 40);
  for (int scenario = 0; scenario < 24; ++scenario) {
    std::string tag = "s" + N(scenario);
    // The characters of the word: frequent characters of the unicharset.
    int nchars = c.g.range(1, 3);
    std::vector<std::string> chars;
    std::vector<UNICHAR_ID> ids;
    std::string text;
    for (int i = 0; i < nchars; ++i) {
      int off = c.g.ri(span);
      UNICHAR_ID cid = 3 + off;
      ids.push_back(cid);
      chars.push_back(u.id_to_unichar(cid));
      text += chars.back();
    }
    std::string extra_char = u.id_to_unichar(3);
    BlamerBundle b;
    L.push_back(tag + " empty " + blamer_text(b));
    // Truth: a whole word (which fails for 3 letters upstream) or symbols with boxes.
    int mode = c.g.ri(3);
    if (mode == 0) {
      try {
        b.SetWordTruth(u, text.c_str(), TBOX(0, 0, 40, 20));
        L.push_back(tag + " wordtruth " + hexbytes(text) + " " + blamer_text(b));
      } catch (const std::exception &) {
        L.push_back(tag + " wordtruth " + hexbytes(text) + " exception");
      }
    } else {
      int x = 0;
      for (size_t i = 0; i < chars.size(); ++i) {
        int w = c.g.range(8, 16);
        int gap = c.g.range(0, 3);
        b.SetSymbolTruth(u, chars[i].c_str(), TBOX(static_cast<TDimension>(x), 0, static_cast<TDimension>(x + w), 20));
        x += w + gap;
      }
      if (mode == 2) {
        // The same box twice: the char boxes flag drops.
        b.SetSymbolTruth(u, extra_char.c_str(), TBOX(static_cast<TDimension>(x), 0, static_cast<TDimension>(x + 5), 20));
        b.SetSymbolTruth(u, extra_char.c_str(), TBOX(static_cast<TDimension>(x), 0, static_cast<TDimension>(x + 5), 20));
      }
      L.push_back(tag + " symboltruth " + blamer_text(b));
    }
    int rejected = c.g.ri(8);
    if (rejected == 0) {
      b.SetRejectedTruth();
      L.push_back(tag + " rejected " + blamer_text(b));
    }
    // The normalization.
    DENORM dn;
    int xs = c.g.range(1, 8);
    dn.SetupNormalization(nullptr, nullptr, nullptr, 5.0f, 7.0f, xs / 4.0f, xs / 4.0f, 3.0f, 64.0f);
    b.SetupNormTruthWord(dn);
    L.push_back(tag + " norm " + blamer_text(b));
    // ChoiceIsCorrect.
    {
      WERD_CHOICE good(text.c_str(), u);
      std::string wrong_text = text + extra_char;
      WERD_CHOICE wrong(wrong_text.c_str(), u);
      L.push_back(tag + " correct " + N(b.ChoiceIsCorrect(&good)) + N(b.ChoiceIsCorrect(&wrong)) +
                  N(b.ChoiceIsCorrect(nullptr)));
    }
    // Split and join.
    {
      BlamerBundle b1;
      BlamerBundle b2;
      int w1r = b.norm_truth_word_.length() > 0 ? b.norm_truth_word_.BlobBox(0).right() : 5;
      int w2l = b.norm_truth_word_.length() > 1 ? b.norm_truth_word_.BlobBox(1).left() : 9;
      int jitter = c.g.range(0, 3);
      b.SplitBundle(w1r + jitter, w2l - jitter, false, &b1, &b2);
      L.push_back(tag + " split1 " + blamer_text(b1));
      L.push_back(tag + " split2 " + blamer_text(b2));
      BlamerBundle joined;
      joined.JoinBlames(b1, b2, false);
      L.push_back(tag + " join " + blamer_text(joined));
      WERD_CHOICE *ab = new WERD_CHOICE(text.c_str(), u);
      b1.SetBlame(IRR_CLASSIFIER, "m1", nullptr, false);
      b2.SetBlame(IRR_CHOPPER, "m2", ab, false);
      BlamerBundle joined2;
      joined2.JoinBlames(b1, b2, false);
      L.push_back(tag + " join2 " + blamer_text(joined2));
      b2.SetBlame(IRR_CLASSIFIER, "m3", nullptr, false);
      BlamerBundle joined3;
      joined3.JoinBlames(b1, b2, false);
      L.push_back(tag + " join3 " + blamer_text(joined3));
    }
    // BlameClassifier.
    {
      BlamerBundle b3(b);
      L.push_back(tag + " copy " + blamer_text(b3));
      if (b.norm_truth_word_.length() > 0) {
        BLOB_CHOICE_LIST choices;
        BLOB_CHOICE_IT it(&choices);
        int with_truth = c.g.ri(3);
        UNICHAR_ID id = ids[0];
        BLOB_CHOICE *bc = new BLOB_CHOICE(with_truth == 0 ? id : id + 1, 1.0f, -1.0f, 0, 0.0f, 0.0f, 0.0f,
                                          with_truth == 1 ? BCC_ADAPTED_CLASSIFIER : BCC_STATIC_CLASSIFIER);
        it.add_to_end(bc);
        if (with_truth == 1) {
          it.add_to_end(new BLOB_CHOICE(id, 2.0f, -2.0f, 0, 0.0f, 0.0f, 0.0f, BCC_STATIC_CLASSIFIER));
        }
        b3.BlameClassifier(u, b3.norm_truth_word_.BlobBox(0), choices, false);
        L.push_back(tag + " blameclassifier " + N(with_truth) + " " + blamer_text(b3));
      }
    }
    // The chopper blame and the language model blame on a word.
    {
      BlamerBundle b4(b);
      WERD_RES *wr = new WERD_RES;
      wr->uch_set = &u;
      TWERD *chopped = new TWERD;
      int extra = c.g.range(0, 3);
      int x = 0;
      for (size_t i = 0; i < chars.size() + extra; ++i) {
        int w = c.g.range(6, 14);
        TBOX box(static_cast<TDimension>(x), 0, static_cast<TDimension>(x + w), 20);
        chopped->blobs.push_back(rect_blob(box));
        x += w + 1;
      }
      wr->chopped_word = chopped;
      WERD_CHOICE *best = new WERD_CHOICE(text.c_str(), u);
      wr->best_choice = best;
      b4.SetChopperBlame(wr, false);
      L.push_back(tag + " chopperblame " + blamer_text(b4));
      // Ratings for the language model blame.
      int n = static_cast<int>(chopped->NumBlobs());
      wr->ratings = new MATRIX(n, 1);
      for (int i = 0; i < n; ++i) {
        BLOB_CHOICE_LIST *list = new BLOB_CHOICE_LIST;
        BLOB_CHOICE_IT it(list);
        int first_matches = c.g.ri(3);
        UNICHAR_ID id = i < static_cast<int>(best->length()) ? best->unichar_id(i) : 3;
        it.add_to_end(new BLOB_CHOICE(first_matches == 0 ? id + 1 : id, 1.0f, -1.0f, 0, 0.0f, 0.0f, 0.0f,
                                      BCC_STATIC_CLASSIFIER));
        it.add_to_end(new BLOB_CHOICE(id, 2.0f, -2.0f, 0, 0.0f, 0.0f, 0.0f, BCC_STATIC_CLASSIFIER));
        wr->ratings->put(i, i, list);
      }
      BlamerBundle b5(b);
      int valid = c.g.ri(2);
      if (static_cast<int>(best->length()) <= n) {
        b5.BlameClassifierOrLangModel(wr, u, valid == 0, false);
        L.push_back(tag + " blamelm " + N(valid) + " " + blamer_text(b5));
      }
      // The correct segmentation.
      BlamerBundle b6(b);
      b6.SetupCorrectSegmentation(chopped, false);
      L.push_back(tag + " correctseg " + blamer_text(b6));
      L.push_back(tag + " segneeded " + N(b6.GuidedSegsearchNeeded(best)) +
                  N(b6.GuidedSegsearchNeeded(nullptr)));
      // The segmentation search blame.
      {
        BlamerBundle b7(b6);
        b7.segsearch_is_looking_for_blame_ = true;
        int branch = c.g.ri(4);
        if (branch == 0) {
          b7.set_best_choice_is_dict_and_top_choice(true);
        } else if (branch == 1) {
          b7.UpdateBestRating(0.5f);
        } else if (branch == 2) {
          b7.UpdateBestRating(5000.0f);
        }
        std::string dbg = "start";
        b7.FinishSegSearch(best, false, dbg);
        L.push_back(tag + " finishseg " + N(branch) + " " + hexbytes(dbg) + " " + blamer_text(b7));
        if (b6.correct_segmentation_length() > 0) {
          MATRIX_COORD coord(b6.correct_segmentation_cols_[0], b6.correct_segmentation_rows_[0]);
          L.push_back(tag + " positioncorrect " + N(b6.MatrixPositionCorrect(0, coord)));
        }
      }
      // LastChanceBlame on the word with and without a bundle.
      {
        int how = c.g.ri(4);
        if (how != 0) {
          wr->blamer_bundle = new BlamerBundle(b);
        }
        if (how == 2) {
          wr->blamer_bundle->SetRejectedTruth();
        }
        BlamerBundle::LastChanceBlame(false, wr);
        L.push_back(tag + " lastchance " + N(how) + " " + blamer_text(*wr->blamer_bundle));
        // The misadaption debug and the lattice.
        wr->blamer_bundle->SetMisAdaptionDebug(best, false);
        char lattice[7] = {1, 2, 3, 4, 5, 6, 7};
        wr->blamer_bundle->set_lattice_data(lattice, 7);
        L.push_back(tag + " misadapt " + blamer_text(*wr->blamer_bundle));
        BlamerBundle copy_truth;
        copy_truth.CopyTruth(*wr->blamer_bundle);
        BlamerBundle copy_results;
        copy_results.CopyResults(*wr->blamer_bundle);
        wr->blamer_bundle->ClearResults();
        L.push_back(tag + " copytruth " + blamer_text(copy_truth));
        L.push_back(tag + " copyresults " + blamer_text(copy_results));
        L.push_back(tag + " cleared " + blamer_text(*wr->blamer_bundle));
        // SetupForRecognition sets up the blamer bundle through SetupBlamerBundle.
        wr->denorm.SetupNormalization(nullptr, nullptr, nullptr, 2.0f, 3.0f, 0.75f, 0.75f, 1.0f, 64.0f);
        wr->SetupBlamerBundle();
        L.push_back(tag + " setupbundle " + blamer_text(*wr->blamer_bundle));
      }
    }
  }
  {
    std::string names;
    for (int i = 0; i < IRR_NUM_REASONS; ++i) {
      names += std::string(BlamerBundle::IncorrectReasonName(static_cast<IncorrectResultReason>(i))) + ",";
    }
    L.push_back("names " + names);
  }
  out << "I blamer " << lang << " 0 0 0\n";
  S.write(out);
  out << "ENDIMAGE\n";
}

bool load_unicharset(const char *path, UNICHARSET *u) {
  TessdataManager manager;
  if (!manager.Init(path)) {
    std::cerr << "cannot read " << path << '\n';
    return false;
  }
  TFile file;
  if (!manager.GetComponent(TESSDATA_LSTM_UNICHARSET, &file)) {
    std::cerr << "no lstm-unicharset in " << path << '\n';
    return false;
  }
  if (!u->load_from_file(&file, false)) {
    std::cerr << "cannot load the unicharset of " << path << '\n';
    return false;
  }
  return true;
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 6) {
    std::cerr << "usage: harness BINARIZE_DIR WERD_DIR ENG_TRAINEDDATA ARA_TRAINEDDATA OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("PAGERES_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path werd = argv[2];
  fs::path out_dir = argv[5];
  fs::create_directories(out_dir);
  UNICHARSET eng;
  UNICHARSET ara;
  if (!load_unicharset(argv[3], &eng) || !load_unicharset(argv[4], &ara)) {
    return 1;
  }
  std::ofstream out(out_dir / "pageres-expected.txt");
  struct Source {
    std::string key;
    fs::path path;
  };
  std::vector<Source> sources;
  {
    std::vector<std::string> names;
    fs::path synthetic = werd / "synthetic";
    if (fs::exists(synthetic)) {
      for (const auto &e : fs::directory_iterator(synthetic)) {
        if (e.is_regular_file() && e.path().extension() == ".pnm") {
          names.push_back(e.path().filename().string());
        }
      }
    }
    std::sort(names.begin(), names.end());
    for (const std::string &name : names) {
      sources.push_back({"synthetic/" + name, synthetic / name});
    }
  }
  {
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
      sources.push_back({"binarize/" + name, binarize / name});
    }
  }
  int images = 0;
  uint64_t seed = 1;
  for (const Source &s : sources) {
    Pix *bin = pixRead(s.path.string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << s.key << '\n';
      return 1;
    }
    run_image(out, s.key, "eng", eng, bin, seed++);
    run_image(out, s.key, "ara", ara, bin, seed++);
    ++images;
    pixDestroy(&bin);
  }
  out << "STANDALONE\n";
  run_rej(out);
  run_boxword(out);
  run_blamer(out, eng, "eng", 101);
  run_blamer(out, ara, "ara", 102);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
