// Native paragraph detection oracle for Tesseract 5.5.5 src/ccmain/paragraphs.cpp.
// The harness calls the real DetectParagraphs(vector<RowInfo>*) on 400 broad synthetic cases and
// six targeted regression cases. Keep MakeRow and the case generator in sync with
// ParagraphsReferenceTests.cs. A direct smearer case isolates the both-open-edge LEFT-only break.
//
// Output format:
//   HARNESS\tparagraphs\t1
//   ROW\tcase\trow\tparagraph-index\tjustification\tlist\tcrown\tdrop-cap\tmargin\tfirst-indent\tbody-indent\ttolerance
//   SMEAR\tleft-model-line-type\tright-model-line-type
//   DONE\t406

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

// Cases 402-405: left-aligned block with one left tab stop and three right tab stops, so
// GeometricClassify takes the "no paragraph-start indent" branch (AlignTabs().size() == 1).
// Cases 402-403 have short lines far from the first right tab stop whose next first word does
// not fit (eop_threshold is reset to 0). Cases 404-405 have no such line, but lines near the
// first right tab stop whose next first word does not fit (eop_threshold is kept).
struct OneTabCase {
  int rows;
  int right[8];
  int width[8];
};

const OneTabCase kOneTabCases[] = {
    {5, {40, 40, 40, 70, 0}, {12, 22, 42, 22, 42}},
    {6, {40, 70, 40, 40, 70, 0}, {22, 12, 12, 42, 12, 2}},
    {6, {12, 6, 0, 70, 0, 3}, {12, 2, 2, 42, 32, 42}},
    {8, {3, 6, 0, 70, 0, 3, 3, 6}, {12, 22, 32, 32, 32, 42, 12, 42}},
};
constexpr int kFirstOneTabCase = 402;
constexpr int kOneTabCaseCount = sizeof(kOneTabCases) / sizeof(kOneTabCases[0]);

RowCase GenerateRow(int case_id, int row_id) {
  if (case_id >= kFirstOneTabCase) {
    const OneTabCase &spec = kOneTabCases[case_id - kFirstOneTabCase];
    return {0, spec.right[row_id], spec.width[row_id], 2,
            true, false, false, false, false, false, false, false, false};
  }
  if (case_id == 400) {
    static const int left[] = {15, 15, 0, 0, 0, 0, 0, 0, 0, 0, 0, 8};
    static const int right[] = {20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 20, 20};
    return {left[row_id], right[row_id], row_id == 11 ? 16 : 5, row_id == 11 ? 1 : 2,
            true, false, false, false, false, false, false, row_id != 0, false};
  }
  if (case_id == 401) {
    static const int right[] = {0, 0, 12, 12, 30, 30, 12, 12};
    return {0, right[row_id], 8, row_id == 7 ? 1 : 2,
            true, false, false, false, false, false, false, row_id != 0, false};
  }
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
  row.average_interword_space = case_id >= 400 ? 5 : 4 + case_id % 6;
  row.num_words = spec.words;
  int row_height = case_id == 400 ? 30 : (case_id == 401 ? 24 : 10);
  int bottom = -row_height * (row_id + 1);
  int top = -row_height * row_id;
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
  int row_count = case_id == 0 ? 0 : (case_id == 400 ? 12 : (case_id == 401 ? 8 : 1 + (case_id * 7) % 12));
  if (case_id >= kFirstOneTabCase) {
    row_count = kOneTabCases[case_id - kFirstOneTabCase].rows;
  }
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

RowInfo MakeSmearRow(int left, int right, int width, bool starts_idea, bool ends_idea) {
  RowInfo row;
  row.text = "smear regression";
  row.ltr = true;
  row.has_leaders = false;
  row.has_drop_cap = false;
  row.pix_ldistance = left;
  row.pix_rdistance = right;
  row.pix_xheight = 10.0f;
  row.average_interword_space = 0;
  row.num_words = 1;
  row.lword_box = TBOX(left, -20, left + width, -10);
  row.rword_box = TBOX(500 - right - width, -20, 500 - right, -10);
  row.lword_text = "word";
  row.rword_text = "word.";
  row.lword_indicates_list_item = false;
  row.lword_likely_starts_idea = starts_idea;
  row.lword_likely_ends_idea = false;
  row.rword_indicates_list_item = false;
  row.rword_likely_starts_idea = false;
  row.rword_likely_ends_idea = ends_idea;
  return row;
}

void PrintBothOpenSmearCase() {
  std::vector<RowInfo> infos = {MakeSmearRow(0, 0, 10, false, false),
                                MakeSmearRow(0, 20, 10, false, true),
                                MakeSmearRow(0, 0, 10, true, false)};
  std::vector<RowScratchRegisters> rows(infos.size());
  for (size_t i = 0; i < infos.size(); ++i) {
    rows[i].Init(infos[i]);
  }
  ParagraphModel left_model(JUSTIFICATION_LEFT, 0, 0, 0, 100);
  ParagraphModel right_model(JUSTIFICATION_RIGHT, 0, 0, 0, 100);
  rows[0].AddStartLine(&left_model);
  rows[1].AddStartLine(&right_model);
  std::vector<ParagraphModel *> models = {&left_model, &right_model};
  ParagraphTheory theory(&models);
  ParagraphModelSmearer smearer(&rows, 0, static_cast<int>(rows.size()), &theory);
  smearer.Smear();
  std::cout << "SMEAR\t" << static_cast<char>(rows[2].GetLineType(&left_model)) << '\t'
            << static_cast<char>(rows[2].GetLineType(&right_model)) << '\n';
}

}  // namespace

int main() {
  constexpr int kCases = kFirstOneTabCase + kOneTabCaseCount;
  std::cout << "HARNESS\tparagraphs\t1\n";
  for (int case_id = 0; case_id < kCases; ++case_id) {
    PrintCase(case_id);
  }
  PrintBothOpenSmearCase();
  std::cout << "DONE\t" << kCases << '\n';
  return 0;
}
