// Native differential reference for M1.8: from a line image to the network outputs and the
// decoded text, as the real upstream 5.5.5 code does it. Built against the unchanged
// imagedata.cpp, input.cpp, lstmrecognizer.cpp, recodebeam.cpp, the layers of lstm/ and the
// ccutil, ccstruct, dict and arch files they need; no copies and no reimplementations. The
// flags are -DNDEBUG -O2 -ffp-contract=off -DFAST_FLOAT -DGRAPHICS_DISABLED -fno-access-control
// (the last one lets the harness call the protected LabelsViaSimpleText, DecodeLabel and
// DecodeSingleLabel). No HAVE_* macro is defined, so only the generic dot products exist
// (dotproduct=generic), and the harness fails if a SIMD int matrix is active. The linked
// libtesseract of the oracle is not used: its classes carry the dump patch, and the oracle
// links only the Leptonica of the oracle.
//
// Usage: recognize-harness <tessdata-root> <cases.tsv> <image-dir> <output-file>
//
// <tessdata-root> holds tessdata_fast/ and tessdata_best/. cases.tsv has the columns
// id, quality, lang, image (relative to <image-dir>); rows of one model are not required to
// be adjacent. For every case the image is read with pixRead, an ImageData is made from it
// (ImageData(false, pix), the PNG round trip of upstream included) and the second overload of
// LSTMRecognizer::RecognizeLine runs five variants:
//   A  invert_threshold 0.0, re_invert false, upside_down false
//   B  invert_threshold 0.7 (the Tesseract default), re_invert false
//   C  invert_threshold 1.0 (the inverted pass always runs), re_invert false
//   D  invert_threshold 1.0, re_invert true
//   E  invert_threshold 0.0, upside_down true
// For every variant that returns true the text file gets the following rows (tab separated,
// all numbers decimal unless the name says hex; floats are IEEE 754 bit patterns in 8 hex
// digits; a tensor is "<int8|float32> <width> <features> <batch> <height> <stride width>
// <fnv1a-64 of the values, hex> <first values, hex, up to 16, comma separated>"; a value
// list is comma separated, "-" when empty):
//   MODEL <quality> <lang> <num outputs> <null char> <int mode 0|1> <int input 0|1>
//         <simple text 0|1> <is recoding 0|1> <min width>
//   SLB   <quality> <lang> <label> <hex of DecodeSingleLabel(label)>     (every label)
//   V     <case> <variant> <ok 0|1> <scale factor, hex>
//   IN    <case> <variant> <tensor of the inputs>
//   OUT   <case> <variant> <tensor of the outputs>
//   STATS <case> <variant> <min, mean, sd of OutputStats, hex>
//   LAB   <case> <variant> <labels> <xcoords>     (LabelsFromOutputs)
//   TXT   <case> <variant> <hex of DecodeLabels(labels of LAB)>
//   SLAB  <case> <variant> <labels> <xcoords>     (LabelsViaSimpleText)
//   STXT  <case> <variant> <hex of DecodeLabels(labels of SLAB)>
//   DLB   <case> <variant> <start> <end> <decoded id> <hex>   (DecodeLabel of every label
//                          of SLAB as start, the labels of SLAB, decoded id requested)
//   END   <case>
// LabelsFromOutputs of a CTC network runs the real RecodeBeamSearch; the managed port of it is
// M2.6, so the managed test only decodes the recorded labels.
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <iostream>
#include <map>
#include <memory>
#include <sstream>
#include <string>
#include <vector>

#include <allheaders.h>

#include "image.h"
#include "imagedata.h"
#include "input.h"
#include "intsimdmatrix.h"
#include "lstmrecognizer.h"
#include "networkio.h"
#include "serialis.h"
#include "simddetect.h"
#include "tessdatamanager.h"

using namespace tesseract;

static std::string Hex(const std::string &s) {
    static const char *digits = "0123456789abcdef";
    std::string result;
    for (unsigned char c : s) {
        result += digits[c >> 4];
        result += digits[c & 15];
    }
    return result.empty() ? "-" : result;
}

static std::string Bits(float value) {
    std::uint32_t bits;
    std::memcpy(&bits, &value, sizeof(bits));
    char text[16];
    std::snprintf(text, sizeof(text), "%08x", bits);
    return text;
}

static std::string IntList(const std::vector<int> &values) {
    if (values.empty()) {
        return "-";
    }
    std::string result;
    for (size_t i = 0; i < values.size(); ++i) {
        if (i > 0) {
            result += ',';
        }
        result += std::to_string(values[i]);
    }
    return result;
}

// glibc dispatches expf to a -mfma -mavx2 build on CPUs with FMA and AVX2 and to a plain SSE2
// build otherwise; they disagree on two floats (tests/native/functions/harness.cpp), the
// reference needs the FMA one.
static const char *ExpfReferenceProblem() {
    static volatile std::uint32_t inputs[2] = {0xc27c65d9u, 0x4202422fu};
    const std::uint32_t expected[2] = {0x11fa2993u, 0x56fc9f1cu};
    for (int i = 0; i < 2; ++i) {
        std::uint32_t input = inputs[i];
        float x;
        std::memcpy(&x, &input, sizeof(x));
        float y = expf(x);
        std::uint32_t bits;
        std::memcpy(&bits, &y, sizeof(bits));
        if (bits != expected[i]) {
            return "expf is not the glibc FMA variant: the reference needs a CPU with FMA and AVX2.";
        }
    }
    return nullptr;
}

static std::string Tensor(const NetworkIO &io) {
    std::uint64_t hash = UINT64_C(14695981039346656037);
    std::string first;
    int count = 0;
    const int width = io.Width();
    const int features = io.NumFeatures();
    auto mix = [&hash](std::uint8_t byte) {
        hash ^= byte;
        hash *= UINT64_C(1099511628211);
    };
    for (int t = 0; t < width; ++t) {
        for (int j = 0; j < features; ++j) {
            if (io.int_mode()) {
                std::int8_t v = io.i(t)[j];
                mix(static_cast<std::uint8_t>(v));
                if (count < 16) {
                    char text[8];
                    std::snprintf(text, sizeof(text), "%02x", static_cast<unsigned>(static_cast<std::uint8_t>(v)));
                    first += (count > 0 ? "," : "");
                    first += text;
                }
            } else {
                float v = io.f(t)[j];
                std::uint32_t bits;
                std::memcpy(&bits, &v, sizeof(bits));
                for (int b = 0; b < 4; ++b) {
                    mix(static_cast<std::uint8_t>(bits >> (8 * b)));
                }
                if (count < 16) {
                    first += (count > 0 ? "," : "");
                    first += Bits(v);
                }
            }
            ++count;
        }
    }
    const StrideMap &map = io.stride_map();
    char hashtext[32];
    std::snprintf(hashtext, sizeof(hashtext), "%016llx", static_cast<unsigned long long>(hash));
    std::ostringstream out;
    out << (io.int_mode() ? "int8" : "float32") << '\t' << width << '\t' << features << '\t'
        << map.Size(FD_BATCH) << '\t' << map.Size(FD_HEIGHT) << '\t' << map.Size(FD_WIDTH) << '\t' << hashtext
        << '\t' << (first.empty() ? "-" : first);
    return out.str();
}

struct Variant {
    char name;
    float threshold;
    bool re_invert;
    bool upside_down;
};

static const Variant kVariants[] = {
    {'A', 0.0f, false, false}, {'B', 0.7f, false, false}, {'C', 1.0f, false, false},
    {'D', 1.0f, true, false},  {'E', 0.0f, false, true},
};

struct Case {
    std::string id, quality, lang, image;
};

static bool LoadModel(const std::string &root, const std::string &quality, const std::string &lang,
                      TessdataManager *mgr, LSTMRecognizer *recognizer) {
    std::string path = root + "/tessdata_" + quality + "/" + lang + ".traineddata";
    if (!mgr->Init(path.c_str())) {
        std::cerr << "FAIL: cannot read " << path << "\n";
        return false;
    }
    if (!recognizer->Load(nullptr, "", mgr)) {
        std::cerr << "FAIL: cannot load " << path << "\n";
        return false;
    }
    return true;
}

static void RunCase(LSTMRecognizer &rec, const Case &c, const std::string &image_dir, std::ostream &out,
                    int *forwards) {
    std::string path = image_dir + "/" + c.image;
    Pix *pix = pixRead(path.c_str());
    if (pix == nullptr) {
        std::cerr << "FAIL: cannot read image " << path << "\n";
        std::exit(1);
    }
    ImageData data(false, pix);
    for (const Variant &v : kVariants) {
        NetworkIO inputs, outputs;
        float scale = 0.0f;
        bool ok = rec.RecognizeLine(data, v.threshold, false, v.re_invert, v.upside_down, &scale, &inputs, &outputs);
        ++*forwards;
        std::string head = c.id + "\t" + v.name;
        out << "V\t" << head << '\t' << (ok ? 1 : 0) << '\t' << (ok ? Bits(scale) : std::string("-")) << '\n';
        if (!ok) {
            continue;
        }
        out << "IN\t" << head << '\t' << Tensor(inputs) << '\n';
        out << "OUT\t" << head << '\t' << Tensor(outputs) << '\n';
        float min_output, mean_output, sd;
        rec.OutputStats(outputs, &min_output, &mean_output, &sd);
        out << "STATS\t" << head << '\t' << Bits(min_output) << '\t' << Bits(mean_output) << '\t' << Bits(sd) << '\n';
        std::vector<int> labels, xcoords;
        rec.LabelsFromOutputs(outputs, &labels, &xcoords);
        out << "LAB\t" << head << '\t' << IntList(labels) << '\t' << IntList(xcoords) << '\n';
        out << "TXT\t" << head << '\t' << Hex(rec.DecodeLabels(labels)) << '\n';
        std::vector<int> simple_labels, simple_xcoords;
        rec.LabelsViaSimpleText(outputs, &simple_labels, &simple_xcoords);
        out << "SLAB\t" << head << '\t' << IntList(simple_labels) << '\t' << IntList(simple_xcoords) << '\n';
        out << "STXT\t" << head << '\t' << Hex(rec.DecodeLabels(simple_labels)) << '\n';
        for (unsigned start = 0; start < simple_labels.size(); ++start) {
            unsigned end = 0;
            int decoded = -12345;
            std::string text = rec.DecodeLabel(simple_labels, start, &end, &decoded);
            out << "DLB\t" << head << '\t' << start << '\t' << end << '\t' << decoded << '\t' << Hex(text) << '\n';
        }
    }
    out << "END\t" << c.id << '\n';
}

int main(int argc, char **argv) {
    if (argc != 5) {
        std::cerr << "Usage: recognize-harness tessdata-root cases.tsv image-dir output-file\n";
        return 2;
    }
    const char *problem = ExpfReferenceProblem();
    if (problem != nullptr) {
        std::cerr << "FAIL: " << problem << "\n";
        return 1;
    }
    SIMDDetect::Update();
    if (IntSimdMatrix::intSimdMatrix != nullptr) {
        std::cerr << "FAIL: a SIMD int matrix is active, the reference must be generic\n";
        return 1;
    }
    std::ifstream cases_file(argv[2]);
    if (!cases_file) {
        std::cerr << "FAIL: cannot read " << argv[2] << "\n";
        return 1;
    }
    std::vector<Case> cases;
    std::string line;
    while (std::getline(cases_file, line)) {
        if (line.empty() || line[0] == '#') {
            continue;
        }
        std::istringstream fields(line);
        Case c;
        if (!std::getline(fields, c.id, '\t') || !std::getline(fields, c.quality, '\t') ||
            !std::getline(fields, c.lang, '\t') || !std::getline(fields, c.image, '\t')) {
            std::cerr << "FAIL: bad case row: " << line << "\n";
            return 1;
        }
        if (c.id == "id") {
            continue; // header
        }
        cases.push_back(c);
    }
    std::ofstream out(argv[4]);
    if (!out) {
        std::cerr << "FAIL: cannot write " << argv[4] << "\n";
        return 1;
    }
    out << "HARNESS\trecognize\t1\n";
    // Group the cases by model, in the order of the first appearance.
    std::vector<std::pair<std::string, std::string>> models;
    for (const Case &c : cases) {
        std::pair<std::string, std::string> key(c.quality, c.lang);
        bool found = false;
        for (const auto &m : models) {
            found = found || m == key;
        }
        if (!found) {
            models.push_back(key);
        }
    }
    int forwards = 0;
    int total = 0;
    for (const auto &model : models) {
        TessdataManager mgr;
        LSTMRecognizer rec;
        if (!LoadModel(argv[1], model.first, model.second, &mgr, &rec)) {
            return 1;
        }
        out << "MODEL\t" << model.first << '\t' << model.second << '\t' << rec.NumOutputs() << '\t' << rec.null_char_
            << '\t' << (rec.IsIntMode() ? 1 : 0) << '\t' << (rec.IntInput() ? 1 : 0) << '\t'
            << (rec.SimpleTextOutput() ? 1 : 0) << '\t' << (rec.IsRecoding() ? 1 : 0) << '\t'
            << rec.network_->XScaleFactor() << '\n';
        for (int label = 0; label < rec.NumOutputs(); ++label) {
            out << "SLB\t" << model.first << '\t' << model.second << '\t' << label << '\t'
                << Hex(rec.DecodeSingleLabel(label)) << '\n';
        }
        for (const Case &c : cases) {
            if (c.quality == model.first && c.lang == model.second) {
                RunCase(rec, c, argv[3], out, &forwards);
                ++total;
            }
        }
    }
    out << "DONE\t" << total << '\t' << forwards << '\n';
    std::cerr << total << " cases, " << forwards << " recognitions\n";
    return out ? 0 : 1;
}
