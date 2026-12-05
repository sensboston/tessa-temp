// Native reference harness for the fixed-pitch analysis in textord/topitch.cpp,
// textord/pithsync.cpp and textord/pitsync1.cpp. It invokes the pinned upstream implementation.
//
// The scenarios use real outline-backed C_BLOBs and the same explicit TO_ROW/TO_BLOCK state on
// the managed side. Records contain row decisions, pitch/spacing fields and all resulting cells.

#include "blobbox.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "pdblock.h"
#include "pithsync.h"
#include "pitsync1.h"
#include "polyblk.h"
#include "statistc.h"
#include "stepblob.h"
#include "topitch.h"
#include "tovars.h"

#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <iostream>
#include <string>
#include <vector>

using namespace tesseract;

namespace {

uint32_t FloatBits(float value) {
  uint32_t bits;
  std::memcpy(&bits, &value, sizeof(bits));
  return bits;
}

uint64_t DoubleBits(double value) {
  uint64_t bits;
  std::memcpy(&bits, &value, sizeof(bits));
  return bits;
}

std::string Hex32(uint32_t value) {
  char text[16];
  std::snprintf(text, sizeof(text), "%08x", value);
  return text;
}

C_BLOB *MakeRectBlob(int left, int bottom, int right, int top) {
  std::vector<DIR128> steps;
  for (int x = left; x < right; ++x) steps.emplace_back(2 << (DIRBITS - 2));
  for (int y = bottom; y < top; ++y) steps.emplace_back(3 << (DIRBITS - 2));
  for (int x = right; x > left; --x) steps.emplace_back(0 << (DIRBITS - 2));
  for (int y = top; y > bottom; --y) steps.emplace_back(1 << (DIRBITS - 2));
  return new C_BLOB(new C_OUTLINE(ICOORD(left, bottom), steps.data(),
                                  static_cast<int16_t>(steps.size())));
}

struct Scenario {
  const char *name;
  std::vector<int> positions;
  std::vector<int> widths;
};

void EmitSegments(std::ostream &out, const char *tag, double rating, int16_t occupation,
                  FPSEGPT_LIST *segments) {
  out << tag << '\t' << std::hex << DoubleBits(rating) << std::dec << '\t' << occupation;
  FPSEGPT_IT it(segments);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    FPSEGPT *point = it.data();
    out << '\t' << point->position() << ',' << (point->faked ? 1 : 0) << ','
        << point->fake_count << ',' << point->cheap_cuts() << ','
        << std::hex << DoubleBits(point->cost_function()) << ',' << DoubleBits(point->sum()) << ','
        << DoubleBits(point->squares()) << std::dec;
  }
  out << '\n';
}

void RunScenario(std::ostream &out, const Scenario &scenario) {
  BLOCK block;
  block.pdblk.set_poly_block(new POLY_BLOCK(TBOX(0, 0, 600, 100), PT_FLOWING_TEXT));
  TO_BLOCK *to_block = new TO_BLOCK(&block);
  to_block->xheight = 10.0f;

  TO_ROW *row = new TO_ROW();
  row->xheight = 10.0f;
  row->ascrise = 2.0f;
  row->descdrop = 2.0f;
  row->set_limits(0.0f, 12.0f);
  BLOBNBOX_IT blob_it(row->blob_list());
  for (size_t i = 0; i < scenario.positions.size(); ++i) {
    int left = scenario.positions[i];
    int width = scenario.widths[i];
    blob_it.add_to_end(new BLOBNBOX(MakeRectBlob(left, 0, left + width, 10)));
  }
  TO_ROW_IT row_it(to_block->get_rows());
  row_it.add_to_end(row);
  TO_BLOCK_LIST blocks;
  TO_BLOCK_IT block_it(&blocks);
  block_it.add_to_end(to_block);

  // Make the row projection explicit. It is the vertical pixel occupancy of the synthetic glyphs.
  row->compute_vertical_projection();
  compute_fixed_pitch(ICOORD(600, 100), &blocks, 0.0f, false);

  out << "CASE\t" << scenario.name << '\n';
  out << "BLOCK\t" << static_cast<int>(to_block->pitch_decision) << '\t'
      << Hex32(FloatBits(to_block->fixed_pitch)) << '\t'
      << Hex32(FloatBits(to_block->kern_size)) << '\t'
      << Hex32(FloatBits(to_block->space_size)) << '\n';
  out << "ROW\t" << static_cast<int>(row->pitch_decision) << '\t'
      << Hex32(FloatBits(row->fixed_pitch)) << '\t'
      << Hex32(FloatBits(row->kern_size)) << '\t'
      << Hex32(FloatBits(row->space_size)) << '\t'
      << Hex32(FloatBits(row->pr_nonsp)) << '\t'
      << Hex32(FloatBits(row->pr_space)) << '\t'
      << row->projection_left << '\t' << row->projection_right << '\t'
      << row->projection.get_total() << '\n';
  ICOORDELT_IT cell_it(&row->char_cells);
  for (cell_it.mark_cycle_pt(); !cell_it.cycled_list(); cell_it.forward()) {
    out << "CELL\t" << cell_it.data()->x() << '\t' << cell_it.data()->y() << '\n';
  }
  BLOBNBOX_IT sync_blobs(row->blob_list());
  sync_blobs.mark_cycle_pt();
  int16_t occupation = 0;
  FPSEGPT_LIST sync1;
  double score1 = check_pitch_sync(&sync_blobs, static_cast<int16_t>(scenario.positions.size()),
      12, 2, &row->projection, &sync1);
  EmitSegments(out, "SYNC1", score1, occupation, &sync1);
  sync_blobs.set_to_list(row->blob_list());
  sync_blobs.mark_cycle_pt();
  FPSEGPT_LIST sync2;
  double score2 = check_pitch_sync2(&sync_blobs, static_cast<int16_t>(scenario.positions.size()),
      12, 2, &row->projection, row->projection_left, row->projection_right,
      row->xheight * textord_projection_scale, occupation, &sync2, 0, 0);
  EmitSegments(out, "SYNC2", score2, occupation, &sync2);
  FPSEGPT_LIST sync3;
  double score3 = check_pitch_sync3(row->projection_left, row->projection_right, 0, 12, 2,
      &row->projection, row->xheight * textord_projection_scale, occupation, &sync3, 0, 0);
  EmitSegments(out, "SYNC3", score3, occupation, &sync3);
  out << "ENDCASE\n";
}

}  // namespace

int main(int argc, char **argv) {
  if (argc != 2) {
    std::cerr << "usage: topitch-harness expected-file\n";
    return 2;
  }
  std::ofstream out(argv[1], std::ios::binary);
  if (!out) {
    std::cerr << "cannot open output\n";
    return 2;
  }
  out << "TESS_TOPITCH_REFERENCE 1\n";
  const std::vector<Scenario> scenarios = {
      {"fixed_equal", {10, 22, 34, 46, 58, 70, 82, 94}, {7, 7, 7, 7, 7, 7, 7, 7}},
      {"mixed_spacing", {10, 20, 30, 45, 55, 65, 85, 95}, {6, 6, 6, 6, 6, 6, 6, 6}},
  };
  for (const Scenario &scenario : scenarios) {
    RunScenario(out, scenario);
  }
  out << "END\n";
  return out ? 0 : 1;
}
