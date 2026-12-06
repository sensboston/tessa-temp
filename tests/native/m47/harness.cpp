// Native reference for M4.7's executable paths: textord/ccnontextdetect and
// textord/textlineprojection. EquationDetectBase has only an abstract contract and a debug drawing
// helper in 5.5.5, so it has no non-debug runtime result to dump. This harness exercises the real
// non-text detector, the projection image,
// EvaluateBox, BoxOutOfHTextline, DistanceOfBoxFromBox and MoveNonTextlineBlobs.
//
// Usage: harness BINARIZE_DIR OUT_DIR
//
// BINARIZE_DIR contains the method-0 binarized corpus pages made by
// tools/reference/120-thresholding-image-references.sh. The three deterministic synthetic inputs
// exercise sparse components, dense small-component neighbourhoods and a photo mask. For corpus
// pages, the blobs are from Textord::find_components on the full-page block. The harness assigns
// deterministic neighbour and flow flags so the tested inputs do not depend on the separate
// StrokeWidth milestone.
//
// Each case records the binary non-text mask hash and post-filter blob state, then the 8-bit
// projection hash, every medium/large blob's box score, out-of-line result and horizontal/vertical
// distance to the next box, and the blobs moved by MoveNonTextlineBlobs. The managed differential
// test rebuilds every input from the same binarized pages and synthetic layouts.

#include "blobbox.h"
#include "ccnontextdetect.h"
#include "ccstruct.h"
#include "image.h"
#include "ocrblock.h"
#include "points.h"
#include "rect.h"
#include "textlineprojection.h"
#include "textord.h"
#include "tovars.h"

#include <allheaders.h>

#include <algorithm>
#include <array>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>
#include <unordered_map>
#include <vector>

using namespace tesseract;
namespace fs = std::filesystem;

namespace {
using BLOBNBOX = tesseract::BLOBNBOX;
using BLOBNBOX_IT = tesseract::BLOBNBOX_IT;
using BLOBNBOX_LIST = tesseract::BLOBNBOX_LIST;
using TO_BLOCK = tesseract::TO_BLOCK;

constexpr uint64_t kBasis = UINT64_C(14695981039346656037);
constexpr uint64_t kPrime = UINT64_C(1099511628211);

void mix(uint64_t &hash, int64_t value) {
  hash ^= static_cast<uint64_t>(value);
  hash *= kPrime;
}

std::string hex64(uint64_t value) {
  char buffer[24];
  snprintf(buffer, sizeof(buffer), "%016llx", static_cast<unsigned long long>(value));
  return buffer;
}

std::string number(long long value) {
  return std::to_string(value);
}

std::string box_text(const TBOX &box) {
  return number(box.left()) + "," + number(box.bottom()) + "," + number(box.right()) + "," +
         number(box.top());
}

TBOX make_box(int left, int bottom, int right, int top) {
  return TBOX(static_cast<TDimension>(left), static_cast<TDimension>(bottom),
              static_cast<TDimension>(right), static_cast<TDimension>(top));
}

std::vector<BLOBNBOX *> list_to_vector(BLOBNBOX_LIST *list) {
  std::vector<BLOBNBOX *> result;
  BLOBNBOX_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    result.push_back(it.data());
  }
  return result;
}

std::vector<BLOBNBOX *> collect_all(TO_BLOCK *block) {
  std::vector<BLOBNBOX *> result;
  for (BLOBNBOX *blob : list_to_vector(&block->small_blobs)) result.push_back(blob);
  for (BLOBNBOX *blob : list_to_vector(&block->noise_blobs)) result.push_back(blob);
  for (BLOBNBOX *blob : list_to_vector(&block->blobs)) result.push_back(blob);
  for (BLOBNBOX *blob : list_to_vector(&block->large_blobs)) result.push_back(blob);
  return result;
}

std::vector<BLOBNBOX *> collect_projection_blobs(TO_BLOCK *block) {
  std::vector<BLOBNBOX *> result = list_to_vector(&block->blobs);
  std::vector<BLOBNBOX *> large = list_to_vector(&block->large_blobs);
  result.insert(result.end(), large.begin(), large.end());
  return result;
}

BLOBNBOX *make_blob(const TBOX &box) {
  return new BLOBNBOX(C_BLOB::FakeBlob(box));
}

void append_blob(BLOBNBOX_LIST *list, const TBOX &box) {
  BLOBNBOX_IT it(list);
  it.add_to_end(make_blob(box));
}

void make_synthetic(const std::string &name, int &width, int &height, TO_BLOCK *block) {
  if (name == "synthetic/sparse") {
    width = 400;
    height = 300;
    for (int i = 0; i < 16; ++i) {
      int left = 20 + (i % 8) * 42;
      int bottom = 25 + (i / 8) * 70;
      append_blob(&block->small_blobs, make_box(left, bottom, left + 4, bottom + 5));
    }
    for (int i = 0; i < 8; ++i) {
      int left = 28 + (i % 4) * 82;
      int bottom = 185 + (i / 4) * 38;
      append_blob(&block->noise_blobs, make_box(left, bottom, left + 2, bottom + 3));
    }
    for (int i = 0; i < 12; ++i) {
      int left = 24 + (i % 6) * 58;
      int bottom = 70 + (i / 6) * 105;
      append_blob(&block->blobs, make_box(left, bottom, left + 24 + i % 4, bottom + 28));
    }
    for (int i = 0; i < 3; ++i) {
      int left = 75 + i * 105;
      append_blob(&block->large_blobs, make_box(left, 230, left + 70, 288));
    }
    return;
  }

  width = 500;
  height = 400;
  for (int gy = 0; gy < 3; ++gy) {
    for (int gx = 0; gx < 3; ++gx) {
      for (int j = 0; j < 6; ++j) {
        int left = 105 + gx * 50 + (j % 3) * 7;
        int bottom = 105 + gy * 50 + (j / 3) * 8;
        BLOBNBOX_LIST *list = j % 3 == 0 ? &block->noise_blobs : &block->small_blobs;
        append_blob(list, make_box(left, bottom, left + 3, bottom + 3));
      }
    }
  }
  for (int i = 0; i < 8; ++i) {
    int left = 116 + (i % 4) * 38;
    int bottom = 118 + (i / 4) * 58;
    append_blob(&block->blobs, make_box(left, bottom, left + 30, bottom + 34));
  }
  append_blob(&block->large_blobs, make_box(95, 92, 244, 246));
  append_blob(&block->large_blobs, make_box(260, 210, 332, 284));
}

// Sets deterministic good-neighbour flags for the non-text detector input.
void prepare_nontext_state(TO_BLOCK *block, int width) {
  std::vector<BLOBNBOX *> blobs = collect_all(block);
  for (BLOBNBOX *blob : blobs) {
    blob->ClearNeighbours();
    blob->set_horz_possible(false);
    blob->set_vert_possible(false);
    blob->set_left_rule(0);
    blob->set_right_rule(width);
  }
  for (size_t i = 0; i + 1 < blobs.size(); i += 2) {
    bool good = i % 4 == 0;
    blobs[i]->set_neighbour(BND_RIGHT, blobs[i + 1], good);
    blobs[i + 1]->set_neighbour(BND_LEFT, blobs[i], good);
  }
  for (size_t i = 0; i + 2 < blobs.size(); i += 4) {
    bool good = i % 8 == 0;
    blobs[i]->set_neighbour(BND_ABOVE, blobs[i + 2], good);
    blobs[i + 2]->set_neighbour(BND_BELOW, blobs[i], good);
  }
}

// Sets deterministic orientation, neighbour and tab-rule state for projection inputs.
void prepare_projection_state(TO_BLOCK *block, int width) {
  std::vector<BLOBNBOX *> blobs = collect_projection_blobs(block);
  for (size_t i = 0; i < blobs.size(); ++i) {
    BLOBNBOX *blob = blobs[i];
    blob->ClearNeighbours();
    int state = static_cast<int>(i % 4);
    blob->set_horz_possible(state == 0 || state == 2);
    blob->set_vert_possible(state == 1 || state == 2);
    blob->set_left_rule(0);
    blob->set_right_rule(width);
  }
  for (size_t i = 0; i + 1 < blobs.size(); i += 2) {
    bool good = i % 4 == 0;
    blobs[i]->set_neighbour(BND_RIGHT, blobs[i + 1], good);
    blobs[i + 1]->set_neighbour(BND_LEFT, blobs[i], good);
  }
  for (size_t i = 0; i + 2 < blobs.size(); i += 3) {
    bool good = i % 6 == 0;
    blobs[i]->set_neighbour(BND_ABOVE, blobs[i + 2], good);
    blobs[i + 2]->set_neighbour(BND_BELOW, blobs[i], good);
  }
}

int photo_mode(const std::string &name, int page_index) {
  if (name == "synthetic/sparse" || name == "synthetic/dense") return 0;
  if (name == "synthetic/photo") return 2;
  return page_index % 3;
}

Image make_photo_map(int width, int height, int mode) {
  Image pix = pixCreate(width, height, 1);
  if (mode == 1) {
    int left = width / 4;
    int top = height / 4;
    int rect_width = std::max(1, width / 8);
    int rect_height = std::max(1, height / 8);
    pixRasterop(pix, left, top, rect_width, rect_height, PIX_SET, nullptr, 0, 0);
  } else if (mode == 2) {
    int left = width / 5;
    int top = height / 5;
    int right = 4 * width / 5;
    int bottom = 4 * height / 5;
    pixRasterop(pix, left, top, right - left, bottom - top, PIX_SET, nullptr, 0, 0);
  }
  return pix;
}

int id_of(const std::unordered_map<const BLOBNBOX *, int> &ids, const BLOBNBOX *blob) {
  if (blob == nullptr) return -1;
  auto it = ids.find(blob);
  return it == ids.end() ? -2 : it->second;
}

uint64_t pix_hash(Image pix) {
  uint64_t hash = kBasis;
  for (int y = 0; y < pixGetHeight(pix); ++y) {
    for (int x = 0; x < pixGetWidth(pix); ++x) {
      l_uint32 value = 0;
      pixGetPixel(pix, x, y, &value);
      mix(hash, value);
    }
  }
  return hash;
}

std::string category_of(TO_BLOCK *block, const BLOBNBOX *target) {
  for (BLOBNBOX *blob : list_to_vector(&block->noise_blobs)) if (blob == target) return "noise";
  for (BLOBNBOX *blob : list_to_vector(&block->small_blobs)) if (blob == target) return "small";
  for (BLOBNBOX *blob : list_to_vector(&block->blobs)) if (blob == target) return "medium";
  for (BLOBNBOX *blob : list_to_vector(&block->large_blobs)) if (blob == target) return "large";
  return "gone";
}

void emit_blob_state(std::ostream &out, TO_BLOCK *block, const std::vector<BLOBNBOX *> &original,
                     const std::vector<TBOX> &original_boxes,
                     const std::vector<std::array<int, BND_COUNT>> &original_neighbours,
                     const std::unordered_map<const BLOBNBOX *, int> &ids) {
  for (size_t i = 0; i < original.size(); ++i) {
    BLOBNBOX *blob = original[i];
    std::string category = category_of(block, blob);
    bool still_listed = category != "gone";
    // CCNonTextDetect's local dead_blobs list destroys removed BLOBNBOX objects on return.
    // Use the captured input box/neighbours for those IDs, and encode the known post-remove_cblob
    // state without dereferencing a freed native object.
    bool has_cblob = still_listed && blob->cblob() != nullptr;
    out << "B " << i << ' ' << category << ' ' << has_cblob << ' ' << box_text(original_boxes[i]);
    if (still_listed) {
      for (int direction = 0; direction < BND_COUNT; ++direction) {
        out << ' ' << id_of(ids, blob->neighbour(static_cast<BlobNeighbourDir>(direction)));
      }
    } else {
      for (int neighbour : original_neighbours[i]) {
        out << ' ' << neighbour;
      }
    }
    out << '\n';
  }
}

void emit_projection(std::ostream &out, TO_BLOCK *block, int width, int height, Image nontext_map,
                     const std::unordered_map<const BLOBNBOX *, int> &ids) {
  prepare_projection_state(block, width);
  TextlineProjection projection(300);
  const FCOORD rotation(1.0f, 0.0f);
  projection.ConstructProjection(block, rotation, nontext_map);
  int projection_width = pixGetWidth(projection.pix_);
  int projection_height = pixGetHeight(projection.pix_);
  out << "PROJ " << projection_width << ' ' << projection_height << ' ' << projection.scale_factor_ << ' '
      << projection.x_origin_ << ' ' << projection.y_origin_ << ' ' << hex64(pix_hash(projection.pix_)) << '\n';

  std::vector<BLOBNBOX *> blobs = collect_projection_blobs(block);
  for (size_t i = 0; i < blobs.size(); ++i) {
    BLOBNBOX *blob = blobs[i];
    TBOX box = blob->bounding_box();
    TBOX other = i + 1 < blobs.size() ? blobs[i + 1]->bounding_box() : box;
    int value = projection.EvaluateBox(box, nullptr, false);
    bool outside = projection.BoxOutOfHTextline(box, nullptr, false);
    int horizontal_distance = projection.DistanceOfBoxFromBox(box, other, true, nullptr, false);
    int vertical_distance = projection.DistanceOfBoxFromBox(box, other, false, nullptr, false);
    out << "M " << id_of(ids, blob) << ' ' << box_text(box) << ' ' << value << ' ' << outside << ' '
        << horizontal_distance << ' ' << vertical_distance << '\n';
  }

  std::vector<BLOBNBOX *> medium_before = list_to_vector(&block->blobs);
  std::vector<BLOBNBOX *> small_before = list_to_vector(&block->small_blobs);
  projection.MoveNonTextlineBlobs(&block->blobs, &block->noise_blobs);
  projection.MoveNonTextlineBlobs(&block->small_blobs, &block->noise_blobs);
  std::vector<int> moved_medium;
  std::vector<int> moved_small;
  std::vector<BLOBNBOX *> medium_after = list_to_vector(&block->blobs);
  std::vector<BLOBNBOX *> small_after = list_to_vector(&block->small_blobs);
  for (BLOBNBOX *blob : medium_before) {
    if (std::find(medium_after.begin(), medium_after.end(), blob) == medium_after.end()) {
      moved_medium.push_back(id_of(ids, blob));
    }
  }
  for (BLOBNBOX *blob : small_before) {
    if (std::find(small_after.begin(), small_after.end(), blob) == small_after.end()) {
      moved_small.push_back(id_of(ids, blob));
    }
  }
  out << "MOVE " << moved_medium.size();
  for (int id : moved_medium) out << ' ' << id;
  out << ' ' << moved_small.size();
  for (int id : moved_small) out << ' ' << id;
  out << '\n';
}

void run_case(std::ostream &out, const std::string &name, int width, int height, TO_BLOCK *block,
              int mode) {
  std::vector<BLOBNBOX *> original = collect_all(block);
  std::unordered_map<const BLOBNBOX *, int> ids;
  for (size_t i = 0; i < original.size(); ++i) ids[original[i]] = static_cast<int>(i);
  prepare_nontext_state(block, width);
  std::vector<TBOX> original_boxes;
  std::vector<std::array<int, BND_COUNT>> original_neighbours;
  original_boxes.reserve(original.size());
  original_neighbours.reserve(original.size());
  for (BLOBNBOX *blob : original) {
    original_boxes.push_back(blob->bounding_box());
    std::array<int, BND_COUNT> neighbours{};
    for (int direction = 0; direction < BND_COUNT; ++direction) {
      neighbours[direction] = id_of(ids, blob->neighbour(static_cast<BlobNeighbourDir>(direction)));
    }
    original_neighbours.push_back(neighbours);
  }
  Image photo_map = make_photo_map(width, height, mode);
  CCNonTextDetect detector(50, ICOORD(0, 0), ICOORD(static_cast<TDimension>(width), static_cast<TDimension>(height)));
  Image nontext_mask = detector.ComputeNonTextMask(false, photo_map, block);

  out << "CASE " << name << ' ' << width << ' ' << height << ' ' << original.size() << ' ' << mode << '\n';
  out << "CCMASK " << pixGetWidth(nontext_mask) << ' ' << pixGetHeight(nontext_mask) << ' '
      << hex64(pix_hash(nontext_mask)) << '\n';
  emit_blob_state(out, block, original, original_boxes, original_neighbours, ids);
  emit_projection(out, block, width, height, nontext_mask, ids);
  out << "ENDCASE\n";
}

void run_corpus_case(std::ostream &out, const std::string &name, const fs::path &path, int page_index) {
  Pix *bin = pixRead(path.string().c_str());
  if (bin == nullptr || pixGetDepth(bin) != 1) {
    std::cerr << "cannot read 1 bpp input " << path << '\n';
    std::exit(2);
  }
  int width = pixGetWidth(bin);
  int height = pixGetHeight(bin);
  if (width > INT16_MAX || height > INT16_MAX) {
    std::cerr << "input too large " << name << '\n';
    std::exit(2);
  }
  CCStruct cc;
  Textord textord(&cc);
  tesseract::BLOCK_LIST blocks;
  tesseract::BLOCK_IT block_it(&blocks);
  block_it.add_to_end(new tesseract::BLOCK("", true, 0, 0, 0, 0, static_cast<TDimension>(width),
                                           static_cast<TDimension>(height)));
  tesseract::TO_BLOCK_LIST to_blocks;
  textord.find_components(bin, &blocks, &to_blocks);
  tesseract::TO_BLOCK_IT to_block_it(&to_blocks);
  if (to_block_it.empty()) {
    std::cerr << "find_components returned no block for " << name << '\n';
    std::exit(2);
  }
  run_case(out, name, width, height, to_block_it.data(), photo_mode(name, page_index));
  pixDestroy(&bin);
}

}  // namespace

// The stages reached only by TextordPage are redirected with --wrap. The harness uses
// find_components directly and never calls these stages.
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

int main(int argc, char **argv) {
  if (argc != 3) {
    std::cerr << "usage: harness BINARIZE_DIR OUT_DIR\n";
    return 1;
  }
  fs::path binarize = argv[1];
  fs::path out_dir = argv[2];
  fs::create_directories(out_dir);
  std::ofstream out(out_dir / "m47-expected.txt");
  if (!out) {
    std::cerr << "cannot create m47-expected.txt\n";
    return 1;
  }
  out << "M47 1\n";

  int cases = 0;
  for (const std::string &name : {"synthetic/sparse", "synthetic/dense", "synthetic/photo"}) {
    int width = 0;
    int height = 0;
    TO_BLOCK block;
    make_synthetic(name, width, height, &block);
    run_case(out, name, width, height, &block, photo_mode(name, 0));
    ++cases;
  }

  std::vector<std::string> names;
  if (fs::exists(binarize)) {
    for (const auto &entry : fs::directory_iterator(binarize)) {
      std::string name = entry.path().filename().string();
      if (entry.is_regular_file() && entry.path().extension() == ".pnm" &&
          name.rfind("pages__", 0) == 0 && name.size() > 7 &&
          name.compare(name.size() - 7, 7, "__0.pnm") == 0) {
        names.push_back(name);
      }
    }
  }
  std::sort(names.begin(), names.end());
  int page_index = 0;
  for (const std::string &name : names) {
    run_corpus_case(out, "binarize/" + name, binarize / name, page_index++);
    ++cases;
  }
  if (page_index != 7) {
    std::cerr << "expected 7 corpus pages, found " << page_index << '\n';
    return 2;
  }
  out << "END " << cases << '\n';
  std::cerr << "M47 cases: " << cases << '\n';
  return 0;
}
