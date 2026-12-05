// Native reference for the UNICHARSET encode_string differential test
// (M0.10). Built in CI from upstream Tesseract 5.5.5 ccutil sources and
// run against the extracted lstm-unicharset component of every corpus
// model. The managed test builds the same report from the same probe
// list (UnicharsetDumpTests.EncodeProbes) and compares the text.
//
// Usage: harness <unicharset-file>
// Output lines:
//   E <hex|-> <giveUp 0/1> <ok 0/1> <encodedLength> <ids|-> <lengths|->
//   S <hex|-> <step>

#include "unicharset.h"

#include <cstdint>
#include <cstdio>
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

} // namespace

int main(int argc, char **argv) {
  if (argc != 2) {
    std::fprintf(stderr, "usage: harness <unicharset-file>\n");
    return 2;
  }
  tesseract::UNICHARSET unicharset;
  if (!unicharset.load_from_file(argv[1])) {
    std::fprintf(stderr, "harness: cannot load %s\n", argv[1]);
    return 1;
  }
  for (const std::string &probe : kProbes) {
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
  return 0;
}
