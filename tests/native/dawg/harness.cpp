// Native reference for the dictionary differential tests (M2.2). Built in CI against the real
// upstream Tesseract 5.5.5 dict/dawg.cpp, dict/trie.cpp, ccstruct/ratngs.cpp and the ccutil
// sources they need (no copies, no reimplementations; the link uses --gc-sections so that the
// parts of ratngs.cpp that need the blob classes are not linked, none of them is called).
//
//   harness squished <unicharset> <dawg-file> <word|punc|number>
//     Loads a squished dawg component extracted with combine_tessdata -u and prints:
//       WORDS <count> <hash> <word_in_dawg hits> <prefix hits>   all words of iterate_words,
//             with word_in_dawg and prefix_in_dawg of each (hash over ids and results),
//       P <len> <ids> <word_in_dawg> <prefix false> <prefix true>   probes: random words and
//             mutations of real words,
//       WALK / U / V / E / T lines  edge walks (unichar_ids_of, edge_char_of, next_node,
//             end_of_word, edge_letter, pattern_loop_edge) from node 0 and from the targets
//             of random edges.
//
//   harness trie <unicharset> <fixed-words> <fixed-patterns> <dawg-file|-> <word|punc|number> <out-prefix>
//     Builds tries and prints the complete node and edge structure of each, followed by the
//     same probes and walks as above:
//       - the fixed word list with each of the three reverse policies,
//       - the words of the dawg (every k-th word, at most 1500; written to
//         <out-prefix>.words.txt) with the policy used by Dict::Load,
//       - the fixed pattern list and a pattern list made from those words (written to
//         <out-prefix>.patterns.txt), after initialize_patterns.
//     With "-" as dawg-file only the fixed lists are used.
//
// The random choices use splitmix64 with the seeds below; the managed test
// (DawgReferenceTests / DawgProbe) makes the same choices in the same order.

#include "dawg.h"
#include "trie.h"
#include "ratngs.h"
#include "unicharset.h"
#include "serialis.h"

#include <cinttypes>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <functional>
#include <string>
#include <vector>

using namespace tesseract;

namespace {

struct Rng {
  explicit Rng(uint64_t seed) : s(seed) {}
  uint64_t next() {
    s += 0x9E3779B97F4A7C15ULL;
    uint64_t z = s;
    z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ULL;
    z = (z ^ (z >> 27)) * 0x94D049BB133111EBULL;
    return z ^ (z >> 31);
  }
  uint32_t below(uint32_t n) {
    return static_cast<uint32_t>((next() >> 11) % n);
  }
  uint64_t s;
};

struct Fnv {
  uint64_t h = 0xcbf29ce484222325ULL;
  void byte(uint8_t b) {
    h ^= b;
    h *= 0x100000001b3ULL;
  }
  void word(const std::vector<int> &ids, bool in, bool pre) {
    for (int id : ids) {
      uint32_t v = static_cast<uint32_t>(id);
      for (int i = 0; i < 4; ++i) {
        byte(static_cast<uint8_t>(v >> (8 * i)));
      }
    }
    byte(0xFF);
    byte(in ? 1 : 0);
    byte(pre ? 1 : 0);
  }
};

using Words = std::vector<std::vector<int>>;

const uint64_t kSquishedSeed = 0x5EED0001ULL;
const uint64_t kTrieSeed = 0x5EED0002ULL;
const int kNumProbes = 1500;
const int kNumWalks = 120;
const int kMaxSteps = 8;
const int kTrieProbes = 500;
const int kTrieWalks = 60;
const size_t kMaxCorpusWords = 1500;

WERD_CHOICE MakeWord(const UNICHARSET &u, const std::vector<int> &ids) {
  WERD_CHOICE w(&u);
  for (int id : ids) {
    w.append_unichar_id(id, 1, 0.0f, 0.0f);
  }
  return w;
}

std::string Ids(const std::vector<int> &ids) {
  std::string s;
  for (size_t i = 0; i < ids.size(); ++i) {
    if (i > 0) {
      s += ",";
    }
    s += std::to_string(ids[i]);
  }
  return s.empty() ? "-" : s;
}

// All words of the dawg, in iterate_words order, with the summary line.
Words CollectWords(const Dawg &dawg, const UNICHARSET &u, const char *tag) {
  Words words;
  dawg.iterate_words(u, std::function<void(const WERD_CHOICE *)>([&](const WERD_CHOICE *w) {
                       std::vector<int> ids;
                       for (unsigned i = 0; i < w->length(); ++i) {
                         ids.push_back(w->unichar_id(i));
                       }
                       words.push_back(ids);
                     }));
  Fnv fnv;
  size_t in_hits = 0;
  size_t pre_hits = 0;
  for (const auto &ids : words) {
    WERD_CHOICE w = MakeWord(u, ids);
    bool in = dawg.word_in_dawg(w);
    bool pre = dawg.prefix_in_dawg(w, false);
    in_hits += in ? 1 : 0;
    pre_hits += pre ? 1 : 0;
    fnv.word(ids, in, pre);
  }
  printf("WORDS %s %zu %016" PRIx64 " %zu %zu\n", tag, words.size(), fnv.h, in_hits, pre_hits);
  return words;
}

void PrintChildren(char kind, NODE_REF node, const NodeChildVector &children) {
  printf("%c %" PRId64 " %zu", kind, static_cast<int64_t>(node), children.size());
  for (const auto &c : children) {
    printf(" %d:%" PRId64, c.unichar_id, static_cast<int64_t>(c.edge_ref));
  }
  printf("\n");
}

void RunProbes(const Dawg &dawg, const UNICHARSET &u, int id_range, const Words &words, Rng &rng,
               int num_probes) {
  for (int i = 0; i < num_probes; ++i) {
    std::vector<int> ids;
    if (i % 2 == 0 || words.empty()) {
      uint32_t len = 1 + rng.below(8);
      for (uint32_t k = 0; k < len; ++k) {
        ids.push_back(static_cast<int>(rng.below(id_range)));
      }
    } else {
      ids = words[rng.below(words.size())];
      uint32_t m = rng.below(4);
      if (m == 0) {
        // The position is drawn first, then the replacement (the order is fixed explicitly
        // because C++ and C# order the operands of an assignment differently).
        uint32_t position = rng.below(ids.size());
        ids[position] = static_cast<int>(rng.below(id_range));
      } else if (m == 1) {
        if (ids.size() > 1) {
          ids.resize(1 + rng.below(ids.size() - 1));
        }
      } else if (m == 2) {
        ids.push_back(static_cast<int>(rng.below(id_range)));
      } else {
        if (ids.size() > 1) {
          ids.erase(ids.begin() + rng.below(ids.size()));
        }
      }
    }
    WERD_CHOICE w = MakeWord(u, ids);
    printf("P %zu %s %d %d %d\n", ids.size(), Ids(ids).c_str(), dawg.word_in_dawg(w) ? 1 : 0,
           dawg.prefix_in_dawg(w, false) ? 1 : 0, dawg.prefix_in_dawg(w, true) ? 1 : 0);
  }
}

void RunWalks(const Dawg &dawg, int id_range, Rng &rng, int num_walks,
              const std::function<NODE_REF(Rng &)> &pick_start) {
  for (int walk = 0; walk < num_walks; ++walk) {
    NODE_REF node = (walk % 3 == 0) ? 0 : pick_start(rng);
    printf("WALK %d %" PRId64 "\n", walk, static_cast<int64_t>(node));
    for (int step = 0; step < kMaxSteps; ++step) {
      NodeChildVector all;
      NodeChildVector ends;
      dawg.unichar_ids_of(node, &all, false);
      dawg.unichar_ids_of(node, &ends, true);
      PrintChildren('U', node, all);
      PrintChildren('V', node, ends);
      if (all.empty()) {
        break;
      }
      uint32_t r = rng.below(4);
      int id;
      bool word_end;
      EDGE_REF follow;
      if (r < 3) {
        id = all[rng.below(all.size())].unichar_id;
        EDGE_REF e0 = dawg.edge_char_of(node, id, false);
        EDGE_REF e1 = dawg.edge_char_of(node, id, true);
        printf("E %" PRId64 " %d 0 %" PRId64 "\n", static_cast<int64_t>(node), id,
               static_cast<int64_t>(e0));
        printf("E %" PRId64 " %d 1 %" PRId64 "\n", static_cast<int64_t>(node), id,
               static_cast<int64_t>(e1));
        follow = e0;
        word_end = false;
      } else {
        id = static_cast<int>(rng.below(id_range));
        word_end = rng.below(2) == 1;
        follow = dawg.edge_char_of(node, id, word_end);
        printf("E %" PRId64 " %d %d %" PRId64 "\n", static_cast<int64_t>(node), id,
               word_end ? 1 : 0, static_cast<int64_t>(follow));
      }
      if (follow == NO_EDGE) {
        break;
      }
      printf("T %" PRId64 " %d %d %" PRId64 " %" PRId64 " %" PRId64 "\n",
             static_cast<int64_t>(follow), dawg.edge_letter(follow), dawg.end_of_word(follow) ? 1 : 0,
             static_cast<int64_t>(dawg.next_node(follow)),
             static_cast<int64_t>(dawg.pattern_loop_edge(follow, id, false)),
             static_cast<int64_t>(dawg.pattern_loop_edge(follow, id, word_end)));
      node = dawg.next_node(follow);
      if (node == 0) {
        break;
      }
    }
  }
}

DawgType ParseType(const char *name, PermuterType *perm) {
  if (strcmp(name, "punc") == 0) {
    *perm = PUNC_PERM;
    return DAWG_TYPE_PUNCTUATION;
  }
  if (strcmp(name, "number") == 0) {
    *perm = NUMBER_PERM;
    return DAWG_TYPE_NUMBER;
  }
  *perm = SYSTEM_DAWG_PERM;
  return DAWG_TYPE_WORD;
}

bool LoadDawg(const char *path, const char *type_name, SquishedDawg **dawg) {
  PermuterType perm;
  DawgType type = ParseType(type_name, &perm);
  TFile file;
  if (!file.Open(path, nullptr)) {
    fprintf(stderr, "cannot open %s\n", path);
    return false;
  }
  *dawg = new SquishedDawg(type, "lang", perm, 0);
  if (!(*dawg)->Load(&file)) {
    fprintf(stderr, "cannot load %s\n", path);
    return false;
  }
  return true;
}

int RunSquished(const char *unicharset_path, const char *dawg_path, const char *type_name) {
  UNICHARSET u;
  if (!u.load_from_file(unicharset_path)) {
    fprintf(stderr, "cannot load unicharset %s\n", unicharset_path);
    return 1;
  }
  SquishedDawg *dawg = nullptr;
  if (!LoadDawg(dawg_path, type_name, &dawg)) {
    return 1;
  }
  printf("SQUISHED %s unicharset=%d edges=%u\n", type_name, static_cast<int>(u.size()),
         dawg->NumEdges());
  Words words = CollectWords(*dawg, u, "dawg");
  Rng rng(kSquishedSeed);
  RunProbes(*dawg, u, u.size(), words, rng, kNumProbes);
  RunWalks(*dawg, u.size(), rng, kNumWalks, [&](Rng &r) {
    EDGE_REF e = r.below(dawg->NumEdges());
    return dawg->next_node(e);
  });
  delete dawg;
  return 0;
}

// Exposes the protected state of the trie for the dump.
class TrieProbe : public Trie {
public:
  using Trie::Trie;
  size_t NodeCount() const {
    return nodes_.size();
  }
  bool Sane() const {
    return static_cast<uint64_t>(unicharset_size_) <= letter_mask_;
  }
  void Dump(const char *tag) const {
    printf("TRIE %s\n", tag);
    printf("SIZES nodes=%zu edges=%" PRIu64 " unicharset_size=%d freelist=%zu\n", nodes_.size(),
           num_edges_, unicharset_size_, root_back_freelist_.size());
    printf("PATTERNS %d %d %d %d %d %d %d\n", alpha_pattern_, digit_pattern_, alphanum_pattern_,
           punc_pattern_, lower_pattern_, upper_pattern_, initialized_patterns_ ? 1 : 0);
    printf("FREELIST");
    for (auto index : root_back_freelist_) {
      printf(" %" PRId64, static_cast<int64_t>(index));
    }
    printf("\n");
    for (size_t i = 0; i < nodes_.size(); ++i) {
      printf("N %zu F", i);
      for (auto edge : nodes_[i]->forward_edges) {
        printf(" %016" PRIx64, edge);
      }
      printf(" B");
      for (auto edge : nodes_[i]->backward_edges) {
        printf(" %016" PRIx64, edge);
      }
      printf("\n");
    }
  }
};

bool WriteWordsFile(const std::string &path, const std::vector<std::string> &lines) {
  FILE *f = fopen(path.c_str(), "wb");
  if (f == nullptr) {
    return false;
  }
  for (const auto &line : lines) {
    fwrite(line.data(), 1, line.size(), f);
    fputc('\n', f);
  }
  return fclose(f) == 0;
}

// A pattern for a word: character classes for letters, digits and punctuation, with a
// repetition marker after some of them.
std::string MakePattern(const UNICHARSET &u, const std::vector<int> &ids, Rng &rng) {
  std::string pattern;
  for (int id : ids) {
    if (u.get_isdigit(id)) {
      pattern += "\\d";
    } else if (u.get_islower(id)) {
      pattern += "\\a";
    } else if (u.get_isupper(id)) {
      pattern += "\\A";
    } else if (u.get_isalpha(id)) {
      pattern += "\\c";
    } else if (u.get_ispunctuation(id)) {
      pattern += "\\p";
    } else {
      std::string ch = u.id_to_unichar_ext(id);
      if (ch == "\\") {
        pattern += "\\\\";
      } else {
        pattern += ch;
      }
    }
    if (rng.below(5) == 0) {
      pattern += "\\*";
    }
  }
  return pattern;
}

void RunTrie(TrieProbe &trie, const UNICHARSET &u, const char *tag, uint64_t seed) {
  trie.Dump(tag);
  Words words = CollectWords(trie, u, "trie");
  Rng rng(seed);
  int range = u.size();
  RunProbes(trie, u, range, words, rng, kTrieProbes);
  size_t nodes = trie.NodeCount();
  RunWalks(trie, range, rng, kTrieWalks, [&](Rng &r) { return static_cast<NODE_REF>(r.below(nodes)); });
  // The pattern classes of every unichar id.
  for (int id = 0; id < u.size(); ++id) {
    std::vector<UNICHAR_ID> vec;
    trie.unichar_id_to_patterns(id, u, &vec);
    printf("C %d %s\n", id, Ids(vec).c_str());
  }
}

int RunTries(const char *unicharset_path, const char *fixed_words, const char *fixed_patterns,
             const char *dawg_path, const char *type_name, const std::string &prefix) {
  UNICHARSET base;
  if (!base.load_from_file(unicharset_path)) {
    fprintf(stderr, "cannot load unicharset %s\n", unicharset_path);
    return 1;
  }
  printf("UNICHARSET size=%d\n", static_cast<int>(base.size()));

  // Words and patterns from the dawg.
  std::vector<std::string> corpus_words;
  std::vector<std::string> corpus_patterns;
  if (strcmp(dawg_path, "-") != 0) {
    SquishedDawg *dawg = nullptr;
    if (!LoadDawg(dawg_path, type_name, &dawg)) {
      return 1;
    }
    std::vector<std::vector<int>> all;
    dawg->iterate_words(base, std::function<void(const WERD_CHOICE *)>([&](const WERD_CHOICE *w) {
                          std::vector<int> ids;
                          for (unsigned i = 0; i < w->length(); ++i) {
                            ids.push_back(w->unichar_id(i));
                          }
                          all.push_back(ids);
                        }));
    size_t stride = all.size() / kMaxCorpusWords;
    if (stride < 1) {
      stride = 1;
    }
    Rng pattern_rng(0x5EED0003ULL);
    for (size_t i = 0; i < all.size() && corpus_words.size() < kMaxCorpusWords; i += stride) {
      WERD_CHOICE w = MakeWord(base, all[i]);
      std::string text;
      w.string_and_lengths(&text, nullptr);
      corpus_words.push_back(text);
      if (corpus_words.size() % 3 == 0) {
        corpus_patterns.push_back(MakePattern(base, all[i], pattern_rng));
      }
    }
    delete dawg;
    if (!WriteWordsFile(prefix + ".words.txt", corpus_words) ||
        !WriteWordsFile(prefix + ".patterns.txt", corpus_patterns)) {
      fprintf(stderr, "cannot write %s.*\n", prefix.c_str());
      return 1;
    }
  }

  // The fixed word list with the three policies.
  for (int policy = 0; policy < 3; ++policy) {
    TrieProbe trie(DAWG_TYPE_WORD, "fixed", USER_DAWG_PERM, base.size(), 0);
    bool ok = trie.read_and_add_word_list(fixed_words, base, static_cast<Trie::RTLReversePolicy>(policy));
    std::string tag = "fixed-words policy=" + std::to_string(policy) + " ok=" + (ok ? "1" : "0");
    RunTrie(trie, base, tag.c_str(), kTrieSeed + policy);
  }

  // The words of the dawg, with the policy of Dict::Load.
  if (!corpus_words.empty()) {
    TrieProbe trie(DAWG_TYPE_WORD, "corpus", USER_DAWG_PERM, base.size(), 0);
    bool ok = trie.read_and_add_word_list((prefix + ".words.txt").c_str(), base,
                                          Trie::RRP_REVERSE_IF_HAS_RTL);
    std::string tag = std::string("corpus-words ok=") + (ok ? "1" : "0");
    RunTrie(trie, base, tag.c_str(), kTrieSeed + 10);
  }

  // The pattern lists. initialize_patterns inserts into the unicharset, so each trie gets
  // its own copy, loaded from the file.
  // Each list is read twice: into a trie sized as Dict::Load sizes it (before the six pattern
  // unichars are inserted), and into a trie sized for the unicharset with the patterns
  // ("-sized").
  struct PatternRun {
    const char *name;
    std::string path;
    uint64_t seed;
    bool presized;
  };
  std::vector<PatternRun> runs;
  runs.push_back({"fixed-patterns", fixed_patterns, kTrieSeed + 20, false});
  runs.push_back({"fixed-patterns-sized", fixed_patterns, kTrieSeed + 22, true});
  if (!corpus_patterns.empty()) {
    runs.push_back({"corpus-patterns", prefix + ".patterns.txt", kTrieSeed + 21, false});
    runs.push_back({"corpus-patterns-sized", prefix + ".patterns.txt", kTrieSeed + 23, true});
  }
  for (const auto &run : runs) {
    UNICHARSET u;
    if (!u.load_from_file(unicharset_path)) {
      return 1;
    }
    TrieProbe trie(DAWG_TYPE_PATTERN, "pattern", USER_PATTERN_PERM,
                   run.presized ? u.size() + 6 : u.size(), 0);
    trie.initialize_patterns(&u);
    // initialize_patterns raises unicharset_size_ after the edge masks were computed from the
    // smaller size (Dict::Load does the same). When the six pattern ids no longer fit in the
    // letter bits they overwrite the flag bits of the edges, the trie is inconsistent and
    // reading it back leaves the node vector (undefined behavior upstream), so such a trie is
    // not built.
    if (!trie.Sane()) {
      printf("PATTERNS-SKIPPED %s unicharset=%d\n", run.name, static_cast<int>(u.size()));
      continue;
    }
    bool ok = trie.read_pattern_list(run.path.c_str(), u);
    std::string tag = std::string(run.name) + " ok=" + (ok ? "1" : "0") + " unicharset=" +
                      std::to_string(u.size());
    RunTrie(trie, u, tag.c_str(), run.seed);
  }
  return 0;
}

} // namespace

int main(int argc, char **argv) {
  if (argc == 5 && strcmp(argv[1], "squished") == 0) {
    return RunSquished(argv[2], argv[3], argv[4]);
  }
  if (argc == 8 && strcmp(argv[1], "trie") == 0) {
    return RunTries(argv[2], argv[3], argv[4], argv[5], argv[6], argv[7]);
  }
  fprintf(stderr,
          "usage: %s squished <unicharset> <dawg> <word|punc|number>\n"
          "       %s trie <unicharset> <fixed-words> <fixed-patterns> <dawg|-> <word|punc|number> <out-prefix>\n",
          argv[0], argv[0]);
  return 2;
}
