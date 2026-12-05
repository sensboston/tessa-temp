// Native differential reference for M0.9: ccutil/params and ccutil/scanutils.
// Built against upstream Tesseract 5.5.5 (params.cpp, tprintf.cpp, serialis.cpp,
// errcode.cpp, scanutils.cpp) with -DNDEBUG -O2 -ffp-contract=off -std=c++17.
//
// Emits tab-separated records with hex-encoded raw string payloads so whitespace,
// tabs, CR/LF, and binary bytes survive transport unchanged across platforms:
//   G <hex_bits> <formatted_str>            - FormatClassicDouble / ostringstream / %.6g
//   I <hex_input> <ok> <final_val>          - ParamUtils::SetParam on IntParam
//   B <hex_input> <ok> <final_val>          - ParamUtils::SetParam on BoolParam
//   D <hex_input> <ok> <hex_bits> <as_str>  - ParamUtils::SetParam on DoubleParam
//   S <hex_input> <ok> <hex_val>            - ParamUtils::SetParam on StringParam
//   C <constraint> <param_name> <ok> <val>  - SetParamConstraint matrix
//   F <hex_file> <anyerr> <i_val> <b_val> <hex_s_val> <hex_d_bits> - ReadParamsFromFp
//   U <case_id> <rv> <fields...>            - tfscanf edge cases

#include "params.h"
#include "scanutils.h"
#include "serialis.h"

#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <fstream>
#include <iomanip>
#include <iostream>
#include <limits>
#include <locale>
#include <sstream>
#include <string>
#include <vector>

using namespace tesseract;

namespace {

uint64_t NextU64(uint64_t &state) {
  state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
  uint64_t hi = state >> 32;
  state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
  uint64_t lo = state >> 32;
  return (hi << 32) | lo;
}

uint64_t DoubleBits(double v) {
  uint64_t b = 0;
  std::memcpy(&b, &v, sizeof(b));
  return b;
}

uint32_t FloatBits(float v) {
  uint32_t b = 0;
  std::memcpy(&b, &v, sizeof(b));
  return b;
}

double DoubleFromBits(uint64_t b) {
  double v = 0.0;
  std::memcpy(&v, &b, sizeof(v));
  return v;
}

std::string ToHex(const std::string &s) {
  static const char kHex[] = "0123456789abcdef";
  if (s.empty()) {
    return "-";
  }
  std::string out;
  out.reserve(s.size() * 2);
  for (unsigned char c : s) {
    out.push_back(kHex[c >> 4]);
    out.push_back(kHex[c & 0x0F]);
  }
  return out;
}

std::string FormatStreamDouble(double v) {
  std::ostringstream ss;
  ss.imbue(std::locale::classic());
  ss << v;
  return ss.str();
}

void EmitDoubleFormat(std::ostream &out) {
  std::vector<uint64_t> cases = {
      DoubleBits(0.0),
      DoubleBits(-0.0),
      DoubleBits(1.0),
      DoubleBits(-1.0),
      DoubleBits(0.5),
      DoubleBits(1.0 / 64.0),
      DoubleBits(99999.99),
      DoubleBits(-999.9),
      DoubleBits(999.9),
      DoubleBits(1e-4),
      DoubleBits(9.99999e-5),
      DoubleBits(9.999999e-5),
      DoubleBits(1e-5),
      DoubleBits(999999.0),
      DoubleBits(999999.4999999999),
      DoubleBits(999999.5),
      DoubleBits(1000000.0),
      DoubleBits(1e23),
      DoubleBits(1e210),
      DoubleBits(std::numeric_limits<double>::max()),
      DoubleBits(-std::numeric_limits<double>::max()),
      DoubleBits(std::numeric_limits<double>::min()),
      DoubleBits(-std::numeric_limits<double>::min()),
      DoubleBits(std::numeric_limits<double>::denorm_min()),
      DoubleBits(-std::numeric_limits<double>::denorm_min()),
      UINT64_C(0x7FF0000000000000), // +inf
      UINT64_C(0xFFF0000000000000), // -inf
      UINT64_C(0x7FF8000000000000), // +qNaN
      UINT64_C(0xFFF8000000000000), // -qNaN
  };

  // Halfway tie-to-even boundaries across exponent decades.
  for (int exp10 = -20; exp10 <= 20; ++exp10) {
    for (const char *mant : {"100000.5", "100001.5", "123456.5", "999998.5", "999999.5"}) {
      std::string expr = std::string(mant) + "e" + std::to_string(exp10);
      double base = std::strtod(expr.c_str(), nullptr);
      uint64_t b0 = DoubleBits(base);
      for (int delta = -1; delta <= 1; ++delta) {
        cases.push_back(b0 + static_cast<uint64_t>(static_cast<int64_t>(delta)));
      }
    }
  }

  // Deterministic pseudo-random bit patterns across the full 64-bit space.
  uint64_t rng = UINT64_C(0x5A17C0FFEE123456);
  for (int i = 0; i < 4000; ++i) {
    cases.push_back(NextU64(rng));
  }

  for (uint64_t bits : cases) {
    double v = DoubleFromBits(bits);
    char cbuf[64];
    std::snprintf(cbuf, sizeof(cbuf), "%.6g", v);
    std::string sbuf = FormatStreamDouble(v);
    if (sbuf != cbuf) {
      std::cerr << "snprintf vs ostringstream mismatch on " << bits << ": " << cbuf << " vs "
                << sbuf << "\n";
      std::exit(1);
    }
    out << "G\t" << bits << '\t' << cbuf << '\n';
  }
}

void EmitSetParam(std::ostream &out) {
  const std::vector<std::string> intInputs = {
      "",
      " ",
      "\t\r\n",
      "0",
      "-0",
      "+0",
      "42",
      "-42",
      "+42",
      "   123",
      "123   ",
      "123abc",
      "0077",
      "0x10",
      "-0x10",
      "3.99",
      "-3.99",
      "abc",
      "+",
      "-",
      "+abc",
      "-abc",
      "2147483647",
      "2147483648",
      "99999999999999999999",
      "-2147483647",
      "-2147483648",
      "-2147483649",
      "-99999999999999999999",
  };

  for (const std::string &in : intInputs) {
    ParamsVectors mv;
    IntParam p(777, "p_int", "int param", false, &mv);
    bool ok = ParamUtils::SetParam("p_int", in.c_str(), SET_PARAM_CONSTRAINT_NONE, &mv);
    out << "I\t" << ToHex(in) << '\t' << (ok ? 1 : 0) << '\t' << static_cast<int32_t>(p) << '\n';
  }

  const std::vector<std::string> boolInputs = {
      "",     " ",    "1",     "0",     "T",   "t",   "Y",   "y",   "F",    "f",
      "N",    "n",    "true",  "false", "True", "False", "yes", "no", "10",  "01",
      " 1",   " 0",   " true", "+1",    "-1",  "2",   "x",   "on",  "off",
  };

  for (bool initial : {false, true}) {
    for (const std::string &in : boolInputs) {
      ParamsVectors mv;
      BoolParam p(initial, "p_bool", "bool param", false, &mv);
      bool ok = ParamUtils::SetParam("p_bool", in.c_str(), SET_PARAM_CONSTRAINT_NONE, &mv);
      out << "B\t" << (initial ? 1 : 0) << '\t' << ToHex(in) << '\t' << (ok ? 1 : 0) << '\t'
          << (bool(p) ? 1 : 0) << '\n';
    }
  }

  const std::vector<std::string> doubleInputs = {
      "",
      " ",
      "0",
      "-0",
      "+0",
      "0.0",
      "-0.0",
      ".5",
      "-.5",
      "5.",
      "-5.",
      "0.015625",
      "99999.99",
      "1.25e-3",
      "-6.25E+2",
      "  3.5xyz",
      "1e23",
      "1e210",
      "1e308",
      "1e309",
      "-1e309",
      "1e-323",
      "1e-400",
      "-1e-400",
      "inf",
      "-inf",
      "infinity",
      "nan",
      "NaN",
      "0x1.8p1",
      "0x10",
      "abc",
      "+",
      "-",
      ".",
      "+.",
      "-.",
      "1e",
      "1e+",
      "1e-",
      "1e+abc",
  };

  for (const std::string &in : doubleInputs) {
    ParamsVectors mv;
    DoubleParam p(-12.5, "p_dbl", "double param", false, &mv);
    bool ok = ParamUtils::SetParam("p_dbl", in.c_str(), SET_PARAM_CONSTRAINT_NONE, &mv);
    std::string asStr;
    ParamUtils::GetParamAsString("p_dbl", &mv, &asStr);
    out << "D\t" << ToHex(in) << '\t' << (ok ? 1 : 0) << '\t' << DoubleBits(double(p)) << '\t'
        << asStr << '\n';
  }

  const std::vector<std::string> stringInputs = {
      "", "abc", "  leading and trailing  ", "with\ttab", "#not_a_comment", "0", "false",
  };

  for (const std::string &in : stringInputs) {
    ParamsVectors mv;
    StringParam p("initial", "p_str", "string param", false, &mv);
    bool ok = ParamUtils::SetParam("p_str", in.c_str(), SET_PARAM_CONSTRAINT_NONE, &mv);
    out << "S\t" << ToHex(in) << '\t' << (ok ? 1 : 0) << '\t' << ToHex(p.c_str()) << '\n';
  }

  // Constraint matrix across (normal, init, debug, display, init+debug, unknown).
  const SetParamConstraint constraints[] = {
      SET_PARAM_CONSTRAINT_NONE,
      SET_PARAM_CONSTRAINT_DEBUG_ONLY,
      SET_PARAM_CONSTRAINT_NON_DEBUG_ONLY,
      SET_PARAM_CONSTRAINT_NON_INIT_ONLY,
  };
  for (SetParamConstraint c : constraints) {
    ParamsVectors mv;
    IntParam pNormal(10, "plain_param", "d", false, &mv);
    IntParam pInit(10, "init_param", "d", true, &mv);
    IntParam pDebug(10, "my_debug_param", "d", false, &mv);
    IntParam pDisplay(10, "wordrec_display_x", "d", false, &mv);
    IntParam pInitDebug(10, "ambigs_debug_init", "d", true, &mv);

    const char *names[] = {"plain_param",       "init_param",        "my_debug_param",
                           "wordrec_display_x", "ambigs_debug_init", "missing_param"};
    for (const char *name : names) {
      bool ok = ParamUtils::SetParam(name, "99", c, &mv);
      std::string val = "-";
      ParamUtils::GetParamAsString(name, &mv, &val);
      out << "C\t" << static_cast<int>(c) << '\t' << name << '\t' << (ok ? 1 : 0) << '\t' << val
          << '\n';
    }
  }
}

void EmitReadParamsFromFp(std::ostream &out) {
  std::vector<std::string> files = {
      // Standard comments, blank lines, tabs, spaces, CRLF.
      "# Header comment\n\n\r\np_int 42\r\np_bool\t\ttrue\np_str   hello world  \r\np_dbl 0.125\n",
      // Missing value on line: sets StringParam to "", leaves Int/Bool/Double unchanged, found=true for String, found=true for Int? Wait: SetParam returns (sp != nullptr) when *value == '\0'!
      "p_str\np_int\n",
      // Leading whitespace before '#' or param name is NOT stripped.
      " # indented comment is unknown param\np_int 15\n",
      "  p_int 15\n",
      // UTF-8 BOM on line 1 is NOT stripped by ReadParamsFromFp.
      "\xEF\xBB\xBFp_int 15\n",
      // Unknown parameter in the middle does not stop subsequent parameters.
      "p_int 21\nno_such_param 123\np_bool 1\np_dbl -2.5\n",
      // Inline '#' inside a value is part of the value, NOT a comment!
      "p_str abc # def\np_int 55 # trailing\n",
      // Line without trailing newline at EOF.
      "p_int 88\np_str eof_no_nl",
      // Very long line (> 4096 bytes) splits at MAX_PATH - 1 = 4095 bytes.
      std::string("p_str ") + std::string(4100, 'a') + "\np_int 33\n",
  };

  for (const std::string &content : files) {
    ParamsVectors mv;
    IntParam pInt(7, "p_int", "i", false, &mv);
    BoolParam pBool(false, "p_bool", "b", false, &mv);
    StringParam pStr("init", "p_str", "s", false, &mv);
    DoubleParam pDbl(1.5, "p_dbl", "d", false, &mv);

    TFile fp;
    fp.Open(content.data(), content.size());
    bool anyerr = ParamUtils::ReadParamsFromFp(SET_PARAM_CONSTRAINT_NONE, &fp, &mv);
    out << "F\t" << ToHex(content) << '\t' << (anyerr ? 1 : 0) << '\t' << static_cast<int32_t>(pInt)
        << '\t' << (bool(pBool) ? 1 : 0) << '\t' << ToHex(pStr.c_str()) << '\t'
        << DoubleBits(double(pDbl)) << '\n';
  }
}

FILE *OpenMem(const std::string &s) {
  FILE *fp = std::tmpfile();
  if (!s.empty()) {
    std::fwrite(s.data(), 1, s.size(), fp);
    std::rewind(fp);
  }
  return fp;
}

void EmitScanUtils(std::ostream &out) {
  // Case 1: UNLV zone format "%d %d %d %d %*s"
  {
    FILE *fp = OpenMem("  12 34 567 890 TextZone\n");
    int x1 = 0, y1 = 0, x2 = 0, y2 = 0;
    int rv = tfscanf(fp, "%d %d %d %d %*s", &x1, &y1, &x2, &y2);
    std::fclose(fp);
    out << "U\t1\t" << rv << '\t' << x1 << '\t' << y1 << '\t' << x2 << '\t' << y2 << '\n';
  }

  // Case 2: %i auto-base (decimal, octal, hex, negative hex), %o, %x, %u, %n
  {
    FILE *fp = OpenMem("42 052 0x2a -0X2A 77 deadBEEF 4294967295");
    int a = 0, b = 0, c = 0, d = 0, n = 0;
    unsigned int o = 0, x = 0, u = 0;
    int rv = tfscanf(fp, "%i %i %i %i %o %x %u%n", &a, &b, &c, &d, &o, &x, &u, &n);
    std::fclose(fp);
    out << "U\t2\t" << rv << '\t' << a << '\t' << b << '\t' << c << '\t' << d << '\t' << o << '\t'
        << x << '\t' << u << '\t' << n << '\n';
  }

  // Case 3: floats & doubles including 1e23 and 1e210
  {
    FILE *fp = OpenMem("42.5 -0.001 6.25e-2 1e23 1e210 -1e+4");
    float f1 = 0, f2 = 0, f3 = 0;
    double d1 = 0, d2 = 0, d3 = 0;
    int rv = tfscanf(fp, "%f %e %g %lf %lg %le", &f1, &f2, &f3, &d1, &d2, &d3);
    std::fclose(fp);
    out << "U\t3\t" << rv << '\t' << FloatBits(f1) << '\t' << FloatBits(f2) << '\t'
        << FloatBits(f3) << '\t' << DoubleBits(d1) << '\t' << DoubleBits(d2) << '\t'
        << DoubleBits(d3) << '\n';
  }

  // Case 4: %c with width, %s with width, %% literal, literal mismatch
  {
    FILE *fp = OpenMem("   XYZhello_world 100% done");
    char cbuf[4] = {0, 0, 0, 0};
    char s1[16] = {0};
    char s2[16] = {0};
    int pct = 0;
    int rv = tfscanf(fp, "%3c%5s%15s %d%% %15s", cbuf, s1, s2, &pct, s2);
    std::fclose(fp);
    out << "U\t4\t" << rv << '\t' << ToHex(std::string(cbuf, 3)) << '\t' << ToHex(s1) << '\t' << pct
        << '\t' << ToHex(s2) << '\n';
  }

  // Case 5: %[...] character sets (normal and inverted)
  {
    FILE *fp1 = OpenMem("banana123_stop");
    char m1[32] = {0};
    int rv1 = tfscanf(fp1, "%[abn]", m1);
    char m2[32] = {0};
    int rv2 = tfscanf(fp1, "%[^_]", m2);
    std::fclose(fp1);

    // Also verify chained %[...]%[...] in one format string (upstream leaves state == ST_MATCH).
    FILE *fp2 = OpenMem("banana123_stop");
    char m3[32] = {0};
    char m4[32] = {0};
    int rv3 = tfscanf(fp2, "%[abn]%[^_]", m3, m4);
    std::fclose(fp2);

    out << "U\t5\t" << rv1 << '\t' << ToHex(m1) << '\t' << rv2 << '\t' << ToHex(m2) << '\t' << rv3
        << '\t' << ToHex(m3) << '\t' << ToHex(m4) << '\n';
  }

  // Case 6: %[a-d] upstream range_start quirk ('-'..<'d')
  {
    FILE *fp = OpenMem("0123abc");
    char m1[32] = {0};
    int rv = tfscanf(fp, "%[a-d]", m1);
    std::fclose(fp);
    out << "U\t6\t" << rv << '\t' << ToHex(m1) << '\n';
  }

  // Case 7: EOF on empty / whitespace-only input returns -1; EOF after 1 conversion returns 1.
  {
    FILE *fp1 = OpenMem("   \t\n  ");
    int x = 99;
    int rv1 = tfscanf(fp1, "%d", &x);
    std::fclose(fp1);

    FILE *fp2 = OpenMem("55   ");
    int y = 99, z = 99;
    int rv2 = tfscanf(fp2, "%d %d", &y, &z);
    std::fclose(fp2);

    out << "U\t7\t" << rv1 << '\t' << x << '\t' << rv2 << '\t' << y << '\t' << z << '\n';
  }

  // Case 8: length modifiers (%hhd, %hd, %lld)
  {
    FILE *fp = OpenMem("300 70000 -9000000000000000000");
    unsigned char b = 0;
    short h = 0;
    long long ll = 0;
    int rv = tfscanf(fp, "%hhu %hd %lld", &b, &h, &ll);
    std::fclose(fp);
    out << "U\t8\t" << rv << '\t' << static_cast<int>(b) << '\t' << static_cast<int>(h) << '\t'
        << ll << '\n';
  }
}

} // namespace

int main(int argc, char **argv) {
  if (argc != 2) {
    std::cerr << "usage: params-harness <output-path>\n";
    return 2;
  }
  // Silence tprintf warnings by pointing debug_file to /dev/null.
  ParamUtils::SetParam("debug_file", "/dev/null", SET_PARAM_CONSTRAINT_NONE, GlobalParams());

  std::ofstream out(argv[1], std::ios::binary);
  if (!out) {
    std::cerr << "cannot open " << argv[1] << "\n";
    return 1;
  }

  EmitDoubleFormat(out);
  EmitSetParam(out);
  EmitReadParamsFromFp(out);
  EmitScanUtils(out);

  out.flush();
  if (!out) {
    std::cerr << "write failed\n";
    return 1;
  }
  return 0;
}
