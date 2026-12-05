// Native reference for the dictionary differential test (M2.5). Built in CI against the real upstream
// Tesseract 5.5.5 dict/dict.cpp, dict/context.cpp, dict/stopper.cpp, dict/hyphen.cpp, dict/dawg.cpp,
// dict/trie.cpp, dict/dawg_cache.cpp, ccstruct/ratngs.cpp, ccstruct/matrix.cpp and the ccutil sources
// they need: no copies and no reimplementations. The link uses --gc-sections and -fno-access-control
// (the harness reads private state of Dict and Trie to dump it).
//
//   harness prepare <traineddata> <seed> <out_prefix>
//     Writes the files that the queries of the model need: <out_prefix>.userwords.txt,
//     <out_prefix>.userpatterns.txt, <out_prefix>.patwords.txt (the words the patterns were made from, as
//     unichar ids) and <out_prefix>.legacy.traineddata (a small traineddata with the non-LSTM dictionary
//     components, made from the LSTM ones, to run Dict::Load).
//   harness run <traineddata> <seed> <queries> <mode> <out_prefix>
//     mode is lstm (Dict::LoadLSTM), lstmuser (LoadLSTM with the user words and patterns files made by
//     prepare) or legacy (Dict::Load on <out_prefix>.legacy.traineddata). Prints one line
//     "H query kind hash" for every query: the FNV-1a hash of a text that has the result of every call
//     and the state after it (floats by their bits). The text itself is printed for the first queries
//     and when the environment variable DICT_FULL is set.
//
// The managed test (DictDifferentialTests) mirrors the query code: keep both files in step.

#include "dict.h"
#include "matrix.h"
#include "pageres.h"
#include "ratngs.h"
#include "serialis.h"
#include "tessdatamanager.h"
#include "unicharset.h"
#include "ccutil.h"

#include <algorithm>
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

const int kFullQueries = 12;
const int kMaxWordLength = 40;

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

uint64_t Fnv(const std::string &text) {
  uint64_t h = UINT64_C(14695981039346656037);
  for (unsigned char c : text) {
    h ^= c;
    h *= UINT64_C(1099511628211);
  }
  return h;
}

// ---- dumps ----------------------------------------------------------------------------------

std::string DumpPositions(const DawgPositionVector &v) {
  std::string t = Fmt("[%zu:", v.size());
  for (const auto &p : v) {
    t += Fmt(" (%d,%" PRId64 ",%d,%" PRId64 ",%d)", static_cast<int>(p.dawg_index), static_cast<int64_t>(p.dawg_ref),
             static_cast<int>(p.punc_index), static_cast<int64_t>(p.punc_ref), p.back_to_punc ? 1 : 0);
  }
  t += "]";
  return t;
}

std::string DumpIds(const std::vector<int> &ids) {
  std::string t;
  for (int id : ids) {
    t += Fmt("%d,", id);
  }
  return t;
}

std::string DumpWord(const char *tag, const WERD_CHOICE &w) {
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
  t += Fmt(" r=%08x c=%08x f=%08x p=%d a=%d s=", Bits(w.rating()), Bits(w.certainty()), Bits(w.adjust_factor()),
           static_cast<int>(w.permuter()), w.dangerous_ambig_found() ? 1 : 0);
  t += Hex(w.unichar_string());
  t += "\n";
  return t;
}

// ---- the environment of a model ------------------------------------------------------------

struct Env {
  CCUtil ccutil;
  TessdataManager mgr;
  Dict *dict = nullptr;
  std::string lang;
  std::vector<int> digits;                  // ids of the digit unichars
  std::vector<std::vector<int>> pattern_words; // words the user patterns were made from
  bool legacy = false;
};

const UNICHARSET &U(Env &e) {
  return e.ccutil.unicharset;
}

int Size(Env &e) {
  return e.ccutil.unicharset.size();
}

bool ReadFile(const std::string &name, std::string *out) {
  FILE *f = fopen(name.c_str(), "rb");
  if (f == nullptr) {
    return false;
  }
  char buffer[65536];
  size_t n;
  out->clear();
  while ((n = fread(buffer, 1, sizeof(buffer), f)) > 0) {
    out->append(buffer, n);
  }
  fclose(f);
  return true;
}

// Chooses a random dawg that is not a pattern dawg (walks in the pattern trie of the user patterns
// are not meaningful), or returns nullptr.
const Dawg *PickDawg(Env &e, Rng &r) {
  int n = e.dict->NumDawgs();
  if (n == 0) {
    return nullptr;
  }
  const Dawg *d = e.dict->GetDawg(static_cast<int>(r.below(n)));
  if (d == nullptr || d->type() == DAWG_TYPE_PATTERN) {
    return nullptr;
  }
  return d;
}

// Random walk from the root of a dawg: ids of the edges followed. Mirrored by the managed test.
std::vector<int> RandomWalk(const Dawg *dawg, Rng &r) {
  std::vector<int> ids;
  NODE_REF node = 0;
  std::vector<NodeChild> vec;
  for (int step = 0; step < kMaxWordLength; ++step) {
    vec.clear();
    dawg->unichar_ids_of(node, &vec, false);
    if (vec.empty()) {
      break;
    }
    const NodeChild &c = vec[r.below(vec.size())];
    ids.push_back(c.unichar_id);
    NODE_REF next = dawg->next_node(c.edge_ref);
    if (dawg->end_of_word(c.edge_ref) && (next == 0 || r.below(3) == 0)) {
      break;
    }
    if (next == 0) {
      break;
    }
    node = next;
  }
  return ids;
}

int RandomId(Env &e, Rng &r) {
  return static_cast<int>(r.below(Size(e)));
}

// Replaces the pattern placeholder (unichar 0) of a punctuation or number walk.
std::vector<int> FillPlaceholder(Env &e, Rng &r, const std::vector<int> &ids, bool digit) {
  std::vector<int> out;
  const Dawg *core = nullptr;
  if (!digit) {
    for (int i = 0; i < e.dict->NumDawgs(); ++i) {
      const Dawg *d = e.dict->GetDawg(i);
      if (d != nullptr && d->type() == DAWG_TYPE_WORD) {
        core = d;
        break;
      }
    }
  }
  for (int id : ids) {
    if (id != Dawg::kPatternUnicharID) {
      out.push_back(id);
    } else if (digit && !e.digits.empty()) {
      out.push_back(e.digits[r.below(e.digits.size())]);
    } else if (core != nullptr) {
      std::vector<int> w = RandomWalk(core, r);
      out.insert(out.end(), w.begin(), w.end());
    } else {
      out.push_back(RandomId(e, r));
    }
  }
  return out;
}

void Mutate(Env &e, Rng &r, std::vector<int> *ids) {
  int count = 1 + static_cast<int>(r.below(3));
  for (int m = 0; m < count; ++m) {
    unsigned op = r.below(6);
    int n = static_cast<int>(ids->size());
    if (op == 0 && n > 0) {
      int pos = static_cast<int>(r.below(n));
      int id = RandomId(e, r);
      (*ids)[pos] = id;
    } else if (op == 1 && n < kMaxWordLength) {
      int pos = static_cast<int>(r.below(n + 1));
      int id = RandomId(e, r);
      ids->insert(ids->begin() + pos, id);
    } else if (op == 2 && n > 0) {
      ids->erase(ids->begin() + r.below(n));
    } else if (op == 3 && n > 1) {
      int i = static_cast<int>(r.below(n - 1));
      std::swap((*ids)[i], (*ids)[i + 1]);
    } else if (op == 4 && n > 0) {
      int i = static_cast<int>(r.below(n));
      int id = (*ids)[i];
      unsigned which = r.below(2);
      int other = which == 0 ? U(e).to_upper(id) : U(e).to_lower(id);
      if (other >= 0 && other < Size(e)) {
        (*ids)[i] = other;
      }
    } else if (op == 5 && n > 1) {
      ids->resize(1 + r.below(n - 1));
    }
  }
}

// The words of the queries. Mirrored by the managed test.
std::vector<int> GenWord(Env &e, Rng &r) {
  std::vector<int> ids;
  unsigned kind = r.below(10);
  if (kind <= 3) {
    const Dawg *d = PickDawg(e, r);
    if (d != nullptr) {
      ids = RandomWalk(d, r);
      if (d->type() == DAWG_TYPE_PUNCTUATION) {
        ids = FillPlaceholder(e, r, ids, false);
      } else if (d->type() == DAWG_TYPE_NUMBER) {
        ids = FillPlaceholder(e, r, ids, true);
      }
    }
  } else if (kind == 4) {
    for (int i = 0; i < e.dict->NumDawgs(); ++i) {
      const Dawg *d = e.dict->GetDawg(i);
      if (d != nullptr && d->type() == DAWG_TYPE_PUNCTUATION) {
        ids = FillPlaceholder(e, r, RandomWalk(d, r), false);
        break;
      }
    }
  } else if (kind == 5) {
    for (int i = 0; i < e.dict->NumDawgs(); ++i) {
      const Dawg *d = e.dict->GetDawg(i);
      if (d != nullptr && d->type() == DAWG_TYPE_NUMBER) {
        ids = FillPlaceholder(e, r, RandomWalk(d, r), true);
        break;
      }
    }
  } else if (kind == 6) {
    int n = 1 + static_cast<int>(r.below(8));
    for (int i = 0; i < n; ++i) {
      ids.push_back(RandomId(e, r));
    }
  } else if (kind == 7) {
    if (!e.pattern_words.empty()) {
      ids = e.pattern_words[r.below(e.pattern_words.size())];
    }
  } else if (kind == 8) {
    const Dawg *d = PickDawg(e, r);
    if (d != nullptr) {
      ids = RandomWalk(d, r);
      int hyphen = U(e).unichar_to_id("-");
      if (hyphen >= 0) {
        ids.push_back(hyphen);
      }
    }
  } else {
    const Dawg *d = PickDawg(e, r);
    if (d != nullptr) {
      ids = RandomWalk(d, r);
      std::vector<int> second = RandomWalk(d, r);
      ids.insert(ids.end(), second.begin(), second.end());
    }
  }
  if (r.below(3) == 0) {
    Mutate(e, r, &ids);
  }
  if (ids.size() > static_cast<size_t>(kMaxWordLength)) {
    ids.resize(kMaxWordLength);
  }
  // The words must be valid unichar ids.
  for (int &id : ids) {
    if (id < 0 || id >= Size(e)) {
      id = 0;
    }
  }
  return ids;
}

float RandRating(Rng &r) {
  return static_cast<float>(r.below(1600)) / 16.0f;
}

float RandCertainty(Rng &r) {
  return -static_cast<float>(r.below(160)) / 16.0f;
}

WERD_CHOICE *MakeWord(Env &e, Rng &r, const std::vector<int> &ids) {
  WERD_CHOICE *w = new WERD_CHOICE(&U(e));
  for (int id : ids) {
    int blobs = 1 + static_cast<int>(r.below(3));
    float rating = RandRating(r);
    float certainty = RandCertainty(r);
    w->append_unichar_id(id, blobs, rating, certainty);
  }
  w->set_permuter(static_cast<uint8_t>(r.below(NUM_PERMUTER_TYPES)));
  return w;
}

// ---- queries ------------------------------------------------------------------------------

std::string DumpHyphenState(Env &e) {
  Dict &d = *e.dict;
  std::string t = Fmt("Y hy=%d base=%d last=%d active=", d.hyphenated() ? 1 : 0, d.hyphen_base_size(),
                      d.last_word_on_line_ ? 1 : 0);
  t += DumpPositions(d.hyphen_active_dawgs_);
  if (d.hyphen_word_ != nullptr) {
    t += "\n" + DumpWord("hy", *d.hyphen_word_);
  } else {
    t += " word=null\n";
  }
  return t;
}

// Walks the letters of ids with LetterIsOkay. Returns the text; *last_updated gets the positions after
// the last step.
std::string Walk(Env &e, Rng &r, const std::vector<int> &ids, DawgPositionVector *last_updated, bool verbose) {
  Dict &d = *e.dict;
  std::string t;
  DawgPositionVector av[2];
  bool suppress = r.below(4) == 0;
  bool use_init = r.below(2) == 0;
  if (use_init) {
    d.init_active_dawgs(&av[0], suppress);
  } else {
    d.default_dawgs(&av[0], suppress);
  }
  t += Fmt("walk n=%zu init=%d sup=%d ids=%s start=", ids.size(), use_init ? 1 : 0, suppress ? 1 : 0,
           DumpIds(ids).c_str());
  t += DumpPositions(av[0]) + "\n";
  DawgArgs args(&av[0], &av[1], NO_PERM);
  int last = static_cast<int>(ids.size()) - 1;
  if (last_updated != nullptr) {
    *last_updated = av[0];
  }
  for (int i = 0; i <= last; ++i) {
    bool word_end = r.below(8) == 0 ? i != last : i == last;
    int perm = d.LetterIsOkay(&args, U(e), ids[i], word_end);
    if (verbose) {
      t += Fmt("  step %d id=%d end=%d perm=%d ap=%d ve=%d upd=", i, ids[i], word_end ? 1 : 0, perm,
               static_cast<int>(args.permuter), args.valid_end ? 1 : 0);
      t += DumpPositions(*args.updated_dawgs) + "\n";
    }
    if (last_updated != nullptr) {
      *last_updated = *args.updated_dawgs;
    }
    if (args.updated_dawgs == &av[1]) {
      args.updated_dawgs = &av[0];
      ++(args.active_dawgs);
    } else {
      ++(args.updated_dawgs);
      args.active_dawgs = &av[0];
    }
    if (perm == NO_PERM && r.below(4) != 0) {
      break;
    }
  }
  t += Fmt("  end perm=%d ve=%d\n", static_cast<int>(args.permuter), args.valid_end ? 1 : 0);
  return t;
}

std::string QueryWalk(Env &e, Rng &r) {
  std::vector<int> ids = GenWord(e, r);
  return Walk(e, r, ids, nullptr, true);
}

std::string QueryValidWord(Env &e, Rng &r) {
  Dict &d = *e.dict;
  std::vector<int> ids = GenWord(e, r);
  WERD_CHOICE *w = MakeWord(e, r, ids);
  std::string t = Fmt("validword ids=%s\n", DumpIds(ids).c_str());
  t += Fmt("  vw=%d vwn=%d vw1=%d vwon=%d vp=%d co=%d ag=%d\n", d.valid_word(*w, false), d.valid_word(*w, true),
           d.valid_word(*w), d.valid_word_or_number(*w), d.valid_punctuation(*w) ? 1 : 0, d.case_ok(*w),
           d.absolute_garbage(*w, U(e)) ? 1 : 0);
  std::string text;
  for (int id : ids) {
    if (id >= SPECIAL_UNICHAR_CODES_COUNT) {
      text += U(e).id_to_unichar(id);
    }
  }
  t += Fmt("  str=%s vws=%d\n", Hex(text).c_str(), d.valid_word(text.c_str()));
  t += DumpWord("w", *w);
  delete w;
  return t;
}

std::string QueryHyphen(Env &e, Rng &r) {
  Dict &d = *e.dict;
  std::string t = "hyphen ";
  unsigned op = r.below(4);
  if (op == 0) {
    bool last = r.below(2) == 0;
    t += Fmt("reset last=%d\n", last ? 1 : 0);
    d.reset_hyphen_vars(last);
  } else if (op == 1) {
    std::vector<int> ids = GenWord(e, r);
    int hyphen = U(e).unichar_to_id("-");
    if (hyphen >= 0 && r.below(2) == 0) {
      ids.push_back(hyphen);
    }
    if (ids.empty()) {
      ids.push_back(RandomId(e, r));
    }
    WERD_CHOICE *w = MakeWord(e, r, ids);
    // A word with the rating of the saved one: set_hyphen_word keeps the saved word on a tie.
    bool tie = r.below(4) == 0;
    if (tie && d.hyphen_word_ != nullptr) {
      w->set_rating(d.hyphen_word_->rating());
    }
    DawgPositionVector positions;
    t += "set\n" + Walk(e, r, ids, &positions, false);
    t += DumpWord("in", *w);
    t += "  positions=" + DumpPositions(positions) + "\n";
    d.set_hyphen_word(*w, positions);
    delete w;
  } else if (op == 2) {
    std::vector<int> ids = GenWord(e, r);
    if (ids.empty()) {
      ids.push_back(RandomId(e, r));
    }
    int hyphen = U(e).unichar_to_id("-");
    if (hyphen >= 0 && r.below(2) == 0) {
      ids.push_back(hyphen);
    }
    WERD_CHOICE *w = MakeWord(e, r, ids);
    int id = ids.back();
    t += Fmt("end ids=%s he=%d he0=%d he1=%d\n", DumpIds(ids).c_str(), d.has_hyphen_end(*w) ? 1 : 0,
             d.has_hyphen_end(&U(e), id, false) ? 1 : 0, d.has_hyphen_end(&U(e), id, true) ? 1 : 0);
    delete w;
  } else {
    std::vector<int> ids = GenWord(e, r);
    WERD_CHOICE *w = MakeWord(e, r, ids);
    WERD_CHOICE copy(&U(e));
    int copy_id = RandomId(e, r);
    copy.append_unichar_id(copy_id, 1, 1.0f, -1.0f);
    d.copy_hyphen_info(&copy);
    DawgPositionVector av;
    bool ambigs = r.below(2) == 0;
    d.init_active_dawgs(&av, ambigs);
    t += Fmt("copy amb=%d\n", ambigs ? 1 : 0);
    t += DumpWord("copy", copy);
    t += "  init=" + DumpPositions(av) + "\n";
    delete w;
  }
  t += DumpHyphenState(e);
  return t;
}

std::string QueryBigram(Env &e, Rng &r) {
  Dict &d = *e.dict;
  std::vector<int> a = GenWord(e, r);
  std::vector<int> b = GenWord(e, r);
  WERD_CHOICE *w1 = MakeWord(e, r, a);
  WERD_CHOICE *w2 = MakeWord(e, r, b);
  std::string t = Fmt("bigram a=%s b=%s vb=%d vb21=%d\n", DumpIds(a).c_str(), DumpIds(b).c_str(),
                      d.valid_bigram(*w1, *w2) ? 1 : 0, d.valid_bigram(*w2, *w1) ? 1 : 0);
  delete w1;
  delete w2;
  return t;
}

std::string QueryMisc(Env &e, Rng &r) {
  Dict &d = *e.dict;
  int id = RandomId(e, r);
  std::string t = Fmt("misc id=%d cm=%d ap=%d sd=%d nd=%d\n", id, d.compound_marker(id) ? 1 : 0,
                      d.is_apostrophe(id) ? 1 : 0, d.IsSpaceDelimitedLang() ? 1 : 0, d.NumDawgs());
  for (int i = 0; i < d.NumDawgs(); ++i) {
    const Dawg *dawg = d.GetDawg(i);
    if (dawg == nullptr) {
      t += Fmt("  dawg %d null\n", i);
      continue;
    }
    NODE_REF start = 0;
    std::vector<NodeChild> vec;
    dawg->unichar_ids_of(0, &vec, false);
    EDGE_REF edge = vec.empty() ? NO_EDGE : vec[r.below(vec.size())].edge_ref;
    start = Dict::GetStartingNode(dawg, edge);
    t += Fmt("  dawg %d type=%d perm=%d cfd=%d start=%" PRId64 " pe=%" PRId64 " pu=%d un=%d\n", i,
             static_cast<int>(dawg->type()), static_cast<int>(dawg->permuter()), d.char_for_dawg(U(e), id, dawg),
             static_cast<int64_t>(start), static_cast<int64_t>(dawg->edge_char_of(0, Dawg::kPatternUnicharID, true)),
             d.GetPuncDawg() == dawg ? 1 : 0, d.GetUnambigDawg() == dawg ? 1 : 0);
  }
  t += Fmt("  vwp=");
  for (int p = 0; p < NUM_PERMUTER_TYPES; ++p) {
    t += Fmt("%d%d,", Dict::valid_word_permuter(p, false) ? 1 : 0, Dict::valid_word_permuter(p, true) ? 1 : 0);
  }
  t += "\n";
  return t;
}

std::string QueryStopper(Env &e, Rng &r) {
  Dict &d = *e.dict;
  std::vector<int> ids = GenWord(e, r);
  WERD_CHOICE *w = MakeWord(e, r, ids);
  if (r.below(3) == 0) {
    w->set_dangerous_ambig_found_(true);
  }
  unsigned pass = r.below(3);
  if (pass == 0) {
    d.SetupStopperPass1();
  } else if (pass == 1) {
    d.SetupStopperPass2();
  }
  bool no_choices = r.below(10) == 0;
  d.stopper_no_acceptable_choices.set_value(no_choices);
  XHeightConsistencyEnum xh = static_cast<XHeightConsistencyEnum>(r.below(3));
  std::string t = Fmt("stopper pass=%u noacc=%d xh=%d ids=%s\n", pass, no_choices ? 1 : 0, static_cast<int>(xh),
                      DumpIds(ids).c_str());
  t += DumpWord("w", *w);
  t += Fmt("  ac=%d lsar=%d uc=%d\n", d.AcceptableChoice(*w, xh) ? 1 : 0, d.LengthOfShortestAlphaRun(*w),
           d.UniformCertainties(*w) ? 1 : 0);
  // AcceptableResult through a WERD_RES with one or two best choices.
  WERD_RES *res = new WERD_RES;
  res->best_choice = w;
  WERD_CHOICE_IT it(&res->best_choices);
  int count = 1 + static_cast<int>(r.below(2));
  for (int i = 0; i < count; ++i) {
    it.add_to_end(new WERD_CHOICE(*w));
  }
  if (r.below(8) == 0) {
    res->best_choice = nullptr;
  }
  t += Fmt("  ar=%d count=%d null=%d\n", d.AcceptableResult(res) ? 1 : 0, count, res->best_choice == nullptr ? 1 : 0);
  res->best_choice = nullptr;
  // adjust_word on a copy.
  bool nonword = r.below(2) == 0;
  bool modify = r.below(2) == 0;
  float additional = static_cast<float>(r.below(8)) / 16.0f;
  XHeightConsistencyEnum xh2 = static_cast<XHeightConsistencyEnum>(r.below(3));
  WERD_CHOICE adjusted(*w);
  d.adjust_word(&adjusted, nonword, xh2, additional, modify, false);
  t += Fmt("  adjust nonword=%d modify=%d add=%08x xh=%d\n", nonword ? 1 : 0, modify ? 1 : 0, Bits(additional),
           static_cast<int>(xh2));
  t += DumpWord("adj", adjusted);
  delete w;
  return t;
}

std::string QueryDoc(Env &e, Rng &r) {
  Dict &d = *e.dict;
  if (!e.legacy) {
    return "doc skipped\n";
  }
  std::vector<int> ids = GenWord(e, r);
  WERD_CHOICE *w = MakeWord(e, r, ids);
  std::string t = Fmt("doc ids=%s\n", DumpIds(ids).c_str());
  bool low_threshold = r.below(2) == 0;
  d.doc_dict_pending_threshold.set_value(low_threshold ? -20.0 : 0.0);
  unsigned op = r.below(10);
  if (op == 0) {
    d.ResetDocumentDictionary();
    t += "  reset\n";
  } else {
    // Repeat the word so that pending words reach the document dictionary.
    int times = 1 + static_cast<int>(r.below(3));
    for (int i = 0; i < times; ++i) {
      d.add_document_word(*w);
    }
    t += Fmt("  added %d\n", times);
  }
  t += Fmt("  vw=%d\n", d.valid_word(*w));
  t += DumpWord("w", *w);
  delete w;
  return t;
}

std::string DumpCell(MATRIX &m, int col, int row) {
  BLOB_CHOICE_LIST *list = m.get(col, row);
  if (list == nullptr) {
    return Fmt("  cell %d,%d null\n", col, row);
  }
  std::string t = Fmt("  cell %d,%d n=%d:", col, row, list->length());
  BLOB_CHOICE_IT it(list);
  for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
    BLOB_CHOICE *c = it.data();
    MATRIX_COORD cell = c->matrix_cell();
    t += Fmt(" [u=%d r=%08x c=%08x k=%d m=%d,%d]", c->unichar_id(), Bits(c->rating()), Bits(c->certainty()),
             static_cast<int>(c->classifier()), cell.col, cell.row);
  }
  t += "\n";
  return t;
}

std::string QueryReplaceAmbig(Env &e, Rng &r) {
  Dict &d = *e.dict;
  std::vector<int> ids = GenWord(e, r);
  if (ids.size() > 6) {
    ids.resize(6);
  }
  if (ids.size() < 2) {
    while (ids.size() < 2) {
      ids.push_back(RandomId(e, r));
    }
  }
  std::string t = Fmt("replace ids=%s\n", DumpIds(ids).c_str());
  WERD_CHOICE w(&U(e));
  int total = 0;
  std::vector<int> states;
  for (int id : ids) {
    int blobs = 1 + static_cast<int>(r.below(3));
    states.push_back(blobs);
    total += blobs;
    float rating = RandRating(r);
    float certainty = RandCertainty(r);
    w.append_unichar_id(id, blobs, rating, certainty);
  }
  int bandwidth = 1 + static_cast<int>(r.below(3));
  MATRIX m(total, bandwidth);
  int col = 0;
  for (size_t i = 0; i < ids.size(); ++i) {
    int row = col + states[i] - 1;
    if (row - col + 1 > m.bandwidth()) {
      m.IncreaseBandSize(row - col + 1);
    }
    BLOB_CHOICE_LIST *list = new BLOB_CHOICE_LIST;
    BLOB_CHOICE_IT it(list);
    float rating = RandRating(r);
    float certainty = RandCertainty(r);
    BLOB_CHOICE *c = new BLOB_CHOICE(ids[i], rating, certainty, 3, 0.5f, 1.5f, 0.25f, BCC_STATIC_CLASSIFIER);
    c->set_matrix_cell(col, row);
    it.add_to_end(c);
    if (r.below(3) == 0) {
      int other_id = RandomId(e, r);
      float other_rating = RandRating(r);
      float other_certainty = RandCertainty(r);
      it.add_to_end(new BLOB_CHOICE(other_id, other_rating, other_certainty, 3, 0.5f, 1.5f, 0.25f,
                                    BCC_ADAPTED_CLASSIFIER));
    }
    m.put(col, row, list);
    col += states[i];
  }
  int n = static_cast<int>(ids.size());
  int size = 1 + static_cast<int>(r.below(std::min(n, 3)));
  int begin = static_cast<int>(r.below(n - size + 1));
  int correct = RandomId(e, r);
  if (r.below(4) == 0) {
    // The correct ngram may already have a choice in the cell it will go to.
    correct = ids[begin];
  }
  t += DumpWord("before", w);
  t += Fmt("  begin=%d size=%d correct=%d bw=%d\n", begin, size, correct, bandwidth);
  d.ReplaceAmbig(begin, size, correct, &w, &m);
  t += DumpWord("after", w);
  t += Fmt("  dim=%d bw=%d\n", m.dimension(), m.bandwidth());
  for (int c = 0; c < m.dimension(); ++c) {
    for (int rw = c; rw < std::min(m.dimension(), c + m.bandwidth()); ++rw) {
      t += DumpCell(m, c, rw);
    }
  }
  return t;
}

// ---- model loading ---------------------------------------------------------------------------

// A unicharset with Latin letters, digits and punctuation and then filler unichars up to the given size.
// The real hin and rus unicharsets have no Latin letters, so a pattern file for them cannot use the
// character classes (the escapes \\c, \\d, ...); this unicharset can, at the sizes where the six pattern
// unichars of initialize_patterns cross a power of two. Mirrored by the managed test.
void BuildSynthetic(UNICHARSET *u, int total) {
  std::vector<std::string> chars;
  for (char c = 'a'; c <= 'z'; ++c) {
    chars.push_back(std::string(1, c));
  }
  for (char c = 'A'; c <= 'Z'; ++c) {
    chars.push_back(std::string(1, c));
  }
  for (char c = '0'; c <= '9'; ++c) {
    chars.push_back(std::string(1, c));
  }
  for (const char *p : {".", ",", "-", "\\", "*", "?", "'", "/", "(", ")", ":"}) {
    chars.push_back(p);
  }
  for (const std::string &c : chars) {
    u->unichar_insert(c.c_str());
  }
  int filler = 0;
  while (u->size() < total) {
    unsigned cp = 0x4E00 + filler++;
    char utf8[4] = {static_cast<char>(0xE0 | (cp >> 12)), static_cast<char>(0x80 | ((cp >> 6) & 0x3F)),
                    static_cast<char>(0x80 | (cp & 0x3F)), 0};
    u->unichar_insert(utf8);
  }
  for (size_t i = 0; i < chars.size(); ++i) {
    int id = u->unichar_to_id(chars[i].c_str());
    char c = chars[i][0];
    if (i < 52) {
      u->set_isalpha(id, true);
      u->set_script(id, "Latin");
      if (c >= 'a' && c <= 'z') {
        u->set_islower(id, true);
        u->set_other_case(id, u->unichar_to_id(std::string(1, static_cast<char>(c - 'a' + 'A')).c_str()));
      } else {
        u->set_isupper(id, true);
        u->set_other_case(id, u->unichar_to_id(std::string(1, static_cast<char>(c - 'A' + 'a')).c_str()));
      }
    } else if (i < 62) {
      u->set_isdigit(id, true);
      u->set_script(id, "Common");
    } else {
      u->set_ispunctuation(id, true);
      u->set_script(id, "Common");
    }
  }
  for (int id = u->unichar_to_id("a") + 0; id < u->size(); ++id) {
    if (id >= SPECIAL_UNICHAR_CODES_COUNT + static_cast<int>(chars.size())) {
      u->set_isalpha(id, true);
      u->set_script(id, "Common");
    }
  }
  u->post_load_setup();
}

std::string LangOf(const std::string &path) {
  size_t slash = path.find_last_of("/\\");
  std::string base = slash == std::string::npos ? path : path.substr(slash + 1);
  size_t dot = base.find('.');
  return dot == std::string::npos ? base : base.substr(0, dot);
}

bool LoadUnicharset(Env &e, TessdataType type) {
  TFile file;
  if (!e.mgr.GetComponent(type, &file)) {
    return false;
  }
  return e.ccutil.unicharset.load_from_file(&file, false);
}

std::string DumpTrie(Trie *t) {
  std::string out = Fmt("  trie nodes=%zu edges=%" PRIu64 " usize=%d fsb=%d nsb=%d lmask=%016" PRIx64
                        " nmask=%016" PRIx64 " fmask=%016" PRIx64 "\n",
                        t->nodes_.size(), static_cast<uint64_t>(t->num_edges_), t->unicharset_size_,
                        t->flag_start_bit_, t->next_node_start_bit_, static_cast<uint64_t>(t->letter_mask_),
                        static_cast<uint64_t>(t->next_node_mask_), static_cast<uint64_t>(t->flags_mask_));
  out += Fmt("  patterns a=%d d=%d n=%d p=%d l=%d u=%d init=%d\n", t->alpha_pattern_, t->digit_pattern_,
             t->alphanum_pattern_, t->punc_pattern_, t->lower_pattern_, t->upper_pattern_,
             t->initialized_patterns_ ? 1 : 0);
  // The pattern ids that do not fit in the letter bits of the edges (the masks are those of the size the
  // trie was made with, not of the size after initialize_patterns).
  std::string over = "  overflow:";
  const int ids[6] = {t->alpha_pattern_, t->digit_pattern_, t->alphanum_pattern_,
                      t->punc_pattern_, t->lower_pattern_, t->upper_pattern_};
  for (int id : ids) {
    over += Fmt(" %d:%d", id, (static_cast<uint64_t>(id) & ~t->letter_mask_) != 0 ? 1 : 0);
  }
  out += over + "\n";
  uint64_t h = UINT64_C(14695981039346656037);
  for (size_t n = 0; n < t->nodes_.size(); ++n) {
    for (int dir = 0; dir < 2; ++dir) {
      const auto &edges = dir == 0 ? t->nodes_[n]->forward_edges : t->nodes_[n]->backward_edges;
      h = (h ^ (edges.size() + 1000 * dir)) * UINT64_C(1099511628211);
      for (auto edge : edges) {
        h = (h ^ static_cast<uint64_t>(edge)) * UINT64_C(1099511628211);
      }
    }
  }
  out += Fmt("  edgehash=%016" PRIx64 "\n", h);
  size_t max_edges = 0;
  for (size_t n = 0; n < t->nodes_.size(); ++n) {
    max_edges = std::max(max_edges, t->nodes_[n]->forward_edges.size());
  }
  out += Fmt("  maxedges=%zu limit=%" PRIu64 "\n", max_edges, static_cast<uint64_t>(t->letter_mask_) + 1);
  size_t limit = std::min<size_t>(t->nodes_.size(), 40);
  for (size_t n = 0; n < limit; ++n) {
    out += Fmt("  node %zu F:", n);
    size_t shown = 0;
    for (auto edge : t->nodes_[n]->forward_edges) {
      if (shown++ >= 12) {
        break;
      }
      out += Fmt(" %" PRIx64, static_cast<uint64_t>(edge));
    }
    out += "\n";
  }
  return out;
}

void PrintSetup(Env &e, const char *mode) {
  Dict &d = *e.dict;
  printf("U %d mode=%s lang=%s\n", Size(e), mode, e.lang.c_str());
  for (int i = 0; i < d.NumDawgs(); ++i) {
    const Dawg *dawg = d.GetDawg(i);
    if (dawg == nullptr) {
      printf("D %d null\n", i);
      continue;
    }
    printf("D %d type=%d perm=%d lang=%s succ=", i, static_cast<int>(dawg->type()), static_cast<int>(dawg->permuter()),
           dawg->lang().c_str());
    for (int s : *d.successors_[i]) {
      printf("%d,", s);
    }
    printf("\n");
    if (dawg->type() == DAWG_TYPE_PATTERN) {
      std::string text = DumpTrie(static_cast<Trie *>(const_cast<Dawg *>(dawg)));
      fputs(text.c_str(), stdout);
    }
  }
  // The ids of the characters that a pattern file needs for the escapes (the whole rest of a pattern
  // must be encodable for the pattern to be read).
  printf("E");
  for (const char *c : {"\\", "*", "c", "d", "n", "p", "a", "A"}) {
    printf(" %d", U(e).unichar_to_id(c));
  }
  printf("\n");
  printf("B bigram=%d freq=%d unambig=%d punc=%d doc=%d pending=%d\n", d.bigram_dawg_ != nullptr ? 1 : 0,
         d.freq_dawg_ != nullptr ? 1 : 0, d.unambig_dawg_ != nullptr ? 1 : 0, d.punc_dawg_ != nullptr ? 1 : 0,
         d.document_words_ != nullptr ? 1 : 0, d.pending_words_ != nullptr ? 1 : 0);
}

bool ReadPatternWords(const std::string &path, Env *e) {
  std::string data;
  if (!ReadFile(path, &data)) {
    return false;
  }
  size_t pos = 0;
  while (pos < data.size()) {
    size_t end = data.find('\n', pos);
    if (end == std::string::npos) {
      end = data.size();
    }
    std::string line = data.substr(pos, end - pos);
    pos = end + 1;
    std::vector<int> ids;
    size_t p = 0;
    while (p < line.size()) {
      size_t comma = line.find(',', p);
      if (comma == std::string::npos) {
        break;
      }
      ids.push_back(atoi(line.substr(p, comma - p).c_str()));
      p = comma + 1;
    }
    if (!ids.empty()) {
      e->pattern_words.push_back(ids);
    }
  }
  return true;
}

int RunQueries(const char *model, uint64_t seed, int queries, const std::string &mode, const std::string &prefix,
               bool full) {
  Env e;
  e.lang = LangOf(model);
  e.ccutil.lang = e.lang;
  std::string traineddata = model;
  if (mode == "legacy") {
    traineddata = prefix + ".legacy.traineddata";
    e.legacy = true;
  }
  bool synthetic = strncmp(model, "synthetic:", 10) == 0;
  if (synthetic) {
    e.lang = "syn";
    e.ccutil.lang = e.lang;
    BuildSynthetic(&e.ccutil.unicharset, atoi(model + 10));
  } else {
    if (!e.mgr.Init(traineddata.c_str())) {
      fprintf(stderr, "cannot read %s\n", traineddata.c_str());
      return 1;
    }
    if (!LoadUnicharset(e, e.legacy ? TESSDATA_UNICHARSET : TESSDATA_LSTM_UNICHARSET)) {
      fprintf(stderr, "cannot load the unicharset of %s\n", traineddata.c_str());
      return 1;
    }
  }
  int size_before = Size(e);
  e.dict = new Dict(&e.ccutil);
  if (mode == "lstmuser") {
    e.dict->user_words_file.set_value(prefix + ".userwords.txt");
    e.dict->user_patterns_file.set_value(prefix + ".userpatterns.txt");
    if (!ReadPatternWords(prefix + ".patwords.txt", &e)) {
      fprintf(stderr, "cannot read %s.patwords.txt\n", prefix.c_str());
      return 1;
    }
  }
  if (getenv("DICT_DAWG_DEBUG") != nullptr) {
    e.dict->dawg_debug_level.set_value(atoi(getenv("DICT_DAWG_DEBUG")));
  }
  e.dict->SetupForLoad(nullptr);
  if (e.legacy) {
    e.dict->Load(e.lang, &e.mgr);
  } else {
    e.dict->LoadLSTM(e.lang, &e.mgr);
  }
  if (!e.dict->FinishLoad()) {
    fprintf(stderr, "no dictionaries in %s\n", traineddata.c_str());
    return 1;
  }
  for (int id = 0; id < Size(e); ++id) {
    if (U(e).get_isdigit(id)) {
      e.digits.push_back(id);
    }
  }
  printf("MODE %s size_before=%d\n", mode.c_str(), size_before);
  PrintSetup(e, mode.c_str());
  for (int q = 0; q < queries; ++q) {
    Rng r(seed + static_cast<uint64_t>(q) * UINT64_C(1000003));
    unsigned pick = r.below(100);
    unsigned kind;
    std::string text;
    if (pick < 35) {
      kind = 0;
      text = QueryWalk(e, r);
    } else if (pick < 55) {
      kind = 1;
      text = QueryValidWord(e, r);
    } else if (pick < 67) {
      kind = 2;
      text = QueryHyphen(e, r);
    } else if (pick < 72) {
      kind = 3;
      text = QueryBigram(e, r);
    } else if (pick < 80) {
      kind = 4;
      text = QueryMisc(e, r);
    } else if (pick < 92) {
      kind = 5;
      text = QueryStopper(e, r);
    } else if (pick < 96) {
      kind = 6;
      text = QueryDoc(e, r);
    } else {
      kind = 7;
      text = QueryReplaceAmbig(e, r);
    }
    text += DumpHyphenState(e);
    printf("H %d %u %016" PRIx64 "\n", q, kind, Fnv(text));
    if (full || q < kFullQueries) {
      fputs(text.c_str(), stdout);
    }
  }
  printf("END\n");
  delete e.dict;
  return 0;
}

// ---- prepare ---------------------------------------------------------------------------------

std::string IdsToUtf8(Env &e, const std::vector<int> &ids) {
  std::string s;
  for (int id : ids) {
    s += U(e).id_to_unichar(id);
  }
  return s;
}

bool OkForFile(Env &e, const std::vector<int> &ids) {
  if (ids.empty()) {
    return false;
  }
  for (int id : ids) {
    if (id < SPECIAL_UNICHAR_CODES_COUNT || id >= Size(e)) {
      return false;
    }
    const char *s = U(e).id_to_unichar(id);
    if (s[0] == '\\' || s[0] == '\n' || s[0] == '\r' || s[0] == ' ' || s[0] == '\t' || s[0] == '*') {
      return false;
    }
  }
  return true;
}

void WriteString(const std::string &path, const std::string &data) {
  FILE *f = fopen(path.c_str(), "wb");
  if (f == nullptr) {
    fprintf(stderr, "cannot write %s\n", path.c_str());
    exit(1);
  }
  fwrite(data.data(), 1, data.size(), f);
  fclose(f);
}

std::string PatternOf(Env &e, Rng &r, const std::vector<int> &ids) {
  std::string p;
  for (int id : ids) {
    unsigned how = r.below(3);
    if (how == 0 && U(e).get_isdigit(id)) {
      p += r.below(2) == 0 ? "\\d" : "\\n";
    } else if (how == 0 && U(e).get_isalpha(id)) {
      unsigned c = r.below(4);
      if (c == 0) {
        p += "\\c";
      } else if (c == 1) {
        p += "\\n";
      } else if (c == 2) {
        p += U(e).get_islower(id) ? "\\a" : (U(e).get_isupper(id) ? "\\A" : "\\c");
      } else {
        p += U(e).get_isupper(id) ? "\\A" : (U(e).get_islower(id) ? "\\a" : "\\c");
      }
    } else if (how == 0 && U(e).get_ispunctuation(id)) {
      p += "\\p";
    } else {
      p += U(e).id_to_unichar(id);
    }
    if (r.below(12) == 0) {
      p += "\\*";
    }
  }
  return p;
}

SquishedDawg *BuildDawg(Env &e, DawgType type, PermuterType perm, const std::vector<std::vector<int>> &words) {
  Trie trie(type, e.lang, perm, Size(e), 0);
  for (const auto &ids : words) {
    WERD_CHOICE w(&U(e));
    for (int id : ids) {
      w.append_unichar_id(id, 1, 0.0f, 0.0f);
    }
    trie.add_word_to_dawg(w);
  }
  return trie.trie_to_dawg();
}

int Prepare(const char *model, uint64_t seed, const std::string &prefix) {
  Env e;
  e.lang = LangOf(model);
  e.ccutil.lang = e.lang;
  bool synthetic = strncmp(model, "synthetic:", 10) == 0;
  if (synthetic) {
    e.lang = "syn";
    e.ccutil.lang = e.lang;
    BuildSynthetic(&e.ccutil.unicharset, atoi(model + 10));
  } else if (!e.mgr.Init(model) || !LoadUnicharset(e, TESSDATA_LSTM_UNICHARSET)) {
    fprintf(stderr, "cannot read %s\n", model);
    return 1;
  }
  e.dict = new Dict(&e.ccutil);
  e.dict->SetupForLoad(nullptr);
  if (!synthetic) {
    e.dict->LoadLSTM(e.lang, &e.mgr);
    if (!e.dict->FinishLoad()) {
      fprintf(stderr, "no dictionaries in %s\n", model);
      return 1;
    }
  }
  Rng r(seed);
  // The word dawg (if any) of the model.
  const Dawg *word_dawg = nullptr;
  for (int i = 0; !synthetic && i < e.dict->NumDawgs(); ++i) {
    if (e.dict->GetDawg(i)->type() == DAWG_TYPE_WORD) {
      word_dawg = e.dict->GetDawg(i);
    }
  }
  if (word_dawg == nullptr && !synthetic) {
    fprintf(stderr, "no word dawg in %s\n", model);
    return 1;
  }
  std::vector<std::vector<int>> words;
  for (int tries = 0; synthetic && tries < 400; ++tries) {
    // Words of Latin letters, the first 52 unichars after the special ones.
    std::vector<int> ids;
    int length = 2 + static_cast<int>(r.below(7));
    for (int i = 0; i < length; ++i) {
      ids.push_back(SPECIAL_UNICHAR_CODES_COUNT + static_cast<int>(r.below(52)));
    }
    words.push_back(ids);
  }
  for (int tries = 0; !synthetic && tries < 20000 && words.size() < 3000; ++tries) {
    std::vector<int> ids = RandomWalk(word_dawg, r);
    if (OkForFile(e, ids)) {
      words.push_back(ids);
    }
  }
  // user words
  std::string text;
  for (size_t i = 0; i < words.size() && i < 300; ++i) {
    text += IdsToUtf8(e, words[i]) + "\n";
  }
  WriteString(prefix + ".userwords.txt", text);
  // user patterns, made from words
  std::string patterns;
  std::string patwords;
  int count = 0;
  // At most 40 patterns for the synthetic unicharsets: with more, a pattern that starts with a character
  // class whose unichar does not fit in the letter bits is added to the root node again and again (it is
  // never found), and the root node gets more than 2^flag_start_bit edges. An EDGE_REF cannot hold such an
  // edge index: the trie then reads outside of its vectors (undefined behavior upstream, garbage values).
  // DICT_SYNTH_PATTERNS=200 makes that case, for the report.
  int max_patterns = synthetic ? 40 : 200;
  if (synthetic && getenv("DICT_SYNTH_PATTERNS") != nullptr) {
    max_patterns = atoi(getenv("DICT_SYNTH_PATTERNS"));
  }
  for (size_t i = 0; i < words.size() && count < max_patterns; ++i) {
    if (words[i].size() > 12) {
      continue;
    }
    patterns += PatternOf(e, r, words[i]) + "\n";
    for (int id : words[i]) {
      patwords += Fmt("%d,", id);
    }
    patwords += "\n";
    ++count;
  }
  patterns += "\\d\\d\\d-\\d\\d\\d\\d\n\\p\\c\\*\\p\n";
  WriteString(prefix + ".userpatterns.txt", patterns);
  WriteString(prefix + ".patwords.txt", patwords);
  if (synthetic) {
    printf("prepared %s: %zu words, %d patterns\n", model, words.size(), count);
    delete e.dict;
    return 0;
  }
  // legacy traineddata: unicharset, punc, system (small), number, freq, unambig, bigram
  TessdataManager legacy;
  auto copy = [&](TessdataType from, TessdataType to) {
    const std::vector<char> &data = e.mgr.entries_[from];
    if (!data.empty()) {
      legacy.OverwriteEntry(to, data.data(), static_cast<int>(data.size()));
    }
  };
  copy(TESSDATA_LSTM_UNICHARSET, TESSDATA_UNICHARSET);
  copy(TESSDATA_LSTM_PUNC_DAWG, TESSDATA_PUNC_DAWG);
  copy(TESSDATA_LSTM_NUMBER_DAWG, TESSDATA_NUMBER_DAWG);
  auto store = [&](TessdataType type, SquishedDawg *dawg) {
    std::vector<char> data;
    TFile fp;
    fp.OpenWrite(&data);
    dawg->write_squished_dawg(&fp);
    legacy.OverwriteEntry(type, data.data(), static_cast<int>(data.size()));
    delete dawg;
  };
  std::vector<std::vector<int>> system_words(words.begin(), words.begin() + std::min<size_t>(words.size(), 3000));
  store(TESSDATA_SYSTEM_DAWG, BuildDawg(e, DAWG_TYPE_WORD, SYSTEM_DAWG_PERM, system_words));
  std::vector<std::vector<int>> freq_words(words.begin(), words.begin() + std::min<size_t>(words.size(), 600));
  store(TESSDATA_FREQ_DAWG, BuildDawg(e, DAWG_TYPE_WORD, FREQ_DAWG_PERM, freq_words));
  std::vector<std::vector<int>> unambig_words;
  for (size_t i = 0; i < words.size() && unambig_words.size() < 300; i += 7) {
    unambig_words.push_back(words[i]);
  }
  store(TESSDATA_UNAMBIG_DAWG, BuildDawg(e, DAWG_TYPE_WORD, SYSTEM_DAWG_PERM, unambig_words));
  std::vector<std::vector<int>> bigrams;
  for (size_t i = 0; i + 1 < words.size() && bigrams.size() < 1500; i += 2) {
    std::vector<int> b = words[i];
    b.push_back(UNICHAR_SPACE);
    b.insert(b.end(), words[i + 1].begin(), words[i + 1].end());
    bigrams.push_back(b);
  }
  store(TESSDATA_BIGRAM_DAWG, BuildDawg(e, DAWG_TYPE_WORD, COMPOUND_PERM, bigrams));
  std::vector<char> out;
  legacy.Serialize(&out);
  WriteString(prefix + ".legacy.traineddata", std::string(out.data(), out.size()));
  printf("prepared %s: %zu words, %d patterns, legacy %zu bytes\n", model, words.size(), count, out.size());
  delete e.dict;
  return 0;
}

}  // namespace

int main(int argc, char **argv) {
  bool full = getenv("DICT_FULL") != nullptr;
  if (argc == 5 && strcmp(argv[1], "prepare") == 0) {
    return Prepare(argv[2], strtoull(argv[3], nullptr, 10), argv[4]);
  }
  if (argc == 7 && strcmp(argv[1], "run") == 0) {
    return RunQueries(argv[2], strtoull(argv[3], nullptr, 10), atoi(argv[4]), argv[5], argv[6], full);
  }
  fprintf(stderr,
          "usage: harness prepare <traineddata> <seed> <out_prefix> | run <traineddata> <seed> <queries> "
          "<lstm|lstmuser|legacy> <out_prefix>\n");
  return 2;
}
