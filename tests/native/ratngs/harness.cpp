// Native reference for the ratings differential test (M2.4). Built in CI against the real upstream
// Tesseract 5.5.5 ccstruct/ratngs.cpp, ccstruct/matrix.cpp, ccstruct/blobs.cpp (TBLOB and TWERD for
// WERD_CHOICE::SetScriptPositions) and the ccutil sources they need: no copies and no
// reimplementations.
//
//   harness model <traineddata> <seed> <scenarios>
//     Loads the LSTM unicharset of the model with TessdataManager and runs the scenarios.
//   harness synthetic <seed> <scenarios>
//     Runs the scenarios on a small unicharset built in code, with Han, Hiragana, Katakana, Hebrew,
//     case pairs, mirrored brackets and a right-to-left letter.
//
// Every scenario starts with two empty WERD_CHOICEs (A and B) and a MATRIX and applies random
// operations of WERD_CHOICE, BLOB_CHOICE, BLOB_CHOICE_LIST, MATRIX and MATRIX_COORD with an LCG.
// After each operation the harness builds a text with the operation result and the complete state
// of A, B and the matrix (floats by their bits) and prints "H scenario op code hash" with the
// FNV-1a hash of that text. The text itself is printed for the first scenarios and when the
// environment variable RATNGS_FULL is set. The managed test (RatngsDifferentialTests) mirrors the
// scenario code: keep both files in step.

#include "blobs.h"
#include "matrix.h"
#include "ratngs.h"
#include "serialis.h"
#include "tessdatamanager.h"
#include "unicharset.h"

#include <cinttypes>
#include <cstdarg>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>

using namespace tesseract;

namespace {

const int kFullScenarios = 8;

struct Rng {
  explicit Rng(uint64_t seed) : s(seed) {}
  uint32_t next() {
    s = s * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(s >> 33);
  }
  uint32_t below(uint32_t n) {
    return next() % n;
  }
  uint64_t s;
};

uint32_t Bits(float f) {
  uint32_t b;
  memcpy(&b, &f, sizeof(b));
  return b;
}

std::string Fmt(const char *format, ...) __attribute__((format(printf, 1, 2)));
std::string Fmt(const char *format, ...) {
  char buffer[16384];
  va_list args;
  va_start(args, format);
  vsnprintf(buffer, sizeof(buffer), format, args);
  va_end(args);
  return buffer;
}

std::string Hex(const std::string &s) {
  std::string out;
  for (unsigned char c : s) {
    out += Fmt("%02x", c);
  }
  return out;
}

std::string DumpWord(const char *tag, WERD_CHOICE &w) {
  std::string t = Fmt("W %s len=%u ids=", tag, w.length());
  for (unsigned i = 0; i < w.length(); ++i) {
    t += Fmt("%d,", w.unichar_id(i));
  }
  t += " st=";
  for (unsigned i = 0; i < w.length(); ++i) {
    t += Fmt("%u,", w.state(i));
  }
  t += " ce=";
  for (unsigned i = 0; i < w.length(); ++i) {
    t += Fmt("%08x,", Bits(w.certainty(i)));
  }
  t += " sp=";
  for (unsigned i = 0; i < w.length(); ++i) {
    t += Fmt("%d,", static_cast<int>(w.BlobPosition(i)));
  }
  t += Fmt(" r=%08x c=%08x f=%08x x=%08x,%08x p=%d a=%d o=%d s=", Bits(w.rating()), Bits(w.certainty()),
           Bits(w.adjust_factor()), Bits(w.min_x_height()), Bits(w.max_x_height()),
           static_cast<int>(w.permuter()), w.dangerous_ambig_found() ? 1 : 0,
           w.unichars_in_script_order() ? 1 : 0);
  t += Hex(w.unichar_string());
  t += " l=";
  t += Hex(w.unichar_lengths());
  t += "\n";
  return t;
}

std::string DumpChoice(BLOB_CHOICE &c) {
  MATRIX_COORD cell = c.matrix_cell();
  return Fmt("C u=%d r=%08x c=%08x f=%d,%d s=%d m=%d,%d x=%08x,%08x y=%08x k=%d\n", c.unichar_id(),
             Bits(c.rating()), Bits(c.certainty()), static_cast<int>(c.fontinfo_id()),
             static_cast<int>(c.fontinfo_id2()), c.script_id(), cell.col, cell.row,
             Bits(c.min_xheight()), Bits(c.max_xheight()), Bits(c.yshift()),
             static_cast<int>(c.classifier()));
}

std::string DumpList(const char *tag, BLOB_CHOICE_LIST *list) {
  if (list == nullptr) {
    return Fmt("L %s null\n", tag);
  }
  std::string t = Fmt("L %s n=%d\n", tag, list->length());
  BLOB_CHOICE_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    t += DumpChoice(*it.data());
  }
  return t;
}

std::string DumpMatrix(const char *tag, MATRIX &m) {
  std::string t = Fmt("M %s dim=%d band=%d d1=%d d2=%d\n", tag, m.dimension(), m.bandwidth(), m.dim1(), m.dim2());
  for (int col = 0; col < m.dimension(); ++col) {
    for (int j = 0; j < m.bandwidth(); ++j) {
      BLOB_CHOICE_LIST *cell = m.get(col, col + j);
      if (cell != nullptr) {
        t += DumpList(Fmt("%d,%d", col, col + j).c_str(), cell);
      }
    }
  }
  return t;
}

float Div(uint32_t n, float d) {
  return static_cast<float>(n) / d;
}

BLOB_CHOICE *MakeChoice(Rng &r, int unichar_count) {
  int id = static_cast<int>(r.below(unichar_count));
  float rating = Div(r.below(2000), 10.0f);
  float cert = -Div(r.below(250), 10.0f);
  int script = static_cast<int>(r.below(6)) - 1;
  float minx = Div(r.below(100), 4.0f);
  float maxx = minx + Div(r.below(100), 4.0f);
  float yshift = static_cast<float>(static_cast<int>(r.below(41)) - 20) / 4.0f;
  auto classifier = static_cast<BlobChoiceClassifier>(r.below(5));
  return new BLOB_CHOICE(id, rating, cert, script, minx, maxx, yshift, classifier);
}

BLOB_CHOICE_LIST *MakeList(Rng &r, int unichar_count, int col, int row) {
  auto *list = new BLOB_CHOICE_LIST;
  BLOB_CHOICE_IT it(list);
  uint32_t n = r.below(5);
  for (uint32_t i = 0; i < n; ++i) {
    BLOB_CHOICE *choice = MakeChoice(r, unichar_count);
    choice->set_matrix_cell(col, row);
    it.add_to_end(choice);
  }
  return list;
}

// Picks a valid cell of the matrix: col in [0, dim), row in [col, min(dim - 1, col + band - 1)].
void PickCell(Rng &r, MATRIX *m, int *col, int *row) {
  int dim = m->dimension();
  int band = m->bandwidth();
  *col = static_cast<int>(r.below(dim));
  int maxrow = *col + band - 1;
  if (maxrow > dim - 1) {
    maxrow = dim - 1;
  }
  *row = *col + static_cast<int>(r.below(maxrow - *col + 1));
}

void FillCell(Rng &r, MATRIX *m, int unichar_count) {
  int col, row;
  PickCell(r, m, &col, &row);
  m->put(col, row, MakeList(r, unichar_count, col, row));
}

// A TWERD of rectangular blobs, built from EDGEPT loops like the polygonal approximation does.
TWERD *MakeTwerd(Rng &r, unsigned count) {
  auto *word = new TWERD;
  for (unsigned i = 0; i < count; ++i) {
    int left = static_cast<int>(r.below(200)) - 100;
    int width = 1 + static_cast<int>(r.below(50));
    int bottom = static_cast<int>(r.below(460)) - 300;
    int height = 1 + static_cast<int>(r.below(100));
    int right = left + width;
    int top = bottom + height;
    EDGEPT *p[4];
    for (auto &pt : p) {
      pt = new EDGEPT;
    }
    p[0]->pos = TPOINT(left, bottom);
    p[1]->pos = TPOINT(right, bottom);
    p[2]->pos = TPOINT(right, top);
    p[3]->pos = TPOINT(left, top);
    for (int k = 0; k < 4; ++k) {
      p[k]->next = p[(k + 1) % 4];
      p[k]->prev = p[(k + 3) % 4];
    }
    auto *blob = new TBLOB;
    blob->outlines = TESSLINE::BuildFromOutlineList(p[0]);
    word->blobs.push_back(blob);
  }
  return word;
}

// A string of up to 6 unichars of the set. With lengths the special unichars are replaced by the
// first normal one and the byte length of each unichar is recorded.
std::string RandomString(Rng &r, const UNICHARSET &u, std::vector<char> *lengths) {
  std::string s;
  uint32_t n = r.below(7);
  for (uint32_t i = 0; i < n; ++i) {
    int id = static_cast<int>(r.below(static_cast<uint32_t>(u.size())));
    if (lengths != nullptr && id < SPECIAL_UNICHAR_CODES_COUNT) {
      id = SPECIAL_UNICHAR_CODES_COUNT;
    }
    const char *text = u.id_to_unichar(id);
    if (lengths != nullptr) {
      lengths->push_back(static_cast<char>(strlen(text)));
    }
    s += text;
  }
  if (lengths == nullptr && r.below(5) == 0) {
    s += "~";
  }
  return s;
}

const int kNumOps = 31;

std::string RunOp(Rng &r, UNICHARSET &u, unsigned code, WERD_CHOICE *&A, WERD_CHOICE *&B, MATRIX *&M) {
  const int unichar_count = static_cast<int>(u.size());
  bool pick_a = r.below(2) == 0;
  WERD_CHOICE *&T = pick_a ? A : B;
  WERD_CHOICE *&O = pick_a ? B : A;
  std::string res;
  switch (code) {
    case 0:
    case 1:
    case 2:
    case 3: {
      int id = static_cast<int>(r.below(unichar_count));
      int blob = 1 + static_cast<int>(r.below(4));
      float rating = Div(r.below(2000), 10.0f);
      float cert = -Div(r.below(250), 10.0f);
      T->append_unichar_id(id, blob, rating, cert);
      break;
    }
    case 4: {
      if (T->length() > 0) {
        unsigned start = r.below(T->length());
        int num = static_cast<int>(r.below(T->length() - start + 1));
        T->remove_unichar_ids(start, num);
      }
      break;
    }
    case 5: {
      if (T->length() > 0) {
        T->remove_last_unichar_id();
      }
      break;
    }
    case 6: {
      if (T->length() > 0) {
        T->remove_unichar_id(r.below(T->length()));
      }
      break;
    }
    case 7:
      T->reverse_and_mirror_unichar_ids();
      break;
    case 8:
      *T += *O;
      break;
    case 9:
      *T = *O;
      break;
    case 10:
      T = new WERD_CHOICE(*O);
      break;
    case 11: {
      bool small_caps = r.below(2) == 0;
      unsigned count;
      if (r.below(3) != 0) {
        count = T->TotalOfStates();
        if (count > 60) {
          count = 60;
        }
      } else {
        count = r.below(6);
      }
      TWERD *word = MakeTwerd(r, count);
      T->SetScriptPositions(small_caps, word, 0);
      delete word;
      break;
    }
    case 12:
      T->SetAllScriptPositions(static_cast<ScriptPos>(r.below(4)));
      break;
    case 13: {
      int id = static_cast<int>(r.below(unichar_count));
      res += Fmt("R top=%d total=%u contains=%d rtl=%d spaces=%d nonspace=%d eq=%d\n", T->GetTopScriptID(),
                 T->TotalOfStates(), T->contains_unichar_id(id) ? 1 : 0, T->has_rtl_unichar_id() ? 1 : 0,
                 T->IsAllSpaces() ? 1 : 0, T->ContainsAnyNonSpaceDelimited() ? 1 : 0,
                 EqualIgnoringCaseAndTerminalPunct(*T, *O) ? 1 : 0);
      unsigned start, end;
      T->punct_stripped(&start, &end);
      int sstart, send;
      T->GetNonSuperscriptSpan(&sstart, &send);
      res += Fmt("R stripped=%u,%u superspan=%d,%d name=%s name2=%s\n", start, end, sstart, send,
                 T->permuter_name(), WERD_CHOICE::permuter_name(static_cast<uint8_t>(r.below(13))));
      if (T->length() > 0) {
        unsigned index = r.below(T->length());
        MATRIX_COORD coord = T->MatrixCoord(index);
        res += Fmt("R index=%u pos=%d coord=%d,%d dbg=%s\n", index, static_cast<int>(T->BlobPosition(index)),
                   coord.col, coord.row, T->debug_string().c_str());
      }
      int bottom = static_cast<int>(r.below(460)) - 300;
      int left = static_cast<int>(r.below(200)) - 100;
      int width = 1 + static_cast<int>(r.below(50));
      int height = 1 + static_cast<int>(r.below(100));
      TBOX box(left, bottom, left + width, bottom + height);
      int posof_id = static_cast<int>(r.below(unichar_count));
      res += Fmt("R posof=%d\n", static_cast<int>(WERD_CHOICE::ScriptPositionOf(false, u, box, posof_id)));
      break;
    }
    case 14: {
      unsigned start = r.below(T->length() + 1);
      unsigned end = r.below(T->length() + 1);
      WERD_CHOICE copy = T->shallow_copy(start, end);
      res += DumpWord("SC", copy);
      break;
    }
    case 15: {
      uint32_t sub = r.below(9);
      int id = static_cast<int>(r.below(unichar_count));
      int blob = 1 + static_cast<int>(r.below(4));
      float rating = Div(r.below(2000), 10.0f);
      float cert = -Div(r.below(250), 10.0f);
      float value = Div(r.below(5000), 8.0f);
      if (sub == 0 && T->length() > 0) {
        T->set_unichar_id(id, r.below(T->length()));
      } else if (sub == 1 && T->length() > 0) {
        T->set_unichar_id(id, blob, rating, cert, r.below(T->length()));
      } else if (sub == 2 && T->length() > 0) {
        BLOB_CHOICE *choice = MakeChoice(r, unichar_count);
        T->set_blob_choice(r.below(T->length()), blob, choice);
      } else if (sub == 3) {
        T->set_rating(rating);
        T->set_certainty(cert);
      } else if (sub == 4) {
        T->set_permuter(static_cast<uint8_t>(r.below(13)));
      } else if (sub == 5) {
        T->set_adjust_factor(value);
      } else if (sub == 6) {
        T->set_x_heights(value, value + rating);
      } else if (sub == 7) {
        T->set_dangerous_ambig_found_(r.below(2) == 0);
      } else if (sub == 8) {
        T->set_unichars_in_script_order(r.below(2) == 0);
      }
      break;
    }
    case 16:
      T->UpdateStateForSplit(static_cast<int>(r.below(T->TotalOfStates() + 2)));
      break;
    case 17:
      T->make_bad();
      break;
    case 18: {
      unsigned n = r.below(10);
      T->init(n);
      uint32_t k = r.below(n + 1);
      for (uint32_t i = 0; i < k; ++i) {
        int id = static_cast<int>(r.below(unichar_count));
        int blob = 1 + static_cast<int>(r.below(4));
        float rating = Div(r.below(2000), 10.0f);
        float cert = -Div(r.below(250), 10.0f);
        T->append_unichar_id_space_allocated(id, blob, rating, cert);
      }
      break;
    }
    case 19: {
      std::string s = RandomString(r, u, nullptr);
      T = new WERD_CHOICE(s.c_str(), u);
      break;
    }
    case 20: {
      std::vector<char> lengths;
      std::string s = RandomString(r, u, &lengths);
      lengths.push_back('\0');
      bool use_lengths = r.below(4) != 0;
      float rating = Div(r.below(2000), 10.0f);
      float cert = -Div(r.below(250), 10.0f);
      uint8_t perm = static_cast<uint8_t>(r.below(13));
      if (use_lengths) {
        T = new WERD_CHOICE(s.c_str(), &lengths[0], rating, cert, perm, u);
      } else {
        // All unichars of length 1: only a string of single-byte characters is meaningful.
        std::string ascii;
        for (char c : s) {
          if (static_cast<unsigned char>(c) < 0x80) {
            ascii += c;
          }
        }
        T = new WERD_CHOICE(ascii.c_str(), nullptr, rating, cert, perm, u);
      }
      break;
    }
    case 21: {
      uint32_t sub = r.below(7);
      BLOB_CHOICE *c1 = MakeChoice(r, unichar_count);
      BLOB_CHOICE *c2 = MakeChoice(r, unichar_count);
      if (sub == 0) {
        res += DumpChoice(*c1);
      } else if (sub == 1) {
        BLOB_CHOICE copy(*c1);
        copy.set_rating(Div(r.below(100), 3.0f));
        res += DumpChoice(*c1) + DumpChoice(copy);
      } else if (sub == 2) {
        int mc = static_cast<int>(r.below(9));
        int mr = static_cast<int>(r.below(9));
        c1->set_matrix_cell(mc, mr);
        BLOB_CHOICE *deep = BLOB_CHOICE::deep_copy(c1);
        res += DumpChoice(*deep);
      } else if (sub == 3) {
        float x_height = Div(r.below(100), 2.0f);
        res += Fmt("A agree=%d agree2=%d\n", c1->PosAndSizeAgree(*c2, x_height, false) ? 1 : 0,
                   c2->PosAndSizeAgree(*c1, x_height, false) ? 1 : 0);
        res += DumpChoice(*c1) + DumpChoice(*c2);
      } else if (sub == 4) {
        c1->set_unichar_id(static_cast<int>(r.below(unichar_count)));
        c1->set_rating(Div(r.below(100), 7.0f));
        c1->set_certainty(-Div(r.below(100), 7.0f));
        c1->set_script(static_cast<int>(r.below(6)));
        int mc = static_cast<int>(r.below(9));
        int mr = static_cast<int>(r.below(9));
        c1->set_matrix_cell(mc, mr);
        c1->set_classifier(static_cast<BlobChoiceClassifier>(r.below(5)));
        res += DumpChoice(*c1);
      } else if (sub == 5) {
        const BLOB_CHOICE *p1 = c1;
        const BLOB_CHOICE *p2 = c2;
        res += Fmt("A adapted=%d,%d classified=%d,%d sort=%d,%d\n", c1->IsAdapted() ? 1 : 0, c2->IsAdapted() ? 1 : 0,
                   c1->IsClassified() ? 1 : 0, c2->IsClassified() ? 1 : 0, BLOB_CHOICE::SortByRating(&p1, &p2),
                   BLOB_CHOICE::SortByRating(&p2, &p1));
      } else {
        BLOB_CHOICE_LIST *list = MakeList(r, unichar_count, 0, 0);
        int id = static_cast<int>(r.below(unichar_count));
        if (r.below(2) == 0 && !list->empty()) {
          BLOB_CHOICE_IT it(list);
          int steps = static_cast<int>(r.below(list->length()));
          for (int i = 0; i < steps; ++i) {
            it.forward();
          }
          id = it.data()->unichar_id();
        }
        BLOB_CHOICE *found = FindMatchingChoice(id, list);
        res += DumpList("list", list);
        res += Fmt("A find=%d\n", id);
        res += found == nullptr ? std::string("null\n") : DumpChoice(*found);
      }
      break;
    }
    case 22:
      FillCell(r, M, unichar_count);
      break;
    case 23: {
      int col, row;
      PickCell(r, M, &col, &row);
      res += Fmt("Q classified=%d at %d,%d\n", M->Classified(col, row) ? 1 : 0, col, row);
      break;
    }
    case 24:
      M->IncreaseBandSize(1 + static_cast<int>(r.below(M->dimension() + 2)));
      break;
    case 25:
      M = M->ConsumeAndMakeBigger(static_cast<int>(r.below(M->dimension())));
      break;
    case 26: {
      MATRIX *copy = M->DeepCopy();
      res += DumpMatrix("copy", *copy);
      if (r.below(2) == 0) {
        M = copy;
      }
      break;
    }
    case 27: {
      int c = static_cast<int>(r.below(M->dimension() + 2));
      int rr = c + static_cast<int>(r.below(M->bandwidth() + 2));
      MATRIX_COORD coord(c, rr);
      res += Fmt("K valid=%d at %d,%d\n", coord.Valid(*M) ? 1 : 0, c, rr);
      coord.MapForSplit(static_cast<int>(r.below(M->dimension() + 1)));
      res += Fmt("K mapped=%d,%d\n", coord.col, coord.row);
      break;
    }
    case 28: {
      if (T->length() > 0) {
        unsigned index = r.below(T->length());
        MATRIX_COORD coord = T->MatrixCoord(index);
        if (coord.Valid(*M)) {
          BLOB_CHOICE_LIST *list = T->blob_choices(index, M);
          res += Fmt("B index=%u at %d,%d\n", index, coord.col, coord.row);
          res += DumpList("blob_choices", list);
        }
      }
      break;
    }
    case 29: {
      int dimension = 1 + static_cast<int>(r.below(5));
      int bandwidth = 1 + static_cast<int>(r.below(4));
      auto *other = new MATRIX(dimension, bandwidth);
      uint32_t fills = r.below(4);
      for (uint32_t i = 0; i < fills; ++i) {
        FillCell(r, other, unichar_count);
      }
      M->AttachOnCorner(static_cast<BandTriMatrix<BLOB_CHOICE_LIST *> *>(other));
      res += DumpMatrix("other", *other);
      break;
    }
    case 30: {
      // qsort of the choices of a cell by rating, as the legacy code does with SortByRating. The
      // ratings are made distinct first, so that the order does not depend on the algorithm.
      int col, row;
      PickCell(r, M, &col, &row);
      BLOB_CHOICE_LIST *cell = M->get(col, row);
      if (cell != nullptr && cell->length() > 1) {
        std::vector<BLOB_CHOICE *> items;
        BLOB_CHOICE_IT it(cell);
        for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
          items.push_back(it.data());
        }
        for (size_t i = 0; i < items.size(); ++i) {
          items[i]->set_rating(static_cast<float>(r.below(1000) * 8 + i));
        }
        qsort(&items[0], items.size(), sizeof(items[0]), BLOB_CHOICE::SortByRating);
        res += Fmt("O at %d,%d\n", col, row);
        for (BLOB_CHOICE *item : items) {
          res += DumpChoice(*item);
        }
      }
      break;
    }
    default:
      break;
  }
  return res;
}

void RunScenarios(UNICHARSET &u, uint64_t seed, int scenarios, bool full) {
  // The tops and bottoms of the unichars decide the script position of a blob.
  Rng tb(seed ^ UINT64_C(0x1234567));
  for (int id = 0; id < static_cast<int>(u.size()); ++id) {
    int min_bottom = static_cast<int>(tb.below(60));
    int max_bottom = min_bottom + static_cast<int>(tb.below(60));
    int min_top = 60 + static_cast<int>(tb.below(120));
    int max_top = min_top + static_cast<int>(tb.below(60));
    u.set_top_bottom(id, min_bottom, max_bottom, min_top, max_top);
  }
  for (int sc = 0; sc < scenarios; ++sc) {
    Rng r(seed + static_cast<uint64_t>(sc) * UINT64_C(1000003));
    WERD_CHOICE *A = new WERD_CHOICE(&u);
    WERD_CHOICE *B = new WERD_CHOICE(&u);
    int dimension = 3 + static_cast<int>(r.below(5));
    int bandwidth = 1 + static_cast<int>(r.below(4));
    MATRIX *M = new MATRIX(dimension, bandwidth);
    int ops = 12 + static_cast<int>(r.below(20));
    printf("S %d ops=%d\n", sc, ops);
    for (int op = 0; op < ops; ++op) {
      unsigned code = r.below(kNumOps);
      std::string text = RunOp(r, u, code, A, B, M);
      text += DumpWord("A", *A);
      text += DumpWord("B", *B);
      text += DumpMatrix("M", *M);
      uint64_t h = UINT64_C(14695981039346656037);
      for (unsigned char c : text) {
        h ^= c;
        h *= UINT64_C(1099511628211);
      }
      printf("H %d %d %u %016" PRIx64 "\n", sc, op, code, h);
      if (full || sc < kFullScenarios) {
        fputs(text.c_str(), stdout);
      }
    }
  }
}

void BuildSynthetic(UNICHARSET *u) {
  const char *chars[] = {"a", "A", "1", "-", ".", "(", ")", "\xE3\x81\x82", "\xE3\x81\x84", "\xE3\x82\xA2",
                         "\xE3\x82\xA4", "\xE6\xBC\xA2", "\xE5\xAD\x97", "\xD7\x91"};
  for (const char *c : chars) {
    u->unichar_insert(c);
  }
  const int first = SPECIAL_UNICHAR_CODES_COUNT;
  const char *scripts[] = {"Latin", "Latin", "Common", "Common", "Common", "Common", "Common",
                           "Hiragana", "Hiragana", "Katakana", "Katakana", "Han", "Han", "Hebrew"};
  for (int i = 0; i < 14; ++i) {
    u->set_script(first + i, scripts[i]);
  }
  for (int i : {0, 1, 7, 8, 9, 10, 11, 12, 13}) {
    u->set_isalpha(first + i, true);
  }
  u->set_islower(first + 0, true);
  u->set_isupper(first + 1, true);
  u->set_other_case(first + 0, first + 1);
  u->set_other_case(first + 1, first + 0);
  u->set_isdigit(first + 2, true);
  for (int i : {3, 4, 5, 6}) {
    u->set_ispunctuation(first + i, true);
  }
  u->set_mirror(first + 5, first + 6);
  u->set_mirror(first + 6, first + 5);
  u->set_direction(first + 13, UNICHARSET::U_RIGHT_TO_LEFT);
  u->post_load_setup();
}

}  // namespace

int main(int argc, char **argv) {
  bool full = getenv("RATNGS_FULL") != nullptr;
  if (argc == 5 && strcmp(argv[1], "model") == 0) {
    TessdataManager manager;
    if (!manager.Init(argv[2])) {
      fprintf(stderr, "cannot read %s\n", argv[2]);
      return 1;
    }
    TFile file;
    if (!manager.GetComponent(TESSDATA_LSTM_UNICHARSET, &file)) {
      fprintf(stderr, "no lstm-unicharset in %s\n", argv[2]);
      return 1;
    }
    UNICHARSET u;
    if (!u.load_from_file(&file, false)) {
      fprintf(stderr, "cannot load the unicharset of %s\n", argv[2]);
      return 1;
    }
    printf("U %d\n", static_cast<int>(u.size()));
    RunScenarios(u, strtoull(argv[3], nullptr, 10), atoi(argv[4]), full);
    return 0;
  }
  if (argc == 4 && strcmp(argv[1], "synthetic") == 0) {
    UNICHARSET u;
    BuildSynthetic(&u);
    printf("U %d\n", static_cast<int>(u.size()));
    RunScenarios(u, strtoull(argv[2], nullptr, 10), atoi(argv[3]), full);
    return 0;
  }
  fprintf(stderr, "usage: harness model <traineddata> <seed> <scenarios> | synthetic <seed> <scenarios>\n");
  return 2;
}
