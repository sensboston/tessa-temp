// Native oracle for blkocc.cpp, underlin.cpp, fpchop.cpp and sortflts.cpp at the pinned Tesseract
// revision. Corpus input is the same set of method-0 binarized pages used by tests/native/werd:
// block_edges extracts real upstream C_OUTLINEs, then C_BLOB::ConstructBlobsFromOutlines supplies
// the inputs to the textord functions. Synthetic outline-backed words cover underlines, overlines,
// descenders and a glyph touching the baseline. Direct fpchop cases additionally record fragment
// direction bits and resulting-outline start/length/step hashes. The underline-restoration path
// remains written in full.
//
// Usage: harness BINARIZE_DIR OUT_DIR

#include "blkocc.h"
#include "blobbox.h"
#include "coutln.h"
#include "fpchop.h"
#include "image.h"
#include "mod128.h"
#include "pdblock.h"
#include "scanedg.h"
#include "sortflts.h"
#include "stepblob.h"
#include "underlin.h"
// Compile the pinned implementation into this translation unit so the harness can invoke its
// file-local fixed_chop_coutline/fixed_split_coutline/fixed_chop_cblob helpers directly.
#include "fpchop.cpp"

#include <allheaders.h>

#include <algorithm>
#include <array>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <csignal>
#include <execinfo.h>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <sstream>
#include <stdexcept>
#include <string>
#include <unordered_map>
#include <utility>
#include <vector>

using namespace tesseract;
namespace fs = std::filesystem;

namespace {

uint32_t fbits(float value) {
  uint32_t bits;
  std::memcpy(&bits, &value, sizeof(bits));
  return bits;
}

std::string hex32(uint32_t value) {
  char buf[16];
  std::snprintf(buf, sizeof(buf), "%08x", value);
  return buf;
}

std::string hex64(uint64_t value) {
  char buf[24];
  std::snprintf(buf, sizeof(buf), "%016llx", static_cast<unsigned long long>(value));
  return buf;
}

std::string number(long long value) {
  return std::to_string(value);
}

std::string box_text(const TBOX &box) {
  return number(box.left()) + "," + number(box.bottom()) + "," + number(box.right()) + "," +
         number(box.top());
}

// Include each chain-code step and every child outline. These lines are intentionally verbose:
// the underline restoration oracle must expose the exact geometry, not just a digest or bbox.
void append_outline(std::ostringstream &out, C_OUTLINE *outline) {
  TBOX box = outline->bounding_box();
  out << "{" << outline->start_pos().x() << "," << outline->start_pos().y() << ";"
      << box_text(box) << ";" << (outline->flag(COUT_INVERSE) ? 1 : 0) << ";"
      << outline->pathlength() << ":";
  for (int i = 0; i < outline->pathlength(); ++i) {
    if (i != 0) {
      out << ",";
    }
    out << outline->chain_code(i);
  }
  C_OUTLINE_IT child_it(outline->child());
  int children = 0;
  for (child_it.mark_cycle_pt(); !child_it.cycled_list(); child_it.forward()) {
    ++children;
  }
  out << ";" << children;
  for (child_it.mark_cycle_pt(); !child_it.cycled_list(); child_it.forward()) {
    append_outline(out, child_it.data());
  }
  out << "}";
}

std::string full_blob_text(C_BLOB *blob) {
  std::ostringstream out;
  TBOX box = blob->bounding_box();
  out << box_text(box) << " area=" << blob->area() << " perimeter=" << blob->perimeter()
      << " outer=" << blob->outer_area() << " outlines=";
  C_OUTLINE_IT it(blob->out_list());
  out << blob->out_list()->length();
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    append_outline(out, it.data());
  }
  return out.str();
}

C_OUTLINE *rectangle(int left, int bottom, int right, int top) {
  std::vector<DIR128> steps;
  steps.reserve(static_cast<size_t>(2 * ((right - left) + (top - bottom))));
  // C_OUTLINE's compact chain codes are left=0, down=1, right=2, up=3.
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
  return new C_OUTLINE(ICOORD(left, bottom), steps.data(), static_cast<int16_t>(steps.size()));
}

using Rect = std::array<int, 4>; // left, bottom, right, top

C_BLOB *make_blob(const std::vector<Rect> &rectangles) {
  C_OUTLINE_LIST outlines;
  C_OUTLINE_IT it(&outlines);
  for (const Rect &r : rectangles) {
    it.add_to_end(rectangle(r[0], r[1], r[2], r[3]));
  }
  return new C_BLOB(&outlines);
}

const std::vector<Rect> &underlined_word_rectangles() {
  static const std::vector<Rect> rectangles = {
      {0, -3, 31, -1}, {3, 1, 8, 10}, {12, 1, 17, 10}, {21, 1, 26, 10},
  };
  return rectangles;
}

QSPLINE constant_baseline(int left, int right, double y) {
  int32_t starts[2] = {left, right};
  double coefficients[3] = {0.0, 0.0, y};
  return QSPLINE(1, starts, coefficients);
}

void run_synthetic_geometry(std::ostream &blkocc, std::ostream &underlin) {
  struct Scenario {
    const char *name;
    std::vector<Rect> rectangles;
    int baseline;
    int xheight;
  };
  const std::vector<Scenario> scenarios = {
      {"underline_word", underlined_word_rectangles(), 0, 10},
      {"plain_word", {{3, 1, 8, 10}, {12, 1, 17, 10}, {21, 1, 26, 10}}, 0, 10},
      {"overline_word", {{0, 12, 31, 14}, {3, 1, 8, 10}, {12, 1, 17, 10}, {21, 1, 26, 10}}, 0, 10},
      {"descender_word", {{3, 1, 8, 10}, {12, -5, 17, 10}, {21, 1, 26, 10}}, 0, 10},
      {"touching_baseline", {{5, 0, 15, 10}}, 0, 10},
  };

  blkocc << "SYNTHETIC " << scenarios.size() << '\n';
  underlin << "SYNTHETIC " << scenarios.size() << '\n';
  for (const Scenario &scenario : scenarios) {
    C_BLOB *blob = make_blob(scenario.rectangles);
    TBOX box = blob->bounding_box();
    blkocc << "G " << scenario.name << ' ' << box_text(box) << ' ' << scenario.baseline << ' '
           << scenario.xheight << ' '
           << (test_underline(false, blob, scenario.baseline, scenario.xheight) ? 1 : 0) << '\n';

    BLOBNBOX blob_box(blob);
    QSPLINE baseline = constant_baseline(box.left() - 1, box.right() + 1, scenario.baseline);
    ICOORDELT_LIST chop_cells;
    find_underlined_blobs(&blob_box, &baseline, static_cast<float>(scenario.xheight), 0.0f, &chop_cells);
    ICOORDELT_IT cell_it(&chop_cells);
    underlin << "P " << scenario.name << ' ' << hex32(fbits(static_cast<float>(scenario.xheight))) << ' '
             << hex32(fbits(0.0f)) << ' ' << chop_cells.length();
    for (cell_it.mark_cycle_pt(); !cell_it.cycled_list(); cell_it.forward()) {
      underlin << ' ' << cell_it.data()->x() << ',' << cell_it.data()->y();
    }
    underlin << '\n';
    delete blob;
  }
}

void run_row_selection(std::ostream &out) {
  C_BLOB *blob = make_blob(underlined_word_rectangles());
  BLOBNBOX candidate(blob);
  TO_ROW_LIST rows;
  TO_ROW_IT row_it(&rows);
  std::vector<TO_ROW *> row_ptrs;
  const double baselines[] = {20.0, 0.0, -20.0};
  for (double y : baselines) {
    TO_ROW *row = new TO_ROW();
    row->baseline = constant_baseline(-5, 35, y);
    row->xheight = 10.0f;
    row->ascrise = 2.0f;
    row->descdrop = 2.0f;
    row_ptrs.push_back(row);
    row_it.add_to_end(row);
  }
  TO_ROW *selected = most_overlapping_row(&rows, &candidate);
  int index = -1;
  for (size_t i = 0; i < row_ptrs.size(); ++i) {
    if (row_ptrs[i] == selected) {
      index = static_cast<int>(i);
      break;
    }
  }
  out << "ROWSEL underline_word " << index << '\n';
  delete blob;

  TO_ROW_LIST empty_rows;
  C_BLOB *empty_candidate_blob = make_blob(underlined_word_rectangles());
  BLOBNBOX empty_candidate(empty_candidate_blob);
  out << "ROWSEL empty " << (most_overlapping_row(&empty_rows, &empty_candidate) == nullptr ? -1 : 0)
      << '\n';
  delete empty_candidate_blob;
}

void dump_blob_list(std::ostream &out, const char *label, BLOBNBOX_LIST *list) {
  BLOBNBOX_IT it(list);
  int index = 0;
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    BLOBNBOX *box = it.data();
    out << label << ' ' << index++ << ' ' << full_blob_text(box->cblob()) << '\n';
  }
  out << label << "_COUNT " << index << '\n';
}

void run_restore(std::ostream &out) {
  {
    TO_BLOCK block;
    BLOBNBOX_IT underline_it(&block.underlines);
    underline_it.add_to_end(new BLOBNBOX(make_blob(underlined_word_rectangles())));
    restore_underlined_blobs(&block);
    out << "RESTORE no_rows\n";
    dump_blob_list(out, "U", &block.underlines);
  }
  {
    TO_BLOCK block;
    TO_ROW *row = new TO_ROW();
    row->baseline = constant_baseline(-5, 35, 0.0);
    row->xheight = 10.0f;
    row->ascrise = 0.0f;
    row->descdrop = 0.0f;
    TO_ROW_IT row_it(block.get_rows());
    row_it.add_to_end(row);
    BLOBNBOX_IT underline_it(&block.underlines);
    underline_it.add_to_end(new BLOBNBOX(make_blob(underlined_word_rectangles())));

    restore_underlined_blobs(&block);
    out << "RESTORE one_row\n";
    dump_blob_list(out, "R", row->blob_list());
    dump_blob_list(out, "U", &block.underlines);
    // TO_ROW's list owns BLOBNBOX links, but those wrappers do not own their C_BLOBs.
    BLOBNBOX::clear_blobnboxes(row->blob_list());
  }
}

void run_sortflts(std::ostream &out) {
  struct Action {
    bool add;
    int key;
    float value;
  };
  const float negative_zero = -0.0f;
  const Action actions[] = {
      {true, 30, 3.0f},       {true, 20, -2.0f}, {true, 15, 1.5f},
      {true, 31, 3.0f},       {true, 1, 0.0f},   {true, 0, negative_zero},
      {false, 31, 0.0f},      {false, 99, 0.0f}, {true, 8, -1.0f},
      {false, 20, 0.0f},      {true, 21, -2.0f}, {false, 30, 0.0f},
  };
  SORTED_FLOATS values;
  std::vector<int> active_keys;
  for (size_t step = 0; step < sizeof(actions) / sizeof(actions[0]); ++step) {
    const Action &action = actions[step];
    if (action.add) {
      values.add(action.value, action.key);
      active_keys.push_back(action.key);
    } else {
      values.remove(action.key);
      auto key = std::find(active_keys.begin(), active_keys.end(), action.key);
      if (key != active_keys.end()) {
        active_keys.erase(key);
      }
    }
    out << "SORT " << step << ' ' << (action.add ? "add" : "remove") << ' ' << action.key << ' ';
    if (action.add) {
      out << hex32(fbits(action.value));
    } else {
      out << "--------";
    }
    out << ' ' << active_keys.size();
    for (size_t i = 0; i < active_keys.size(); ++i) {
      out << ' ' << hex32(fbits(values[static_cast<int32_t>(i)]));
    }
    out << '\n';
  }
}

#include "fpchop-cases.inc"

void trace_segv(int signal_number) {
  void *frames[48];
  const int frame_count = backtrace(frames, 48);
  std::cerr << "textord harness trapped SIGSEGV (" << signal_number << ")\n";
  backtrace_symbols_fd(frames, frame_count, 2);
  std::_Exit(128 + signal_number);
}

void run_image(std::ostream &blkocc, std::ostream &underlin, const std::string &key, Pix *pix) {
  const int width = pixGetWidth(pix);
  const int height = pixGetHeight(pix);
  PDBLK block(0, 0, static_cast<TDimension>(width), static_cast<TDimension>(height));
  C_OUTLINE_LIST outlines;
  C_OUTLINE_IT outline_it(&outlines);
  Image image(pix);
  block_edges(image, &block, &outline_it);
  const int outline_count = outlines.length();

  C_BLOB_LIST good_blobs;
  C_BLOB_LIST bad_blobs;
  C_BLOB_IT good_it(&good_blobs);
  C_BLOB_IT bad_it(&bad_blobs);
  C_BLOB::ConstructBlobsFromOutlines(true, &outlines, &good_it, &bad_it);

  std::vector<C_BLOB *> blobs;
  C_BLOB_IT blob_it(&good_blobs);
  for (blob_it.mark_cycle_pt(); !blob_it.cycled_list(); blob_it.forward()) {
    blobs.push_back(blob_it.data());
  }
  blob_it.set_to_list(&bad_blobs);
  for (blob_it.mark_cycle_pt(); !blob_it.cycled_list(); blob_it.forward()) {
    blobs.push_back(blob_it.data());
  }

  blkocc << "IMAGE " << key << ' ' << width << ' ' << height << ' ' << outline_count << ' '
         << blobs.size() << '\n';
  underlin << "IMAGE " << key << ' ' << width << ' ' << height << ' ' << outline_count << ' '
          << blobs.size() << '\n';
  for (size_t i = 0; i < blobs.size(); ++i) {
    C_BLOB *blob = blobs[i];
    const TBOX box = blob->bounding_box();
    const int blob_height = std::max(1, static_cast<int>(box.height()));
    const int first_baseline_delta = blob_height / 3;
    const int first_baseline = static_cast<int>(box.bottom()) + first_baseline_delta;
    const int first_xheight = std::max(1, blob_height - first_baseline_delta);
    const int second_baseline_delta = blob_height / 2;
    const int second_baseline = static_cast<int>(box.bottom()) + second_baseline_delta;
    const int second_xheight = std::max(1, blob_height - second_baseline_delta);
    const int baselines[] = {first_baseline, second_baseline};
    const int xheights[] = {first_xheight, second_xheight};
    for (int variant = 0; variant < 2; ++variant) {
      const short baseline = static_cast<short>(baselines[variant]);
      const short xheight = static_cast<short>(xheights[variant]);
      const bool result = test_underline(false, blob, baseline, xheight);
      blkocc << "C " << i << ' ' << variant << ' ' << box_text(box) << ' ' << baseline << ' '
             << xheight << ' ' << (result ? 1 : 0) << '\n';
    }

    const float xheight = static_cast<float>(first_xheight);
    const float offset = xheight * 0.1f;
    QSPLINE baseline = constant_baseline(static_cast<int>(box.left()) - 1,
                                         static_cast<int>(box.right()) + 1, first_baseline);
    BLOBNBOX blob_box(blob);
    ICOORDELT_LIST cells;
    find_underlined_blobs(&blob_box, &baseline, xheight, offset, &cells);
    ICOORDELT_IT cell_it(&cells);
    underlin << "F " << i << ' ' << box_text(box) << ' ' << first_baseline << ' '
             << hex32(fbits(xheight)) << ' ' << hex32(fbits(offset)) << ' ' << cells.length();
    for (cell_it.mark_cycle_pt(); !cell_it.cycled_list(); cell_it.forward()) {
      underlin << ' ' << cell_it.data()->x() << ',' << cell_it.data()->y();
    }
    underlin << '\n';
  }
}

} // namespace

int main(int argc, char **argv) {
  std::signal(SIGSEGV, trace_segv);
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  const fs::path binarize = argv[1];
  const fs::path out_dir = argv[2];
  fs::create_directories(out_dir);
  std::ofstream blkocc(out_dir / "blkocc-expected.txt");
  std::ofstream underlin(out_dir / "underlin-expected.txt");
  std::ofstream sortflts(out_dir / "sortflts-expected.txt");
  std::ofstream fpchop(out_dir / "fpchop-expected.txt");
  if (!blkocc || !underlin || !sortflts || !fpchop) {
    std::cerr << "cannot create textord reference output files\n";
    return 1;
  }

  run_synthetic_geometry(blkocc, underlin);
  run_row_selection(underlin);
  run_restore(underlin);
  run_sortflts(sortflts);
  run_fpchop_cases(fpchop);

  std::vector<std::string> names;
  for (const auto &entry : fs::directory_iterator(binarize)) {
    const std::string name = entry.path().filename().string();
    if (entry.is_regular_file() && entry.path().extension() == ".pnm" &&
        name.rfind("rect__", 0) != 0 && name.size() > 7 &&
        name.compare(name.size() - 7, 7, "__0.pnm") == 0) {
      names.push_back(name);
    }
  }
  std::sort(names.begin(), names.end());
  size_t image_count = 0;
  for (const std::string &name : names) {
    Pix *pix = pixRead((binarize / name).string().c_str());
    if (pix == nullptr || pixGetDepth(pix) != 1) {
      std::cerr << "cannot read binarized image " << name << '\n';
      pixDestroy(&pix);
      return 1;
    }
    run_image(blkocc, underlin, "binarize/" + name, pix);
    pixDestroy(&pix);
    ++image_count;
  }
  blkocc << "END " << image_count << '\n';
  underlin << "END " << image_count << '\n';
  sortflts << "END\n";
  std::cerr << "textord images: " << image_count << '\n';
  return image_count == 15 ? 0 : 2;
}
