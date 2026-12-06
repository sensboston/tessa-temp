// Native reference for M4.2: textord/bbgrid.h and bbgrid.cpp (IntGrid, BBGrid, GridSearch in every
// mode, the sorts), textord/blobgrid.cpp (BlobGrid::InsertBlobList), textord/alignedblob.cpp
// (AlignedBlobParams, AlignedBlob::FindVerticalAlignment, AlignTabs and FindAlignedBlob) and
// textord/tabvector.cpp (the TabVector::FitVector that FindVerticalAlignment calls). Everything is
// the real upstream code; the blobs come from the real Textord::find_components on the corpus pages
// and from synthetic layouts made with the same linear congruential generator as
// tests/native/stdalgo/harness.cpp.
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm", written by
//                 tools/reference/120-thresholding-image-references.sh). Only method 0 is used,
//                 and files starting with "rect__" are skipped.
//   OUT_DIR       receives m42-expected.txt.
//
// For every image (three synthetic layouts first, then the corpus pages in byte order) the harness
// runs:
//   blobs       the blob boxes of the image (the corpus blobs are the blobs of find_components on a
//               full block, with the TO_BLOCK lists joined into one list);
//   bg<N>_*     BlobGrid::InsertBlobList into a grid of cell size N (16, 37, 50, 100, 300), then
//               every GridSearch mode from several start points: full (also in unique mode and
//               with RemoveBBox during the search), radius, side (both directions), vertical (both
//               directions), rectangle; the blob indices returned by each search are hashed in
//               order;
//   ig<N>_*     IntGrid from CountCellElements of the grid of cell size N: NeighbourhoodSum,
//               AnyZeroInRect, RectMostlyOverThreshold, Rotate (two rotations of a copy) and
//               ThresholdToPix (pixel hash);
//   sort        the five comparators of bbgrid.h (SortByBoxLeft, StdSortByBoxLeft, SortRightToLeft,
//               StdSortRightToLeft, SortByBoxBottom) on every pair of the first 40 blobs;
//   trace       TraceOutlineOnReducedPix on the outlines of the first 30 corpus blobs and
//               TraceBlockOnReducedPix on a block covering the image, at cell sizes 16 and 50
//               (pixel hash, offset and size);
//   ab_*        AlignedBlob on the blobs: the tab types and the rules of every blob come from the
//               generator; for eight AlignedBlobParams sets (the vertical-line constructor, the tab
//               constructors for the four alignments, a negative vertical and a vertical whose y
//               needs scaling): FindAlignedBlob both directions, AlignTabs both directions and
//               FindVerticalAlignment, each from freshly reset blobs.
//
// After the images: IntGrid::Init clipping, the AlignedBlobParams fields for many arguments of both
// constructors, and the end line.
//
// Output: "I <key> <w> <h>" starts an image, then sections "S <name> <count> <hash>" followed by the
// lines of the section: all of them when there are at most 40 (or when the environment variable
// M42_FULL is set), otherwise the first 12 and the last 4. The hash covers every line. The managed
// test (tests/Tesseract.Managed.Tests/Textord/BBGridBlobGridAlignedBlobTests.cs) repeats every
// operation and must write the identical lines. Keep both files in step.
#include "alignedblob.h"
#include "blobbox.h"
#include "blobgrid.h"
#include "bbgrid.h"
#include "ccstruct.h"
#include "coutln.h"
#include "image.h"
#include "ocrblock.h"
#include "pdblock.h"
#include "points.h"
#include "rect.h"
#include "tabvector.h"
#include "textord.h"
#include "tovars.h"

#include <allheaders.h>

#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>
#include <unordered_map>
#include <vector>

using namespace tesseract;
// bbgrid.cpp defines TraceBlockOnReducedPix for tesseract::BLOCK, but bbgrid.h declares it for the
// global BLOCK (upstream mismatch, the function has no caller). The harness declares the defined
// overload so that it calls the real definition.
namespace tesseract {
Image TraceBlockOnReducedPix(tesseract::BLOCK *block, int gridsize, ICOORD bleft, int *left, int *bottom);
}  // namespace tesseract

namespace fs = std::filesystem;

// The stages that TextordPage calls after the blobs are sorted and that are ported later. This
// harness never calls TextordPage; the wrappers only satisfy the link (see build.sh).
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

// tabvector.h declares a global class BLOBNBOX, which clashes with tesseract::BLOBNBOX under the
// using-directive above. Inside this namespace the name means the tesseract class.
using BLOBNBOX = tesseract::BLOBNBOX;

constexpr uint64_t kBasis = UINT64_C(14695981039346656037);
bool g_full = false;

// The generator of tests/native/stdalgo/harness.cpp.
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

std::string hex64(uint64_t v) {
  char buf[24];
  snprintf(buf, sizeof(buf), "%016llx", static_cast<unsigned long long>(v));
  return buf;
}

uint64_t dbits(double d) {
  uint64_t v;
  std::memcpy(&v, &d, 8);
  return v;
}

std::string N(long long v) {
  return std::to_string(v);
}

std::string B(bool v) {
  return v ? "1" : "0";
}

uint64_t hash_lines(const std::vector<std::string> &lines) {
  uint64_t h = kBasis;
  for (const std::string &s : lines) {
    for (unsigned char c : s) {
      mix(h, c);
    }
    mix(h, 10);
  }
  return h;
}

typedef std::vector<std::string> Lines;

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

TBOX mk_box(int l, int b, int r, int t) {
  return TBOX(static_cast<TDimension>(l), static_cast<TDimension>(b), static_cast<TDimension>(r),
              static_cast<TDimension>(t));
}

std::string box_text(const TBOX &b) {
  return N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());
}

// The hash of a sequence of indices, in order.
uint64_t ids_hash(const std::vector<int> &ids) {
  uint64_t h = kBasis;
  for (int v : ids) {
    mix(h, v);
  }
  return h;
}

std::string ids_line(const std::string &label, const std::vector<int> &ids) {
  return label + " " + N(static_cast<long long>(ids.size())) + " " + hex64(ids_hash(ids));
}

typedef std::unordered_map<const BLOBNBOX *, int> IdxMap;

int idx_of(const IdxMap &m, const BLOBNBOX *b) {
  if (b == nullptr) {
    return -1;
  }
  auto it = m.find(b);
  if (it == m.end()) {
    return -2;
  }
  return it->second;
}

// The blobs of a list in list order.
std::vector<BLOBNBOX *> list_to_vector(BLOBNBOX_LIST *list) {
  std::vector<BLOBNBOX *> v;
  BLOBNBOX_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    v.push_back(it.data());
  }
  return v;
}

// A blob list with one blob per box (a fake blob that carries the box).
BLOBNBOX *make_blob(const TBOX &box) {
  return new BLOBNBOX(C_BLOB::FakeBlob(box));
}

// Synthetic layout: columns of blobs, some aligned on their left edge, some ragged, with a few
// stray blobs. The generator decides every size and place.
void make_synthetic(int id, int &w, int &h, BLOBNBOX_LIST *list) {
  w = 900 + 100 * id;
  h = 700 + 60 * id;
  Rng g{UINT64_C(0x4D42) + static_cast<uint64_t>(id) * UINT64_C(7919)};
  g.next();
  int columns = 2 + id;
  int count = 0;
  BLOBNBOX_IT it(list);
  for (int c = 0; c < columns; ++c) {
    int x0 = 40 + c * (w / (columns + 1));
    bool aligned = g.ri(2) == 0;
    int y = 10 + g.range(0, 20);
    while (y < h - 30 && count < 400) {
      int bh = g.range(8, 40);
      int bw = g.range(10, 120);
      int l = x0 + (aligned ? g.range(0, 5) : g.range(0, 30));
      int r = l + bw;
      if (r > w - 1) {
        r = w - 1;
      }
      int t = std::min(y + bh, h - 1);
      it.add_after_then_move(make_blob(mk_box(l, y, r, t)));
      ++count;
      y += bh + g.range(4, 25);
    }
  }
  for (int i = 0; i < 12; ++i) {
    int l = g.range(0, w - 40);
    int b = g.range(0, h - 40);
    int bw2 = g.range(3, 30);
    int bh2 = g.range(3, 30);
    it.add_after_then_move(make_blob(mk_box(l, b, l + bw2, b + bh2)));
  }
}

// The blobs of find_components on the binarized page: one full block, the TO_BLOCK lists joined.
void corpus_blobs(Pix *bin, int w, int h, BLOBNBOX_LIST *all) {
  CCStruct cc;
  Textord tx(&cc);
  tesseract::BLOCK_LIST blocks;
  tesseract::BLOCK_IT bit(&blocks);
  bit.add_to_end(new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h)));
  tesseract::TO_BLOCK_LIST tbs;
  tx.find_components(Image(bin), &blocks, &tbs);
  BLOBNBOX_IT out(all);
  tesseract::TO_BLOCK_IT tb_it(&tbs);
  for (tb_it.mark_cycle_pt(); !tb_it.cycled_list(); tb_it.forward()) {
    out.add_list_after(&tb_it.data()->blobs);
  }
}

// The tab state of one blob, from the generator. Saved once and applied before every call.
struct TabState {
  TabType lt;
  TabType rt;
  int lrule;
  int rrule;
  int lcross;
  int rcross;
  bool lleader;
  bool rleader;
};

TabType pick_type(Rng &g) {
  static const TabType kTypes[4] = {TT_NONE, TT_MAYBE_RAGGED, TT_MAYBE_ALIGNED, TT_CONFIRMED};
  return kTypes[g.ri(4)];
}

std::vector<TabState> make_tab_states(const std::vector<BLOBNBOX *> &blobs, uint64_t seed) {
  std::vector<TabState> states;
  Rng g{seed};
  g.next();
  for (BLOBNBOX *b : blobs) {
    TBOX box = b->bounding_box();
    TabState s;
    s.lt = pick_type(g);
    s.rt = pick_type(g);
    s.lrule = box.left() - g.range(0, 40);
    s.rrule = box.right() + g.range(0, 40);
    s.lcross = box.left() - g.range(0, 20);
    s.rcross = box.right() + g.range(0, 20);
    s.lleader = g.ri(9) == 0;
    s.rleader = g.ri(9) == 0;
    states.push_back(s);
  }
  return states;
}

void apply_tab_states(const std::vector<BLOBNBOX *> &blobs, const std::vector<TabState> &states) {
  for (size_t i = 0; i < blobs.size(); ++i) {
    BLOBNBOX *b = blobs[i];
    const TabState &s = states[i];
    b->set_left_tab_type(s.lt);
    b->set_right_tab_type(s.rt);
    b->set_left_rule(s.lrule);
    b->set_right_rule(s.rrule);
    b->set_left_crossing_rule(s.lcross);
    b->set_right_crossing_rule(s.rcross);
    b->set_leader_on_left(s.lleader);
    b->set_leader_on_right(s.rleader);
  }
}

// The parameter sets of the alignment checks, as the tab finder builds them.
std::vector<AlignedBlobParams> alignment_params() {
  std::vector<AlignedBlobParams> v;
  v.push_back(AlignedBlobParams(0, 1000, 12));
  v.push_back(AlignedBlobParams(40, 1000, 25));
  v.push_back(AlignedBlobParams(0, 1000, 20, 3, 2, 300, TA_LEFT_ALIGNED));
  v.push_back(AlignedBlobParams(0, 1000, 20, 3, 2, 300, TA_LEFT_RAGGED));
  v.push_back(AlignedBlobParams(0, 1000, 20, 3, 2, 300, TA_RIGHT_ALIGNED));
  v.push_back(AlignedBlobParams(0, 1000, 20, 3, 2, 300, TA_RIGHT_RAGGED));
  v.push_back(AlignedBlobParams(-30, 900, 14, 5, 4, 200, TA_RIGHT_RAGGED));
  v.push_back(AlignedBlobParams(100, 40000, 16, 4, 3, 150, TA_LEFT_ALIGNED));
  return v;
}

// The grid of a cell size with the blobs inserted.
void run_grid_sizes(std::ostream &out, const std::string &key, BLOBNBOX_LIST *list,
                    const IdxMap &idx, int w, int h, uint64_t seed) {
  static const int kSizes[5] = {16, 37, 50, 100, 300};
  for (int gs : kSizes) {
    std::string tag = "bg" + N(gs);
    std::cerr << "grid " << tag << '\n';
    BlobGrid grid(gs, ICOORD(0, 0), ICOORD(static_cast<TDimension>(w), static_cast<TDimension>(h)));
    grid.InsertBlobList(list);
    Lines lines;
    lines.push_back("grid " + N(grid.gridwidth()) + " " + N(grid.gridheight()) + " " +
                    N(grid.gridsize()));
    Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + static_cast<uint64_t>(gs) * UINT64_C(131)};
    g.next();
    BlobGridSearch s(&grid);
    std::vector<int> ids;

    // Full search, the plain one and in unique mode.
    s.StartFullSearch();
    for (BLOBNBOX *b = s.NextFullSearch(); b != nullptr; b = s.NextFullSearch()) {
      ids.push_back(idx_of(idx, b));
    }
    lines.push_back(ids_line("full", ids));
    ids.clear();
    s.SetUniqueMode(true);
    s.StartFullSearch();
    for (BLOBNBOX *b = s.NextFullSearch(); b != nullptr; b = s.NextFullSearch()) {
      ids.push_back(idx_of(idx, b));
    }
    s.SetUniqueMode(false);
    lines.push_back(ids_line("unique", ids));
    ids.clear();

    // Full search that removes every blob with index % 4 == 1 as it is returned.
    s.StartFullSearch();
    for (BLOBNBOX *b = s.NextFullSearch(); b != nullptr; b = s.NextFullSearch()) {
      int id = idx_of(idx, b);
      ids.push_back(id);
      if (id % 4 == 1) {
        s.RemoveBBox();
      }
    }
    lines.push_back(ids_line("remove", ids));
    ids.clear();

    // Radius searches from random centres.
    for (int k = 0; k < 8; ++k) {
      int x = g.range(0, w);
      int y = g.range(0, h);
      int r = g.range(0, 300);
      s.StartRadSearch(x, y, r);
      for (BLOBNBOX *b = s.NextRadSearch(); b != nullptr; b = s.NextRadSearch()) {
        ids.push_back(idx_of(idx, b));
      }
      lines.push_back(ids_line("rad " + N(x) + " " + N(y) + " " + N(r), ids));
      ids.clear();
    }

    // Side searches, both directions, from random x and y ranges.
    for (int k = 0; k < 6; ++k) {
      int x = g.range(0, w);
      int ymin = g.range(0, h);
      int ymax = ymin + g.range(0, h / 2);
      for (int rtl = 0; rtl < 2; ++rtl) {
        s.StartSideSearch(x, ymin, ymax);
        for (BLOBNBOX *b = s.NextSideSearch(rtl != 0); b != nullptr; b = s.NextSideSearch(rtl != 0)) {
          ids.push_back(idx_of(idx, b));
        }
        lines.push_back(ids_line("side " + N(x) + " " + N(ymin) + " " + N(ymax) + " " + N(rtl), ids));
        ids.clear();
      }
    }

    // Vertical searches, both directions.
    for (int k = 0; k < 6; ++k) {
      int xmin = g.range(0, w);
      int xmax = xmin + g.range(0, w / 3);
      int y = g.range(0, h);
      for (int ttb = 0; ttb < 2; ++ttb) {
        s.StartVerticalSearch(xmin, xmax, y);
        for (BLOBNBOX *b = s.NextVerticalSearch(ttb != 0); b != nullptr;
             b = s.NextVerticalSearch(ttb != 0)) {
          ids.push_back(idx_of(idx, b));
        }
        lines.push_back(ids_line("vert " + N(xmin) + " " + N(xmax) + " " + N(y) + " " + N(ttb), ids));
        ids.clear();
      }
    }

    // Rectangle searches.
    for (int k = 0; k < 6; ++k) {
      int l = g.range(0, w);
      int b0 = g.range(0, h);
      int rw = g.range(0, w / 2);
      int rh = g.range(0, h / 2);
      TBOX rect = mk_box(l, b0, l + rw, b0 + rh);
      s.StartRectSearch(rect);
      for (BLOBNBOX *b = s.NextRectSearch(); b != nullptr; b = s.NextRectSearch()) {
        ids.push_back(idx_of(idx, b));
      }
      lines.push_back(ids_line("rect " + box_text(rect), ids));
      ids.clear();
    }

    // The grid after the removals above, and after Clear.
    lines.push_back("empty " + B(grid.RectangleEmpty(mk_box(0, 0, w, h))));
    grid.Clear();
    lines.push_back("cleared " + B(grid.RectangleEmpty(mk_box(0, 0, w, h))));
    emit(out, key + ":" + tag, lines);
  }
}


// IntGrid of the blob counts of a cell size: the neighbourhood sums, the rectangle tests, the
// rotations and the threshold image.
void run_int_grids(std::ostream &out, const std::string &key, BLOBNBOX_LIST *list, int w, int h,
                   uint64_t seed) {
  static const int kSizes[3] = {16, 50, 100};
  for (int gs : kSizes) {
    std::cerr << "intgrid " << gs << '\n';
    BlobGrid grid(gs, ICOORD(0, 0), ICOORD(static_cast<TDimension>(w), static_cast<TDimension>(h)));
    grid.InsertBlobList(list);
    IntGrid *counts = grid.CountCellElements();
    int gw = counts->gridwidth();
    int gh = counts->gridheight();
    Lines lines;
    lines.push_back("cells " + N(gw) + " " + N(gh));
    uint64_t cell_hash = kBasis;
    for (int y = 0; y < gh; ++y) {
      for (int x = 0; x < gw; ++x) {
        mix(cell_hash, counts->GridCellValue(x, y));
      }
    }
    lines.push_back("counts " + hex64(cell_hash));
    IntGrid *sums = counts->NeighbourhoodSum();
    uint64_t sum_hash = kBasis;
    for (int y = 0; y < gh; ++y) {
      for (int x = 0; x < gw; ++x) {
        mix(sum_hash, sums->GridCellValue(x, y));
      }
    }
    lines.push_back("sums " + hex64(sum_hash));
    Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + static_cast<uint64_t>(gs) * UINT64_C(977)};
    g.next();
    for (int k = 0; k < 12; ++k) {
      int l = g.range(0, w);
      int b0 = g.range(0, h);
      int rw = g.range(0, w / 3);
      int rh = g.range(0, h / 3);
      TBOX rect = mk_box(l, b0, l + rw, b0 + rh);
      int t1 = g.range(1, 3);
      lines.push_back("rect " + box_text(rect) + " zero " + B(counts->AnyZeroInRect(rect)) +
                      " over " + N(t1) + " " + B(counts->RectMostlyOverThreshold(rect, t1)));
    }
    // IntGrid::Rotate needs a multiple of 90 degrees: +90 and -90.
    static const float kAngles[2][2] = {{0.0f, 1.0f}, {0.0f, -1.0f}};
    for (int a = 0; a < 2; ++a) {
      IntGrid rot(gs, ICOORD(0, 0), ICOORD(static_cast<TDimension>(w), static_cast<TDimension>(h)));
      for (int y = 0; y < gh; ++y) {
        for (int x = 0; x < gw; ++x) {
          rot.SetGridCell(x, y, counts->GridCellValue(x, y));
        }
      }
      rot.Rotate(FCOORD(kAngles[a][0], kAngles[a][1]));
      uint64_t rh = kBasis;
      for (int y = 0; y < rot.gridheight(); ++y) {
        for (int x = 0; x < rot.gridwidth(); ++x) {
          mix(rh, rot.GridCellValue(x, y));
        }
      }
      lines.push_back("rotate " + N(a) + " " + hex64(rh));
    }
    for (int t : {1, 2}) {
      Image pix_image = counts->ThresholdToPix(t);
      Pix *pix = pix_image.pix_;
      uint64_t ph = kBasis;
      uint32_t v = 0;
      for (int y = 0; y < pixGetHeight(pix); ++y) {
        for (int x = 0; x < pixGetWidth(pix); ++x) {
          pixGetPixel(pix, x, y, &v);
          mix(ph, v);
        }
      }
      lines.push_back("pix " + N(t) + " " + N(pixGetWidth(pix)) + " " + N(pixGetHeight(pix)) + " " +
                      hex64(ph));
    }
    emit(out, key + ":ig" + N(gs), lines);
  }
}

// AlignedBlob: FindAlignedBlob, AlignTabs and FindVerticalAlignment for every parameter set from
// the starts of the generator, each from freshly reset tab states.
void run_alignment(std::ostream &out, const std::string &key, BLOBNBOX_LIST *list,
                   const std::vector<BLOBNBOX *> &blobs, int w, int h, uint64_t seed) {
  if (blobs.empty()) {
    return;
  }
  std::cerr << "alignment" << '\n';
  AlignedBlob ab(80, ICOORD(0, 0), ICOORD(static_cast<TDimension>(w), static_cast<TDimension>(h)));
  ab.InsertBlobList(list);
  IdxMap idx;
  for (size_t i = 0; i < blobs.size(); ++i) {
    idx[blobs[i]] = static_cast<int>(i);
  }
  std::vector<TabState> states = make_tab_states(blobs, seed * UINT64_C(0x5DEECE66D) + 11);
  std::vector<AlignedBlobParams> params = alignment_params();
  Lines lines;
  Rng g{seed * UINT64_C(0x9E3779B97F4A7C15) + UINT64_C(0xA11)};
  g.next();
  for (size_t pi = 0; pi < params.size(); ++pi) {
    AlignedBlobParams &p = params[pi];
    for (int k = 0; k < 4; ++k) {
      int si = g.ri(static_cast<int>(blobs.size()));
      BLOBNBOX *start = blobs[si];
      TBOX sbox = start->bounding_box();
      std::string tag = "p" + N(static_cast<long long>(pi)) + " k" + N(k) + " s" + N(si);
      // The start blob is a tab of the side that the parameters look at, so that the run is not
      // empty (upstream dereferences an empty list in FindVerticalAlignment).
      int x_start = p.right_tab ? sbox.right() : sbox.left();
      for (int dir = 0; dir < 2; ++dir) {
        bool top_to_bottom = dir != 0;
        apply_tab_states(blobs, states);
        if (p.right_tab) {
          start->set_right_tab_type(TT_MAYBE_ALIGNED);
        } else {
          start->set_left_tab_type(TT_MAYBE_ALIGNED);
        }
        int end_y = 0;
        BLOBNBOX *found = ab.FindAlignedBlob(p, top_to_bottom, start, x_start, &end_y);
        lines.push_back("fab " + tag + " d" + N(dir) + ": " + N(idx_of(idx, found)) + " " + N(end_y));
      }
      for (int dir = 0; dir < 2; ++dir) {
        bool top_to_bottom = dir != 0;
        apply_tab_states(blobs, states);
        if (p.right_tab) {
          start->set_right_tab_type(TT_MAYBE_ALIGNED);
        } else {
          start->set_left_tab_type(TT_MAYBE_ALIGNED);
        }
        BLOBNBOX_CLIST good;
        int end_y = 0;
        int count = ab.AlignTabs(p, top_to_bottom, start, &good, &end_y);
        std::vector<int> ids;
        BLOBNBOX_C_IT git(&good);
        for (git.mark_cycle_pt(); !git.cycled_list(); git.forward()) {
          ids.push_back(idx_of(idx, git.data()));
        }
        lines.push_back("at " + tag + " d" + N(dir) + ": " + N(count) + " " + N(end_y) + " " +
                        ids_line("ids", ids));
      }
      apply_tab_states(blobs, states);
      if (p.right_tab) {
        start->set_right_tab_type(TT_MAYBE_ALIGNED);
      } else {
        start->set_left_tab_type(TT_MAYBE_ALIGNED);
      }
      int vx = p.vertical.x();
      int vy = p.vertical.y();
      TabVector *tv = ab.FindVerticalAlignment(p, start, &vx, &vy);
      if (tv == nullptr) {
        lines.push_back("fva " + tag + ": null " + N(vx) + " " + N(vy));
      } else {
        lines.push_back("fva " + tag + ": " + N(tv->startpt().x()) + " " + N(tv->startpt().y()) + " " +
                        N(tv->endpt().x()) + " " + N(tv->endpt().y()) + " " + N(tv->BoxCount()) +
                        " " + N(tv->sort_key()) + " " + N(tv->mean_width()) + " " +
                        B(tv->intersects_other_lines()) + " " + N(tv->extended_ymin()) + " " +
                        N(tv->extended_ymax()) + " " + N(vx) + " " + N(vy));
      }
    }
  }
  apply_tab_states(blobs, states);
  emit(out, key + ":ab", lines);
}

// The blob boxes of a page, in list order.
void run_blobs(std::ostream &out, const std::string &key, const std::vector<BLOBNBOX *> &blobs) {
  Lines lines;
  for (BLOBNBOX *b : blobs) {
    lines.push_back("B " + box_text(b->bounding_box()));
  }
  emit(out, key + ":blobs", lines);
}

// Pixel hash of a traced Pix together with its offset in the grid.
void mix_pix(uint64_t &h, Pix *pix, int left, int bottom) {
  mix(h, left);
  mix(h, bottom);
  mix(h, pixGetWidth(pix));
  mix(h, pixGetHeight(pix));
  for (int y = 0; y < pixGetHeight(pix); ++y) {
    for (int x = 0; x < pixGetWidth(pix); ++x) {
      uint32_t v = 0;
      pixGetPixel(pix, x, y, &v);
      mix(h, v);
    }
  }
}

// bbgrid.h: SortByBoxLeft, StdSortByBoxLeft, SortRightToLeft, StdSortRightToLeft and
// SortByBoxBottom, on every pair of the first 40 blobs of an image. Each line is a hash of the
// results in pair order.
void run_sorts(std::ostream &out, const std::string &key, const std::vector<BLOBNBOX *> &blobs) {
  std::cerr << "sort " << key << '\n';
  size_t n = std::min<size_t>(blobs.size(), 40);
  uint64_t h_left = kBasis;
  uint64_t h_std_left = kBasis;
  uint64_t h_right = kBasis;
  uint64_t h_std_right = kBasis;
  uint64_t h_bottom = kBasis;
  for (size_t i = 0; i < n; ++i) {
    for (size_t j = 0; j < n; ++j) {
      BLOBNBOX *p1 = blobs[i];
      BLOBNBOX *p2 = blobs[j];
      mix(h_left, tesseract::SortByBoxLeft<BLOBNBOX>(p1, p2));
      mix(h_std_left, tesseract::StdSortByBoxLeft<BLOBNBOX>(p1, p2) ? 1 : 0);
      mix(h_right, tesseract::SortRightToLeft<BLOBNBOX>(p1, p2));
      mix(h_std_right, tesseract::StdSortRightToLeft<BLOBNBOX>(p1, p2) ? 1 : 0);
      mix(h_bottom, tesseract::SortByBoxBottom<BLOBNBOX>(p1, p2));
    }
  }
  Lines lines;
  lines.push_back("left " + hex64(h_left));
  lines.push_back("std_left " + hex64(h_std_left));
  lines.push_back("right " + hex64(h_right));
  lines.push_back("std_right " + hex64(h_std_right));
  lines.push_back("bottom " + hex64(h_bottom));
  emit(out, key + ":sort", lines);
}

// bbgrid.cpp: TraceOutlineOnReducedPix on the first outline of each of the first 30 blobs that
// have one, and TraceBlockOnReducedPix on a block covering the image; cell sizes 16 and 50.
void run_traces(std::ostream &out, const std::string &key, const std::vector<BLOBNBOX *> &blobs,
                int w, int h) {
  static const int kGrids[2] = {16, 50};
  size_t n = std::min<size_t>(blobs.size(), 30);
  Lines lines;
  for (int gs : kGrids) {
    uint64_t ho = kBasis;
    int count = 0;
    for (size_t i = 0; i < n; ++i) {
      C_BLOB *cb = blobs[i]->cblob();
      if (cb == nullptr) {
        continue;
      }
      C_OUTLINE_IT it(cb->out_list());
      if (it.empty()) {
        continue;
      }
      int left = 0;
      int bottom = 0;
      Image trace = tesseract::TraceOutlineOnReducedPix(it.data(), gs, ICOORD(0, 0), &left, &bottom);
      mix_pix(ho, trace.pix_, left, bottom);
      ++count;
    }
    lines.push_back("outline " + N(gs) + " " + N(count) + " " + hex64(ho));
    std::cerr << "trace block " << gs << '\n';
    tesseract::BLOCK block("", false, 0, 0, 0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h));
    // TraceBlockOnReducedPix walks the block polygon, so the block needs one (the box, as a polygon).
    block.pdblk.set_poly_block(new POLY_BLOCK(mk_box(0, 0, w, h), PT_FLOWING_TEXT));
    int left = 0;
    int bottom = 0;
    Image trace = tesseract::TraceBlockOnReducedPix(&block, gs, ICOORD(0, 0), &left, &bottom);
    uint64_t hb = kBasis;
    mix_pix(hb, trace.pix_, left, bottom);
    lines.push_back("block " + N(gs) + " " + hex64(hb));
  }
  emit(out, key + ":trace", lines);
}

void run_image(std::ostream &out, const std::string &key, int w, int h, BLOBNBOX_LIST *list,
               uint64_t seed) {
  std::cerr << "image " << key << '\n';
  out << "I " << key << ' ' << w << ' ' << h << '\n';
  std::vector<BLOBNBOX *> blobs = list_to_vector(list);
  IdxMap idx;
  for (size_t i = 0; i < blobs.size(); ++i) {
    idx[blobs[i]] = static_cast<int>(i);
  }
  run_blobs(out, key, blobs);
  run_sorts(out, key, blobs);
  run_traces(out, key, blobs, w, h);
  run_grid_sizes(out, key, list, idx, w, h, seed);
  run_int_grids(out, key, list, w, h, seed);
  run_alignment(out, key, list, blobs, w, h, seed);
  out << "ENDIMAGE\n";
}

// The AlignedBlobParams fields and the IntGrid clipping, for many arguments.
void run_standalone(std::ostream &out) {
  Lines lines;
  for (int gs : {0, -5, 1, 40000, 20}) {
    IntGrid grid(gs, ICOORD(0, 0), ICOORD(100, 50));
    lines.push_back("clip " + N(gs) + " " + N(grid.gridsize()) + " " + N(grid.gridwidth()) + " " +
                    N(grid.gridheight()));
  }
  static const TabAlignment kAligns[4] = {TA_LEFT_ALIGNED, TA_LEFT_RAGGED, TA_RIGHT_ALIGNED,
                                          TA_RIGHT_RAGGED};
  auto params_line = [](const std::string &name, const AlignedBlobParams &p) {
    return name + " " + hex64(dbits(p.gutter_fraction)) +
           " " + B(p.right_tab) + " " + B(p.ragged) + " " + N(p.alignment) + " " + N(p.confirmed_type) +
           " " + N(p.max_v_gap) + " " + N(p.min_gutter) + " " + N(p.l_align_tolerance) + " " +
           N(p.r_align_tolerance) + " " + N(p.min_points) + " " + N(p.min_length) + " " +
           N(p.vertical.x()) + " " + N(p.vertical.y());
  };
  for (int height : {5, 12, 20, 33, 60}) {
    for (int vgm : {1, 3, 5}) {
      for (int mgw : {1, 3, 8}) {
        for (int res : {72, 150, 300, 600}) {
          for (TabAlignment a : kAligns) {
            AlignedBlobParams p(-7, 1000, height, vgm, mgw, res, a);
            lines.push_back(params_line("tab " + N(height) + " " + N(vgm) + " " + N(mgw) + " " + N(res) +
                                        " " + N(a),
                                        p));
          }
        }
      }
    }
  }
  static const int kVerticals[4][2] = {{0, 1000}, {33, -500}, {100, 40000}, {-70, 33000}};
  for (int width : {1, 5, 12, 40}) {
    for (int v = 0; v < 4; ++v) {
      AlignedBlobParams p(kVerticals[v][0], kVerticals[v][1], width);
      lines.push_back(params_line("line " + N(width) + " " + N(v), p));
    }
  }
  emit(out, "standalone", lines);
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("M42_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir);
  std::ofstream out(out_dir / "m42-expected.txt");
  int images = 0;
  for (int id = 0; id < 3; ++id) {
    int w = 0;
    int h = 0;
    BLOBNBOX_LIST list;
    make_synthetic(id, w, h, &list);
    run_image(out, "synthetic/" + N(id), w, h, &list, static_cast<uint64_t>(id + 1));
    ++images;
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
  uint64_t seed = 10;
  for (const std::string &name : names) {
    Pix *bin = pixRead((binarize / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    BLOBNBOX_LIST list;
    corpus_blobs(bin, pixGetWidth(bin), pixGetHeight(bin), &list);
    run_image(out, "binarize/" + name, pixGetWidth(bin), pixGetHeight(bin), &list, seed++);
    ++images;
    pixDestroy(&bin);
  }
  out << "STANDALONE\n";
  run_standalone(out);
  out << "END " << images << '\n';
  std::cerr << "images: " << images << '\n';
  return 0;
}
