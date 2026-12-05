// Native reference for the UNICHARSET differential tests (M0.10). Built
// in CI from upstream Tesseract 5.5.5 ccutil sources. Three modes:
//
//   harness <unicharset-file>
//     encode_string/step report for the corpus probes, run against the
//     extracted lstm-unicharset component of every corpus model. The
//     managed test builds the same report from the same probe list
//     (UnicharsetDumpTests.EncodeProbes) and compares the text.
//     Output lines:
//       E <hex|-> <giveUp 0/1> <ok 0/1> <encodedLength> <ids|-> <lengths|->
//       S <hex|-> <step>
//
//   harness --synthetic
//     The same E/S report for small synthetic unicharsets built here by
//     unichar_insert_backwards_compatible, preceded by a
//     "SET <name> size=<n>" line per set. The probe strings break on an
//     unknown symbol after an ambiguous prefix: two different
//     segmentations cover the same longest prefix, so the strict ">"
//     (not ">=") that guards the best-so-far update in the recursive
//     encode_string decides which segmentation is reported. The managed
//     test builds identical sets (BuildSyntheticSet in
//     UnicharsetDumpTests) and compares the report.
//
//   harness --ops <extraction-dir>
//     Property-transfer dumps: CopyFrom of every corpus model, then
//     AppendOtherUnicharset for pairs with partially overlapping
//     scripts, then two synthetic transfers where the other_case/mirror
//     counterpart is absent from the target, so PartialSetPropertiesFrom
//     Other takes its "other_case = ch" branch. <extraction-dir> holds
//     the extracted components named
//     "<set>.<lang>.lstm-unicharset". Each dump is preceded by an
//     "OP ..." line and uses the tessdump unicharset format
//     (BuildUnicharsetDump in oracle/patches/0001-tess-dump.patch,
//     copied here because the harness links only ccutil). The managed
//     test performs the same operations and compares byte for byte.

#include "unicharset.h"

#include <cstdint>
#include <cstdio>
#include <cstring>
#include <initializer_list>
#include <string>
#include <vector>

namespace {

// Builds a byte string from numeric byte values, so no probe depends on
// source-file encoding or on hex escape boundaries.
std::string Bytes(std::initializer_list<unsigned int> values) {
  std::string result;
  for (unsigned int value : values) {
    result.push_back(static_cast<char>(value));
  }
  return result;
}

// Lowercase hex of the probe bytes, "-" for the empty probe.
std::string Hex(const std::string &probe) {
  if (probe.empty()) {
    return "-";
  }
  static const char *kHexDigits = "0123456789abcdef";
  std::string result;
  for (unsigned char c : probe) {
    result.push_back(kHexDigits[c >> 4]);
    result.push_back(kHexDigits[c & 0x0f]);
  }
  return result;
}

const std::vector<std::string> kProbes = {
    Bytes({'a', 'f', 'f', 'i', 'n', 'e'}),
    Bytes({'H', 'e', 'l', 'l', 'o', ',', ' ', 'W', 'o', 'r', 'l', 'd', '!',
           ' ', '1', '2', '3'}),
    // Cyrillic.
    Bytes({0xd0, 0x9f, 0xd1, 0x80, 0xd0, 0xb8, 0xd0, 0xb2, 0xd0, 0xb5, 0xd1,
           0x82}),
    // Arabic.
    Bytes({0xd9, 0x85, 0xd8, 0xb1, 0xd8, 0xad, 0xd8, 0xa8, 0xd8, 0xa7}),
    // Devanagari.
    Bytes({0xe0, 0xa4, 0xa8, 0xe0, 0xa4, 0xae, 0xe0, 0xa4, 0xb8, 0xe0, 0xa5,
           0x8d, 0xe0, 0xa4, 0xa4, 0xe0, 0xa5, 0x87}),
    // Han.
    Bytes({0xe4, 0xbd, 0xa0, 0xe5, 0xa5, 0xbd, 0xe4, 0xb8, 0x96, 0xe7, 0x95,
           0x8c}),
    // Emoji between ASCII letters (unknown symbol).
    Bytes({'a', 0xf0, 0x9f, 0x98, 0x80, 'b'}),
    // Tatweel (U+0640), removed by cleanup.
    Bytes({'a', 0xd9, 0x80, 'b'}),
    // fi ligature (U+FB01).
    Bytes({'a', 0xef, 0xac, 0x81, 'n', 'e'}),
    // Euro sign (U+20AC) and a digit.
    Bytes({0xe2, 0x82, 0xac, '5'}),
    // Mixed Latin and Cyrillic.
    Bytes({'a', 0xd0, 0x9f, 'b'}),
    // Empty string.
    Bytes({}),
    // Broken UTF-8: a lone continuation byte.
    Bytes({'a', 0x80, 'b'}),
    Bytes({' '}),
    // fl ligature (U+FB02).
    Bytes({0xef, 0xac, 0x82, 'a', 'g'}),
};

std::string JoinInts(const std::vector<int> &values) {
  if (values.empty()) {
    return "-";
  }
  std::string result;
  for (size_t i = 0; i < values.size(); ++i) {
    if (i > 0) {
      result.push_back(',');
    }
    result += std::to_string(values[i]);
  }
  return result;
}

std::string JoinLengths(const std::vector<char> &values) {
  if (values.empty()) {
    return "-";
  }
  std::string result;
  for (size_t i = 0; i < values.size(); ++i) {
    if (i > 0) {
      result.push_back(',');
    }
    result += std::to_string(static_cast<unsigned int>(
        static_cast<unsigned char>(values[i])));
  }
  return result;
}

// The E/S report lines for one unicharset and probe list, in the format
// the managed test builds.
void PrintEncodeReport(const tesseract::UNICHARSET &unicharset,
                       const std::vector<std::string> &probes) {
  for (const std::string &probe : probes) {
    const std::string hex = Hex(probe);
    for (bool give_up : {true, false}) {
      std::vector<int> encoding;
      std::vector<char> lengths;
      unsigned int encoded_length = 0;
      const bool ok = unicharset.encode_string(probe.c_str(), give_up, &encoding,
                                               &lengths, &encoded_length);
      std::printf("E %s %d %d %u %s %s\n", hex.c_str(), give_up ? 1 : 0,
                  ok ? 1 : 0, encoded_length, JoinInts(encoding).c_str(),
                  JoinLengths(lengths).c_str());
    }
    std::printf("S %s %d\n", hex.c_str(), unicharset.step(probe.c_str()));
  }
}

// Inserts every repr backwards-compatibly, the way loading and the
// LSTM build do, so multi-character entries are kept even when they
// decompose into single characters already present.
void BuildSet(tesseract::UNICHARSET *unicharset,
              std::initializer_list<std::string> reprs) {
  for (const std::string &repr : reprs) {
    unicharset->unichar_insert_backwards_compatible(repr.c_str());
  }
}

// Synthetic encode sets and their probes. The managed mirror is
// BuildSyntheticSet / SyntheticProbes in UnicharsetDumpTests; keep the
// insert order and probe lists in sync.
void PrintSyntheticEncode() {
  // "ab" and "bc" make "abc" ambiguous: [a,b,c], [a,bc] and [ab,c] all
  // cover the same prefix, and the following unknown symbol stops the
  // encoding there, so the first segmentation found must win.
  {
    tesseract::UNICHARSET unicharset;
    BuildSet(&unicharset, {"a", "b", "c", "ab", "bc"});
    std::printf("SET amb1 size=%d\n", static_cast<int>(unicharset.size()));
    PrintEncodeReport(unicharset,
                      {Bytes({'a', 'b', 'c', '#'}), Bytes({'a', 'b', 'c'}),
                       Bytes({'a', 'b', '#'}),
                       Bytes({'a', 'b', 'b', 'c', '#'}),
                       Bytes({'x', 'a', 'b', 'c', '#'}),
                       Bytes({'a', 'b', 'c', '#', 'a', 'b'}),
                       Bytes({'a', '#'}), Bytes({'#', 'a'}), Bytes({}),
                       Bytes({'a', 'b', 'c', 'a', 'b', 'c', '#'})});
  }
  // Ligature-like entries: "ffi" can be [f,f,i], [f,fi], [ff,i] or
  // [ffi]; with the unknown symbol after it, the first one wins.
  {
    tesseract::UNICHARSET unicharset;
    BuildSet(&unicharset, {"f", "i", "fi", "ff", "ffi"});
    std::printf("SET ffi1 size=%d\n", static_cast<int>(unicharset.size()));
    PrintEncodeReport(unicharset,
                      {Bytes({'f', 'f', 'i', '#'}), Bytes({'f', 'f', 'i'}),
                       Bytes({'f', 'f', '#'}), Bytes({'f', 'i', '#'}),
                       Bytes({'f', 'i', 'f', '#'}),
                       Bytes({'i', 'f', 'f', 'i', '#'})});
  }
  // The same entries inserted in reverse order: ids differ, the
  // ambiguous-prefix behavior must not.
  {
    tesseract::UNICHARSET unicharset;
    BuildSet(&unicharset, {"ffi", "ff", "fi", "i", "f"});
    std::printf("SET ffi2 size=%d\n", static_cast<int>(unicharset.size()));
    PrintEncodeReport(unicharset,
                      {Bytes({'f', 'f', 'i', '#'}), Bytes({'f', 'f', 'i'}),
                       Bytes({'f', 'f', '#'}), Bytes({'f', 'i', '#'}),
                       Bytes({'i', 'f', 'f', 'i', '#'})});
  }
  // The U+FB01 ligature as its own entry next to the ASCII "fi" entry:
  // after the ligature, "fi" is still ambiguous before the unknown
  // symbol.
  {
    tesseract::UNICHARSET unicharset;
    BuildSet(&unicharset,
             {"a", "f", "i", Bytes({0xef, 0xac, 0x81}), "fi", "e", "n"});
    std::printf("SET lig size=%d\n", static_cast<int>(unicharset.size()));
    PrintEncodeReport(
        unicharset,
        {Bytes({'a', 'f', 'i', '#'}),
         Bytes({0xef, 0xac, 0x81, '#'}),
         Bytes({'a', 0xef, 0xac, 0x81, '#'}),
         Bytes({0xef, 0xac, 0x81, 'f', 'i', '#'}),
         Bytes({'a', 'f', 'f', 'i', 'n', 'e'}),
         Bytes({0xef, 0xac, 0x81, 'i', 'n', 'e'})});
  }
  // An ngram entry ("the", flagged like the training ngrams) over its
  // own letters.
  {
    tesseract::UNICHARSET unicharset;
    BuildSet(&unicharset, {"t", "h", "e", "a", "he", "the"});
    unicharset.set_isngram(unicharset.unichar_to_id("the"), true);
    std::printf("SET ngram size=%d\n", static_cast<int>(unicharset.size()));
    PrintEncodeReport(unicharset,
                      {Bytes({'t', 'h', 'e', '#'}),
                       Bytes({'t', 'h', 'e', 'a', '#'}),
                       Bytes({'h', 'e', 'a', 't', '#'}),
                       Bytes({'t', 'h', 'e'})});
  }
  // Multi-byte entries: Cyrillic а (D0 B0), б (D0 B1), в (D0 B2) and
  // the pairs аб and бв. "абв" segments three ways to the same byte
  // offset.
  {
    const std::string a = Bytes({0xd0, 0xb0});
    const std::string b = Bytes({0xd0, 0xb1});
    const std::string v = Bytes({0xd0, 0xb2});
    tesseract::UNICHARSET unicharset;
    BuildSet(&unicharset, {a, b, v, a + b, b + v});
    std::printf("SET multi size=%d\n", static_cast<int>(unicharset.size()));
    PrintEncodeReport(
        unicharset,
        {Bytes({0xd0, 0xb0, 0xd0, 0xb1, 0xd0, 0xb2, '#'}),
         Bytes({0xd0, 0xb0, 0xd0, 0xb1, 0xd0, 0xb2}),
         Bytes({0xd0, 0xb1, 0xd0, 0xb0, '#'}),
         Bytes({0xd0, 0xb0, 0xd0, 0xb1, 0xd0, 0xb1, 0xd0, 0xb0, '#'})});
  }
}

// --- Unicharset dump, copied from the tessdump patch builder. ---------

// Escapes a byte string so that it stays on one line and stays ASCII
// except for the printable UTF-8 the unicharset uses.
std::string EscapeField(const char *data, size_t size) {
  std::string out;
  out.reserve(size);
  for (size_t i = 0; i < size; ++i) {
    const unsigned char c = static_cast<unsigned char>(data[i]);
    switch (c) {
      case '\\':
        out += "\\\\";
        break;
      case '\t':
        out += "\\t";
        break;
      case '\n':
        out += "\\n";
        break;
      case '\r':
        out += "\\r";
        break;
      default:
        if (c < 0x20 || c == 0x7f) {
          char buf[8];
          std::snprintf(buf, sizeof(buf), "\\x%02x", c);
          out += buf;
        } else {
          out += static_cast<char>(c);
        }
        break;
    }
  }
  return out;
}

std::string EscapeField(const std::string &str) {
  return EscapeField(str.data(), str.size());
}

// Exact round-trip text for a float: 9 significant digits, no locale.
std::string FloatField(float value) {
  char buf[32];
  std::snprintf(buf, sizeof(buf), "%.9g", static_cast<double>(value));
  return buf;
}

std::string BuildScriptTable(const tesseract::UNICHARSET &unicharset) {
  const int size = unicharset.get_script_table_size();
  std::string out = "scripts\t" + std::to_string(size) + "\n";
  for (int i = 0; i < size; ++i) {
    out += "script\t" + std::to_string(i) + "\t" +
           EscapeField(unicharset.get_script_from_script_id(i)) + "\n";
  }
  out += "sids";
  struct Sid {
    const char *name;
    int (tesseract::UNICHARSET::*getter)() const;
  };
  const Sid sids[] = {
      {"null", &tesseract::UNICHARSET::null_sid},
      {"common", &tesseract::UNICHARSET::common_sid},
      {"latin", &tesseract::UNICHARSET::latin_sid},
      {"cyrillic", &tesseract::UNICHARSET::cyrillic_sid},
      {"greek", &tesseract::UNICHARSET::greek_sid},
      {"han", &tesseract::UNICHARSET::han_sid},
      {"hiragana", &tesseract::UNICHARSET::hiragana_sid},
      {"katakana", &tesseract::UNICHARSET::katakana_sid},
      {"thai", &tesseract::UNICHARSET::thai_sid},
      {"hangul", &tesseract::UNICHARSET::hangul_sid},
      {"default", &tesseract::UNICHARSET::default_sid},
  };
  for (const Sid &sid : sids) {
    out += std::string("\t") + sid.name + "=" +
           std::to_string((unicharset.*(sid.getter))());
  }
  out += "\n";
  return out;
}

std::string BuildUnicharsetDump(const tesseract::UNICHARSET &unicharset) {
  // The builder line is the pinned upstream version the CI build clones.
  std::string out = "tessdump 1 unicharset\n";
  out += "builder\t5.5.5\n";
  out += "size\t" + std::to_string(unicharset.size()) + "\n";
  out += BuildScriptTable(unicharset);
  out += "script_has_upper_lower\t" +
         std::string(unicharset.script_has_upper_lower() ? "1" : "0") + "\n";
  out += "script_has_xheight\t" +
         std::string(unicharset.script_has_xheight() ? "1" : "0") + "\n";
  out += "top_bottom_useful\t" +
         std::string(unicharset.top_bottom_useful() ? "1" : "0") + "\n";
  out += "has_special_codes\t" +
         std::string(unicharset.has_special_codes() ? "1" : "0") + "\n";
  out += "any_repeated_unicodes\t" +
         std::string(unicharset.AnyRepeatedUnicodes() ? "1" : "0") + "\n";
  out += "major_right_to_left\t" +
         std::string(unicharset.major_right_to_left() ? "1" : "0") + "\n";
  out +=
      "columns\tid\tunichar\tnormed\tnormed_ids\tproperties\tisalpha\tislower\t"
      "isupper\tisdigit\tispunctuation\tisngram\tenabled\tisprivate\tchartype\t"
      "script_id\tscript\tother_case\tmirror\tdirection\tmin_bottom\t"
      "max_bottom\tmin_top\tmax_top\twidth\twidth_sd\tbearing\tbearing_sd\t"
      "advance\tadvance_sd\tfragment\n";

  for (unsigned id = 0; id < unicharset.size(); ++id) {
    const unsigned mask = unicharset.get_properties(id);
    const int script_id = unicharset.get_script(id);
    int min_bottom = 0, max_bottom = 0, min_top = 0, max_top = 0;
    unicharset.get_top_bottom(id, &min_bottom, &max_bottom, &min_top, &max_top);
    float width = 0, width_sd = 0, bearing = 0, bearing_sd = 0, advance = 0,
          advance_sd = 0;
    unicharset.get_width_stats(id, &width, &width_sd);
    unicharset.get_bearing_stats(id, &bearing, &bearing_sd);
    unicharset.get_advance_stats(id, &advance, &advance_sd);
    std::string normed_ids;
    for (tesseract::UNICHAR_ID normed : unicharset.normed_ids(id)) {
      if (!normed_ids.empty()) {
        normed_ids += ",";
      }
      normed_ids += std::to_string(normed);
    }
    std::string fragment = "-";
    if (const tesseract::CHAR_FRAGMENT *frag = unicharset.get_fragment(id)) {
      fragment = EscapeField(frag->to_string());
    }

    out += std::to_string(id);
    out += "\t" + EscapeField(unicharset.id_to_unichar(id));
    out += "\t" + EscapeField(unicharset.get_normed_unichar(id));
    out += "\t" + (normed_ids.empty() ? std::string("-") : normed_ids);
    out += "\t" + std::to_string(mask);
    out += std::string("\t") + (unicharset.get_isalpha(id) ? "1" : "0");
    out += std::string("\t") + (unicharset.get_islower(id) ? "1" : "0");
    out += std::string("\t") + (unicharset.get_isupper(id) ? "1" : "0");
    out += std::string("\t") + (unicharset.get_isdigit(id) ? "1" : "0");
    out += std::string("\t") + (unicharset.get_ispunctuation(id) ? "1" : "0");
    out += std::string("\t") + (unicharset.get_isngram(id) ? "1" : "0");
    out += std::string("\t") + (unicharset.get_enabled(id) ? "1" : "0");
    out += std::string("\t") + (unicharset.get_isprivate(id) ? "1" : "0");
    const char chartype = unicharset.get_chartype(id);
    out += std::string("\t") +
           (chartype == 0 ? std::string("-") : std::string(1, chartype));
    out += "\t" + std::to_string(script_id);
    out += "\t" + EscapeField(unicharset.get_script_from_script_id(script_id));
    out += "\t" + std::to_string(unicharset.get_other_case(id));
    out += "\t" + std::to_string(unicharset.get_mirror(id));
    out += "\t" + std::to_string(static_cast<int>(unicharset.get_direction(id)));
    out += "\t" + std::to_string(min_bottom);
    out += "\t" + std::to_string(max_bottom);
    out += "\t" + std::to_string(min_top);
    out += "\t" + std::to_string(max_top);
    out += "\t" + FloatField(width);
    out += "\t" + FloatField(width_sd);
    out += "\t" + FloatField(bearing);
    out += "\t" + FloatField(bearing_sd);
    out += "\t" + FloatField(advance);
    out += "\t" + FloatField(advance_sd);
    out += "\t" + fragment;
    out += "\n";
  }
  return out;
}

void PrintDump(const std::string &header,
               const tesseract::UNICHARSET &unicharset) {
  std::fputs(header.c_str(), stdout);
  const std::string dump = BuildUnicharsetDump(unicharset);
  std::fwrite(dump.data(), 1, dump.size(), stdout);
}

bool LoadUnicharset(const std::string &path,
                    tesseract::UNICHARSET *unicharset) {
  if (!unicharset->load_from_file(path.c_str())) {
    std::fprintf(stderr, "harness: cannot load %s\n", path.c_str());
    return false;
  }
  return true;
}

// Corpus extraction file for one model, as combine_tessdata -u names it.
std::string ComponentPath(const std::string &dir, const std::string &set_name,
                          const std::string &lang) {
  return dir + "/" + set_name + "." + lang + ".lstm-unicharset";
}

// Synthetic property transfer where the other_case/mirror counterpart
// is absent from the target: 'b' has its other case 'B' only in the
// source, and '(' mirrors ')' only in the source. PartialSetProperties
// FromOther must fall back to the character itself (other_case = ch),
// not to 0. The managed mirror is BuildSyntheticSetPropsSource /
// BuildSyntheticSetPropsTarget in UnicharsetDumpTests; keep in sync.
void PrintSyntheticSetProps() {
  tesseract::UNICHARSET src;
  BuildSet(&src, {"a", "A", "b", "B", "z", "Z", "(", ")"});
  src.set_other_case(src.unichar_to_id("a"), src.unichar_to_id("A"));
  src.set_other_case(src.unichar_to_id("A"), src.unichar_to_id("a"));
  src.set_other_case(src.unichar_to_id("b"), src.unichar_to_id("B"));
  src.set_other_case(src.unichar_to_id("B"), src.unichar_to_id("b"));
  src.set_other_case(src.unichar_to_id("z"), src.unichar_to_id("Z"));
  src.set_other_case(src.unichar_to_id("Z"), src.unichar_to_id("z"));
  src.set_mirror(src.unichar_to_id("("), src.unichar_to_id(")"));
  src.set_mirror(src.unichar_to_id(")"), src.unichar_to_id("("));
  tesseract::UNICHARSET target;
  BuildSet(&target, {"a", "A", "b", "("});
  target.SetPropertiesFromOther(src);
  PrintDump("OP SYNTHETIC_SETPROPS\n", target);
}

// Synthetic AppendOtherUnicharset where the counterpart still misses:
// the base holds the ASCII "fi" entry, so appending the source's
// U+FB01 ligature entry matches the cleaned "fi" and does not add the
// ligature; a later unclean entry (q + tatweel) flips the base to
// old-style, after which the ligature repr is no longer found raw and
// the appended Ä falls back to other_case = itself. The managed mirror
// is BuildSyntheticAppendBase / BuildSyntheticAppendSrc in
// UnicharsetDumpTests; keep in sync.
void PrintSyntheticAppend() {
  tesseract::UNICHARSET base;
  // Plain inserts, "fi" first so it is kept without flipping the
  // old-style flag that backwards-compatible inserts would set.
  base.unichar_insert("fi");
  base.unichar_insert("f");
  base.unichar_insert("i");
  base.unichar_insert("a");
  tesseract::UNICHARSET src;
  BuildSet(&src,
           {Bytes({0xef, 0xac, 0x81}), Bytes({0xc3, 0x84}), Bytes({0xc3, 0xa4}),
            Bytes({'q', 0xd9, 0x80})});
  src.set_other_case(src.unichar_to_id(Bytes({0xc3, 0x84}).c_str()),
                     src.unichar_to_id(Bytes({0xef, 0xac, 0x81}).c_str()));
  src.set_mirror(src.unichar_to_id(Bytes({0xc3, 0x84}).c_str()),
                 src.unichar_to_id(Bytes({0xef, 0xac, 0x81}).c_str()));
  base.AppendOtherUnicharset(src);
  PrintDump("OP SYNTHETIC_APPEND\n", base);
}

int RunOps(const char *dir) {
  const char *kSets[] = {"tessdata_fast", "tessdata_best"};
  const char *kLangs[] = {"eng", "deu", "rus", "ara", "hin", "chi_sim"};
  // CopyFrom of every corpus model: the copy's dump must match the
  // managed copy's dump. This is the tessedit.cpp init path.
  for (const char *set_name : kSets) {
    for (const char *lang : kLangs) {
      tesseract::UNICHARSET src;
      if (!LoadUnicharset(ComponentPath(dir, set_name, lang), &src)) {
        return 1;
      }
      tesseract::UNICHARSET copy;
      copy.CopyFrom(src);
      PrintDump("OP COPY " + std::string(set_name) + "_" + lang + "\n", copy);
    }
  }
  // AppendOtherUnicharset on a non-empty base with partial overlap:
  // the appended characters get their properties from the source, with
  // other_case/mirror remapped into the combined set. Keep this list
  // in sync with CorpusAppendPairs in UnicharsetDumpTests.
  struct AppendPair {
    const char *base_set;
    const char *base_lang;
    const char *src_set;
    const char *src_lang;
  };
  const AppendPair kAppendPairs[] = {
      {"tessdata_fast", "eng", "tessdata_fast", "deu"},
      {"tessdata_fast", "rus", "tessdata_fast", "eng"},
      {"tessdata_fast", "ara", "tessdata_fast", "hin"},
      {"tessdata_fast", "chi_sim", "tessdata_fast", "eng"},
      {"tessdata_fast", "deu", "tessdata_fast", "rus"},
      {"tessdata_best", "eng", "tessdata_best", "ara"},
      {"tessdata_best", "hin", "tessdata_best", "chi_sim"},
      {"tessdata_best", "chi_sim", "tessdata_best", "rus"},
  };
  for (const AppendPair &pair : kAppendPairs) {
    tesseract::UNICHARSET base_set;
    tesseract::UNICHARSET src_set;
    if (!LoadUnicharset(ComponentPath(dir, pair.base_set, pair.base_lang),
                        &base_set) ||
        !LoadUnicharset(ComponentPath(dir, pair.src_set, pair.src_lang),
                        &src_set)) {
      return 1;
    }
    base_set.AppendOtherUnicharset(src_set);
    PrintDump("OP APPEND " + std::string(pair.base_set) + "_" + pair.base_lang +
                  " " + pair.src_set + "_" + pair.src_lang + "\n",
              base_set);
  }
  PrintSyntheticSetProps();
  PrintSyntheticAppend();
  return 0;
}

} // namespace

int main(int argc, char **argv) {
  if (argc == 2 && std::strcmp(argv[1], "--synthetic") == 0) {
    PrintSyntheticEncode();
    return 0;
  }
  if (argc == 3 && std::strcmp(argv[1], "--ops") == 0) {
    return RunOps(argv[2]);
  }
  if (argc != 2) {
    std::fprintf(stderr,
                 "usage: harness <unicharset-file> | --synthetic | "
                 "--ops <extraction-dir>\n");
    return 2;
  }
  tesseract::UNICHARSET unicharset;
  if (!LoadUnicharset(argv[1], &unicharset)) {
    return 1;
  }
  PrintEncodeReport(unicharset, kProbes);
  return 0;
}
