// Native reference for M4.8 to M4.11: textord/colpartition.cpp (the block construction, the
// spacing smoothing and the edge runs through LineSpacingBlocks and MakeBlock, the partner-free
// spacing predicates, and AddToWorkingSet), textord/colpartitionset.cpp (ColPartitionSet, every
// public method that the port has) and textord/workingpartset.cpp (ChangeWorkColumns and the
// completed blocks). Everything is the real upstream code. The blobs are the same as in
// tests/native/m42: synthetic layouts from the generator of tests/native/stdalgo/harness.cpp, and the
// blobs of find_components on the binarized corpus pages.
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
//   BINARIZE_DIR  binarized corpus pages ("<set>__<stem>__<method>.pnm"). Only method 0 is used,
//                 and files starting with "rect__" are skipped.
//   OUT_DIR       receives m48-expected.txt.
//
// For every image (three synthetic layouts first, then the corpus pages in byte order) the harness
// makes the partitions of the first 60 blobs (boxes in list order, FakePartition, sorted with
// SortByBBox) and runs four sections:
//   parts    every partition after FakePartition (box, types, margins, medians, keys, spacings,
//            good flags, box count).
//   blocks   LineSpacingBlocks on the 60 partitions: the completed blocks (box), the TO_BLOCK
//            lists (blob count, line_size, line_spacing, max_blob_size as bit patterns), every
//            partition that was moved to the used list, and the spacing predicates of each pair
//            of neighbours in the used list (SpacingEqual, SpacingsEqual, SummedSpacingOK and
//            BottomSpacingMargin).
//   sets     a ColPartitionSet of the first 40 partitions: the column and good counts, the
//            bounding box, LegalColumnCandidate, AccumulateColumnWidthsAndGaps, Copy (good only
//            and all), SpanningType for eight rectangles, ColumnContaining, CompatibleColumns and
//            UnmatchedWidth against the partitions 40 to 80, AddToColumnSetsIfUnique for three
//            candidates, and ImproveColumnCandidate of a target set against the sets collected.
//   working  ChangeWorkColumns of a column set of the first 40 partitions, AddToWorkingSet of the
//            partitions 40 to 60 (after SetPartitionType), and ExtractCompletedBlocks of every
//            working set: the column boxes and the completed block boxes.
//
// Output: "I <key> <w> <h>" starts an image, then sections "S <name> <count> <hash>" followed by the
// lines of the section: all of them when there are at most 40 (or when the environment variable
// M48_FULL is set), otherwise the first 12 and the last 4. The hash covers every line. The managed
// test (tests/Tesseract.Managed.Tests/Textord/ColPartitionDifferentialTests.cs) repeats every
// operation and must write the identical lines. Keep both files in step.

#include "blobbox.h"
#include "ccstruct.h"
#include "colpartition.h"
#include "colpartitionset.h"
#include "ocrblock.h"
#include "pdblock.h"
#include "rect.h"
#include "textord.h"
#include "tovars.h"
#include "workingpartset.h"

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
#include <vector>

using namespace tesseract;

namespace fs = std::filesystem;

// The stages that TextordPage calls after the blobs are sorted and that are ported later. This
// harness never calls TextordPage; the wrappers only satisfy the link (see build.sh). They are the
// same as in tests/native/m42/harness.cpp.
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

// A blob list with one blob per box (a fake blob that carries the box).
BLOBNBOX *make_blob(const TBOX &box) {
  return new BLOBNBOX(C_BLOB::FakeBlob(box));
}

// Synthetic layout, the same as in tests/native/m42/harness.cpp.
void make_synthetic(int id, int &w, int &h, tesseract::BLOBNBOX_LIST *list) {
  w = 900 + 100 * id;
  h = 700 + 60 * id;
  Rng g{UINT64_C(0x4D42) + static_cast<uint64_t>(id) * UINT64_C(7919)};
  g.next();
  int columns = 2 + id;
  int count = 0;
  tesseract::BLOBNBOX_IT it(list);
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
void corpus_blobs(Pix *bin, int w, int h, tesseract::BLOBNBOX_LIST *all) {
  CCStruct cc;
  Textord tx(&cc);
  tesseract::BLOCK_LIST blocks;
  tesseract::BLOCK_IT bit(&blocks);
  bit.add_to_end(new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(w), static_cast<TDimension>(h)));
  tesseract::TO_BLOCK_LIST tbs;
  tx.find_components(Image(bin), &blocks, &tbs);
  tesseract::BLOBNBOX_IT out(all);
  tesseract::TO_BLOCK_IT tb_it(&tbs);
  for (tb_it.mark_cycle_pt(); !tb_it.cycled_list(); tb_it.forward()) {
    out.add_list_after(&tb_it.data()->blobs);
  }
}

// The boxes of the first 60 blobs of a list, in list order.
std::vector<TBOX> first_boxes(tesseract::BLOBNBOX_LIST *list) {
  std::vector<TBOX> boxes;
  tesseract::BLOBNBOX_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list() && boxes.size() < 80; it.forward()) {
    boxes.push_back(it.data()->bounding_box());
  }
  return boxes;
}

// One partition for a box, with the fixed types of the harness. The types are PT_UNKNOWN and
// BRT_UNKNOWN: the fake blobs have no outline steps, and the text checks of MoveBlobsToBlock
// (ASSERT_HOST on pathlength) would abort on any text block. With these types the blocks are built
// through LineSpacingBlocks and MakeBlock as before.
ColPartition *make_part(const TBOX &box) {
  return ColPartition::FakePartition(box, PT_UNKNOWN, BRT_UNKNOWN, BTFT_NONE);
}

// The partitions for boxes [from, to), sorted with SortByBBox.
void fill_parts(const std::vector<TBOX> &boxes, size_t from, size_t to, ColPartition_LIST *list) {
  ColPartition_IT it(list);
  for (size_t i = from; i < to && i < boxes.size(); ++i) {
    it.add_to_end(make_part(boxes[i]));
  }
  list->sort(ColPartition::SortByBBox);
}

// Every field of a partition that has a public accessor.
std::string part_text(ColPartition *p) {
  return "P " + box_text(p->bounding_box()) + " t=" + N(static_cast<int>(p->type())) +
         " b=" + N(static_cast<int>(p->blob_type())) + " lm=" + N(p->left_margin()) +
         " rm=" + N(p->right_margin()) + " mb=" + N(p->median_bottom()) + " mt=" + N(p->median_top()) +
         " mh=" + N(p->median_height()) + " lk=" + N(p->left_key()) + " rk=" + N(p->right_key()) +
         " ts=" + N(p->top_spacing()) + " bs=" + N(p->bottom_spacing()) + " gw=" + B(p->good_width()) +
         " gc=" + B(p->good_column()) + " nb=" + N(p->boxes()->length());
}

const int kResolution = 300;

// Section parts: the partitions of the first 60 boxes after FakePartition.
void section_parts(Lines &lines, const std::vector<TBOX> &boxes) {
  ColPartition_LIST list;
  fill_parts(boxes, 0, 60, &list);
  ColPartition_IT it(&list);
  std::vector<ColPartition *> ps;
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    ps.push_back(it.data());
    lines.push_back(part_text(it.data()));
  }
  // ColPartition::OKMergeOverlap for neighbouring pairs, with two overlap allowances.
  for (size_t i = 0; i + 1 < ps.size(); ++i) {
    lines.push_back("merge " + N(static_cast<int>(i)) + " ok0=" +
                    B(ps[i]->OKMergeOverlap(*ps[i], *ps[i + 1], 0, false)) + " ok5=" +
                    B(ps[i]->OKMergeOverlap(*ps[i], *ps[i + 1], 5, false)));
  }
}

// Section blocks: LineSpacingBlocks and the spacing predicates of the used partitions.
void section_blocks(Lines &lines, const std::vector<TBOX> &boxes, int w, int h) {
  ColPartition_LIST parts;
  fill_parts(boxes, 0, 60, &parts);
  ColPartition_LIST used;
  tesseract::BLOCK_LIST completed;
  tesseract::TO_BLOCK_LIST to_blocks;
  ICOORD bleft(0, 0);
  ICOORD tright(static_cast<TDimension>(w), static_cast<TDimension>(h));
  ColPartition::LineSpacingBlocks(bleft, tright, kResolution, &parts, &used, &completed, &to_blocks);
  lines.push_back("counts " + N(completed.length()) + " " + N(to_blocks.length()) + " " + N(used.length()));
  tesseract::BLOCK_IT bit(&completed);
  for (bit.mark_cycle_pt(); !bit.cycled_list(); bit.forward()) {
    lines.push_back("K " + box_text(bit.data()->pdblk.bounding_box()));
  }
  tesseract::TO_BLOCK_IT tit(&to_blocks);
  for (tit.mark_cycle_pt(); !tit.cycled_list(); tit.forward()) {
    tesseract::TO_BLOCK *tb = tit.data();
    lines.push_back("T " + N(tb->blobs.length()) + " " + hex64(dbits(tb->line_size)) + " " +
                    hex64(dbits(tb->line_spacing)) + " " + hex64(dbits(tb->max_blob_size)));
  }
  ColPartition_IT uit(&used);
  ColPartition *prev = nullptr;
  int index = 0;
  for (uit.mark_cycle_pt(); !uit.cycled_list(); uit.forward(), ++index) {
    ColPartition *p = uit.data();
    lines.push_back(part_text(p));
    if (prev != nullptr) {
      lines.push_back("Q " + N(index) + " se=" + B(prev->SpacingEqual(p->bottom_spacing(), kResolution)) +
                      " sps=" + B(prev->SpacingsEqual(*p, kResolution)) +
                      " sos=" + B(prev->SummedSpacingOK(*p, p->bottom_spacing(), kResolution)) +
                      " bm=" + N(prev->BottomSpacingMargin(kResolution)));
    }
    prev = p;
  }
}

// Section sets: ColPartitionSet and its public methods on the partitions of the boxes.
void section_sets(Lines &lines, const std::vector<TBOX> &boxes, int w, int h) {
  WidthCallback cb = [](int width) { return width > 60; };
  ColPartition_LIST a_list;
  fill_parts(boxes, 0, 40, &a_list);
  ColPartitionSet *set = new ColPartitionSet(&a_list);
  lines.push_back("set cols=" + N(set->ColumnCount()) + " good=" + N(set->GoodColumnCount()) +
                  " empty=" + B(set->Empty()) + " bb=" + box_text(set->bounding_box()) +
                  " legal=" + B(set->LegalColumnCandidate()));
  int tw = 0;
  int ws = 0;
  int tg = 0;
  int gs = 0;
  set->AccumulateColumnWidthsAndGaps(&tw, &ws, &tg, &gs);
  lines.push_back("acc " + N(tw) + " " + N(ws) + " " + N(tg) + " " + N(gs));
  ColPartitionSet *good = set->Copy(true);
  ColPartitionSet *all = set->Copy(false);
  lines.push_back("copy " + N(good == nullptr ? -1 : good->ColumnCount()) + " " +
                  N(all == nullptr ? -1 : all->ColumnCount()));
  // The queries are boxes that start in a column of the set and end in that column or the next one
  // (SpanningType asserts first <= last, so arbitrary boxes are not valid input).
  int count = set->ColumnCount();
  for (int q = 0; q < 8 && count > 0; ++q) {
    int idx = q % count;
    int nxt = idx + 1 < count ? idx + 1 : idx;
    TBOX first_box = set->GetColumnByIndex(idx)->bounding_box();
    TBOX last_box = set->GetColumnByIndex(nxt)->bounding_box();
    int left = first_box.left();
    int right = (q % 2 == 0) ? first_box.right() : last_box.right();
    int height = std::min(first_box.height(), first_box.width());
    int y = first_box.bottom() + (first_box.top() - first_box.bottom()) / 2;
    int first = 0;
    int last = 0;
    int spanned = 0;
    ColumnSpanningType t = set->SpanningType(kResolution, left, right, height, y, left - 10, right + 10,
                                             &first, &last, &spanned);
    lines.push_back("span " + N(q) + " " + N(static_cast<int>(t)) + " " + N(first) + " " + N(last) + " " +
                    N(spanned));
    ColPartition *c = set->ColumnContaining(left, y);
    lines.push_back("cc " + N(q) + " " + (c == nullptr ? std::string("null") : box_text(c->bounding_box())));
  }
  ColPartition_LIST b_list;
  fill_parts(boxes, 40, 80, &b_list);
  ColPartitionSet *other = new ColPartitionSet(&b_list);
  lines.push_back("cmp compatible=" + B(set->CompatibleColumns(false, other, cb)) +
                  " unmatched=" + N(set->UnmatchedWidth(other)));
  // A set against itself: every column is found, so the loop ends and the result is true.
  lines.push_back("cmp self=" + B(set->CompatibleColumns(false, set, cb)));
  PartSetVector sets;
  ColPartition_LIST c1;
  fill_parts(boxes, 0, 40, &c1);
  ColPartitionSet *s1 = new ColPartitionSet(&c1);
  s1->AddToColumnSetsIfUnique(&sets, cb);
  lines.push_back("add1 " + N(sets.size()));
  ColPartition_LIST c2;
  fill_parts(boxes, 40, 80, &c2);
  ColPartitionSet *s2 = new ColPartitionSet(&c2);
  s2->AddToColumnSetsIfUnique(&sets, cb);
  lines.push_back("add2 " + N(sets.size()));
  ColPartition_LIST c3;
  fill_parts(boxes, 0, 30, &c3);
  ColPartitionSet *s3 = new ColPartitionSet(&c3);
  s3->AddToColumnSetsIfUnique(&sets, cb);
  lines.push_back("add3 " + N(sets.size()));
  for (size_t i = 0; i < sets.size(); ++i) {
    lines.push_back("set " + N(static_cast<long long>(i)) + " good=" + N(sets[i]->GoodColumnCount()) +
                    " bb=" + box_text(sets[i]->bounding_box()));
  }
  ColPartition_LIST t_list;
  fill_parts(boxes, 10, 50, &t_list);
  ColPartitionSet *target = new ColPartitionSet(&t_list);
  target->ImproveColumnCandidate(cb, &sets);
  lines.push_back("improve good=" + N(target->GoodColumnCount()) + " cols=" + N(target->ColumnCount()) +
                  " bb=" + box_text(target->bounding_box()));
}

// Section working: ChangeWorkColumns twice (the second call matches the sets of the first),
// WorkingPartSet::AddPartition of the partitions 40 to 60, and ExtractCompletedBlocks of every
// working set. AddToWorkingSet is not run here: SetPartitionType gives the fake partitions text
// types, and a text block needs the outlines of real blobs (ASSERT_HOST in MoveBlobsToBlock).
void section_working(Lines &lines, const std::vector<TBOX> &boxes, int w, int h) {
  ICOORD bleft(0, 0);
  ICOORD tright(static_cast<TDimension>(w), static_cast<TDimension>(h));
  ColPartition_LIST col_src;
  fill_parts(boxes, 0, 40, &col_src);
  ColPartitionSet *columns = new ColPartitionSet(&col_src);
  ColPartition_LIST used;
  WorkingPartSet_LIST working;
  columns->ChangeWorkColumns(bleft, tright, kResolution, &used, &working);
  lines.push_back("sets " + N(working.length()));
  WorkingPartSet_IT wit(&working);
  for (wit.mark_cycle_pt(); !wit.cycled_list(); wit.forward()) {
    WorkingPartSet *ws = wit.data();
    lines.push_back("W col=" + (ws->column() == nullptr ? std::string("null") : box_text(ws->column()->bounding_box())));
  }
  ColPartition_LIST col_src2;
  fill_parts(boxes, 10, 50, &col_src2);
  ColPartitionSet *columns2 = new ColPartitionSet(&col_src2);
  columns2->ChangeWorkColumns(bleft, tright, kResolution, &used, &working);
  lines.push_back("sets2 " + N(working.length()));
  wit.move_to_first();
  for (wit.mark_cycle_pt(); !wit.cycled_list(); wit.forward()) {
    WorkingPartSet *ws = wit.data();
    lines.push_back("W2 col=" + (ws->column() == nullptr ? std::string("null") : box_text(ws->column()->bounding_box())));
  }
  // Three working sets made directly with the constructor, so that the AddPartition and MakeBlocks
  // checks do not depend on ChangeWorkColumns making sets for this input.
  WorkingPartSet_LIST direct;
  WorkingPartSet_IT dit(&direct);
  for (size_t c = 0; c < 3 && c < boxes.size(); ++c) {
    dit.add_to_end(new WorkingPartSet(make_part(boxes[c])));
  }
  lines.push_back("direct " + N(direct.length()));
  // The partitions 40 to 60 go into the working sets round-robin with WorkingPartSet::AddPartition.
  std::vector<WorkingPartSet *> sets;
  dit.move_to_first();
  for (dit.mark_cycle_pt(); !dit.cycled_list(); dit.forward()) {
    sets.push_back(dit.data());
  }
  // AddPartition takes ownership of the partition, so each one is made here and not kept in a
  // second list (that would free it twice).
  if (!sets.empty()) {
    for (size_t i = 40, k = 0; i < 60 && i < boxes.size(); ++i, ++k) {
      sets[k % sets.size()]->AddPartition(make_part(boxes[i]));
    }
  }
  dit.move_to_first();
  for (dit.mark_cycle_pt(); !dit.cycled_list(); dit.forward()) {
    WorkingPartSet *ws = dit.data();
    tesseract::BLOCK_LIST blocks;
    tesseract::TO_BLOCK_LIST to_blocks;
    ws->ExtractCompletedBlocks(bleft, tright, kResolution, &used, &blocks, &to_blocks);
    lines.push_back("X blocks=" + N(blocks.length()) + " to=" + N(to_blocks.length()));
    tesseract::BLOCK_IT bit(&blocks);
    for (bit.mark_cycle_pt(); !bit.cycled_list(); bit.forward()) {
      lines.push_back("XK " + box_text(bit.data()->pdblk.bounding_box()));
    }
  }
}

void run_image(std::ostream &out, const std::string &key, int w, int h, tesseract::BLOBNBOX_LIST *list) {
  std::vector<TBOX> boxes = first_boxes(list);
  out << "I " << key << ' ' << w << ' ' << h << '\n';
  Lines lines;
  section_parts(lines, boxes);
  emit(out, "parts", lines);
  lines.clear();
  section_blocks(lines, boxes, w, h);
  emit(out, "blocks", lines);
  lines.clear();
  section_sets(lines, boxes, w, h);
  emit(out, "sets", lines);
  lines.clear();
  section_working(lines, boxes, w, h);
  emit(out, "working", lines);
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  g_full = std::getenv("M48_FULL") != nullptr;
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir);
  std::ofstream out(out_dir / "m48-expected.txt");
  int images = 0;
  for (int id = 0; id < 3; ++id) {
    int w = 0;
    int h = 0;
    tesseract::BLOBNBOX_LIST list;
    make_synthetic(id, w, h, &list);
    run_image(out, "synthetic/" + N(id), w, h, &list);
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
  for (const std::string &name : names) {
    Pix *bin = pixRead((binarize / name).string().c_str());
    if (bin == nullptr || pixGetDepth(bin) != 1) {
      std::cerr << "cannot read " << name << '\n';
      return 1;
    }
    tesseract::BLOBNBOX_LIST list;
    corpus_blobs(bin, pixGetWidth(bin), pixGetHeight(bin), &list);
    run_image(out, "binarize/" + name, pixGetWidth(bin), pixGetHeight(bin), &list);
    ++images;
  }
  out << "END " << images << '\n';
  return 0;
}
