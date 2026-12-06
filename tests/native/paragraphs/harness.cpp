// Native paragraph detection oracle for Tesseract 5.5.5 src/ccmain/paragraphs.cpp.
// The harness calls the real DetectParagraphs(vector<RowInfo>*) on 400 deterministic synthetic cases.
// Keep MakeRow and the case generator in sync with ParagraphsReferenceTests.cs.
//
// Output format:
//   HARNESS\tparagraphs\t1
//   ROW\tcase\trow\tparagraph-index\tjustification\tlist\tcrown\tdrop-cap\tmargin\tfirst-indent\tbody-indent\ttolerance
//   DONE\t400

#include <cstdio>
#include <iostream>
#include <map>
#include <string>
#include <vector>

#include "ocrpara.h"
#include "paragraphs.h"
#include "paragraphs_internal.h"
#include "rect.h"

using namespace tesseract;

namespace {

struct RowCase {
  int left;
  int right;
  int width;
  int words;
  bool ltr;
  bool leaders;
  bool drop_cap;
  bool left_list;
  bool left_starts;
  bool left_ends;
  bool right_list;
  bool right_starts;
  bool right_ends;
};

RowCase GenerateRow(int case_id, int row_id) {
  int kind = case_id % 10;
  int left = 0;
  int right = 0;
  switch (kind) {
    case 0:
      left = row_id % 5 == 0 ? 20 : 0;
      break;
    case 1:
      right = row_id % 5 == 0 ? 20 : 0;
      break;
    case 2:
      left = (row_id % 2 == 0) ? 5 : 12;
      right = (row_id % 2 == 0) ? 12 : 5;
      break;
    case 3:
      left = (row_id % 3 == 0) ? 30 : 10;
      right = (row_id % 4 == 0) ? 20 : 0;
      break;
    case 4:
      left = (row_id % 3 == 0) ? 16 : 0;
      right = (row_id % 4 == 0) ? 12 : 0;
      break;
    case 5:
      left = ((case_id * 11 + row_id * 7) % 5) * 6;
      right = ((case_id * 13 + row_id * 3) % 4) * 7;
      break;
    case 6:
      left = row_id < 2 ? 24 : (row_id % 3) * 4;
      right = row_id % 4 == 0 ? 14 : (row_id % 2) * 3;
      break;
    case 7:
      left = row_id % 4 == 0 ? 28 : 0;
      right = row_id % 4 == 0 ? 0 : 18;
      break;
    case 8:
      left = (row_id % 2) * 18;
      right = (row_id % 3) * 9;
      break;
    default:
      left = 0;
      right = (row_id % 5) * 6;
      break;
  }
  return {left,
          right,
          5 + (case_id * 13 + row_id * 7) % 30,
          (case_id + row_id) % 17 == 0 ? 0 : 1 + (case_id + row_id) % 3,
          case_id % 4 != 0,
          kind == 3 && row_id % 2 == 0,
          case_id % 17 == 0 && row_id == 0,
          kind == 4 && row_id % 2 == 0,
          row_id % 4 == 0,
          row_id % 5 == 0,
          kind == 7 && row_id % 3 == 0,
          row_id % 3 == 1,
          row_id % 4 == 3};
}

RowInfo MakeRow(const RowCase &spec, int case_id, int row_id) {
  RowInfo row;
  row.text = "synthetic paragraph case";
  row.ltr = spec.ltr;
  row.has_leaders = spec.leaders;
  row.has_drop_cap = spec.drop_cap;
  row.pix_ldistance = spec.left;
  row.pix_rdistance = spec.right;
  row.pix_xheight = 10.0f + case_id % 3;
  row.average_interword_space = 4 + case_id % 6;
  row.num_words = spec.words;
  int bottom = -20 * row_id - 10;
  int top = -20 * row_id;
  row.lword_box = TBOX(spec.left, bottom, spec.left + spec.width, top);
  row.rword_box = TBOX(500 - spec.right - spec.width, bottom, 500 - spec.right, top);
  row.lword_text = spec.left_list ? "1." : "word";
  row.rword_text = spec.right_list ? "*" : "sentence.";
  row.lword_indicates_list_item = spec.left_list;
  row.lword_likely_starts_idea = spec.left_starts;
  row.lword_likely_ends_idea = spec.left_ends;
  row.rword_indicates_list_item = spec.right_list;
  row.rword_likely_starts_idea = spec.right_starts;
  row.rword_likely_ends_idea = spec.right_ends;
  return row;
}

void PrintCase(int case_id) {
  int row_count = case_id == 0 ? 0 : 1 + (case_id * 7) % 12;
  std::vector<RowInfo> row_infos;
  for (int row_id = 0; row_id < row_count; ++row_id) {
    row_infos.push_back(MakeRow(GenerateRow(case_id, row_id), case_id, row_id));
  }
  std::vector<PARA *> row_owners;
  PARA_LIST paragraphs;
  std::vector<ParagraphModel *> models;
  DetectParagraphs(0, &row_infos, &row_owners, &paragraphs, &models);
  std::map<PARA *, int> paragraph_ids;
  PARA_IT paragraph_it(&paragraphs);
  int paragraph_id = 0;
  for (paragraph_it.mark_cycle_pt(); !paragraph_it.cycled_list(); paragraph_it.forward()) {
    paragraph_ids[paragraph_it.data()] = paragraph_id++;
  }
  for (int row_id = 0; row_id < row_count; ++row_id) {
    PARA *paragraph = row_owners[row_id];
    int id = paragraph_ids[paragraph];
    int justification = -1;
    int margin = -1;
    int first_indent = -1;
    int body_indent = -1;
    int tolerance = -1;
    if (paragraph->model != nullptr) {
      justification = static_cast<int>(paragraph->model->justification());
      margin = paragraph->model->margin();
      first_indent = paragraph->model->first_indent();
      body_indent = paragraph->model->body_indent();
      tolerance = paragraph->model->tolerance();
    }
    std::cout << "ROW\t" << case_id << '\t' << row_id << '\t' << id << '\t' << justification << '\t'
              << static_cast<int>(paragraph->is_list_item) << '\t'
              << static_cast<int>(paragraph->is_very_first_or_continuation) << '\t'
              << static_cast<int>(paragraph->has_drop_cap) << '\t' << margin << '\t' << first_indent << '\t'
              << body_indent << '\t' << tolerance << '\n';
  }
  for (ParagraphModel *model : models) {
    delete model;
  }
}

}  // namespace

int main() {
  constexpr int kCases = 400;
  std::cout << "HARNESS\tparagraphs\t1\n";
  for (int case_id = 0; case_id < kCases; ++case_id) {
    PrintCase(case_id);
  }
  std::cout << "DONE\t" << kCases << '\n';
  return 0;
}
