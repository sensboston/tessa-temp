// Native differential reference for M2.6: the real upstream 5.5.5 RecodeBeamSearch on the network
// outputs of line images, with and without the dictionary. Built against the unchanged recodebeam.cpp,
// lstmrecognizer.cpp, the layers of lstm/ and the ccutil, ccstruct, dict and arch files they need (the same
// list as tests/native/recognize/sources.txt), with the flags of the M1.8 harness (-DFAST_FLOAT
// -DGRAPHICS_DISABLED -fno-access-control -ffp-contract=off, generic dot products only, so the reference is
// dotproduct=generic). No copies and no reimplementations: the harness only runs the real functions and
// prints what they return. -fno-access-control lets it read the private lattice (beam_,
// secondary_beam_) and call the private ExtractBestPaths and ExtractPathAsUnicharIds, which are the first
// half of the public ExtractBestPathAsWords (the second half builds WERD_RES, which is not linked).
//
// Usage: recodebeam-harness <tessdata-root> <cases.tsv> <image-dir> <output-file>
//
// The cases are the ones of the recognize reference (id, quality, lang, image). For every model two
// recognizers are loaded from the same traineddata: "nodict" (Load with an empty lang, dict_ is null) and
// "dict" (Load with the language, as Tesseract does with --oem 1, so the LSTM dictionaries are loaded).
// For every case and for the two variants
//   B  invert_threshold 0.7 (the Tesseract default), re_invert false, upside_down false
//   E  invert_threshold 0.0, upside_down true (a wrong-way image: the outputs are noise, the beam is stressed)
// the network runs once (RecognizeLine, the second overload) and each mode makes its beam search (one search
// object per recognizer, as search_ of LSTMRecognizer, so the pools and heaps are reused from line to line)
// and does what the first overload of RecognizeLine does around the beam search:
//   1. Decode(outputs, kDictRatio 2.25, kCertOffset -0.085, worst_dict_cert = kWorstDictCertainty /
//      kCertaintyScale of linerec.cpp (float -25 / float 7), &unicharset, lstm_choice_mode 0);
//   2. the best path (ExtractBestPathAsLabels, ExtractBestPathAsUnicharIds, and the unichar ids with the
//      character boundaries as the start of ExtractBestPathAsWords makes them);
//   3. a second Decode with lstm_choice_mode 2, the first extractSymbolChoices, kChoiceIterations times
//      DecodeSecondaryBeams and extractSymbolChoices, segmentTimestepsByCharacters and
//      combineSegmentedTimesteps, with the clean-up of the end of RecognizeLine.
// Rows (tab separated; floats and doubles are IEEE 754 bit patterns in hex; a list is comma separated, "-"
// when empty; <p> = <case> <variant> <mode>):
//   HARNESS recodebeam 1
//   DICT <quality> <lang> <1 if dict_ is loaded else 0> <space delimited 0|1>
//   V <p> <ok 0|1> <width>
//   STEPS <p> <steps> <32-bit hash of every step of beam_, comma separated>  (step hash: see StepHash)
//   LAB <p> <labels> <xcoords>                 (ExtractBestPathAsLabels)
//   UID <p> <ids> <certs> <ratings> <xcoords>  (ExtractBestPathAsUnicharIds)
//   CB  <p> <ids> <certs> <ratings> <xcoords> <character boundaries>   (ExtractBestPaths and
//       ExtractPathAsUnicharIds with character_boundaries_)
//   TXT <p> <hex of the id_to_unichar_ext of the ids of CB, concatenated>
//   TS  <p> <timesteps count> <hash of timesteps>
//   SEC <p> <iteration> <steps of secondary_beam_> <hash of all its steps>
//   CTC <p> <count> <hash of ctc_choices>      (after the last extractSymbolChoices)
//   EXC <p> <count> <the sets, ";" between, sorted>   (excludedUnichars)
//   SEG <p> <count> <hash of segmentedTimesteps>
//   COMB <p> <count> <hash of combineSegmentedTimesteps>
//   BND <p> <character_boundaries_ after the last extractSymbolChoices>
//   END <p>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <iostream>
#include <map>
#include <memory>
#include <set>
#include <sstream>
#include <string>
#include <unordered_set>
#include <vector>

#include <allheaders.h>

#include "dict.h"
#include "image.h"
#include "imagedata.h"
#include "input.h"
#include "intsimdmatrix.h"
#include "lstmrecognizer.h"
#include "networkio.h"
#include "params.h"
#include "recodebeam.h"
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

static std::string FloatList(const std::vector<float> &values) {
    if (values.empty()) {
        return "-";
    }
    std::string result;
    for (size_t i = 0; i < values.size(); ++i) {
        if (i > 0) {
            result += ',';
        }
        result += Bits(values[i]);
    }
    return result;
}

// 64-bit FNV-1a over a byte stream of little-endian integers.
struct Fnv {
    std::uint64_t hash = UINT64_C(14695981039346656037);
    void Byte(std::uint8_t b) {
        hash ^= b;
        hash *= UINT64_C(1099511628211);
    }
    void U32(std::uint32_t v) {
        for (int i = 0; i < 4; ++i) {
            Byte(static_cast<std::uint8_t>(v >> (8 * i)));
        }
    }
    void U64(std::uint64_t v) {
        for (int i = 0; i < 8; ++i) {
            Byte(static_cast<std::uint8_t>(v >> (8 * i)));
        }
    }
    void I32(int v) {
        U32(static_cast<std::uint32_t>(v));
    }
    void F32(float v) {
        std::uint32_t bits;
        std::memcpy(&bits, &v, sizeof(bits));
        U32(bits);
    }
    void F64(double v) {
        std::uint64_t bits;
        std::memcpy(&bits, &v, sizeof(bits));
        U64(bits);
    }
    void Str(const char *s) {
        for (; *s != '\0'; ++s) {
            Byte(static_cast<std::uint8_t>(*s));
        }
        Byte(0);
    }
};

static std::string Hash16(const Fnv &f) {
    char text[32];
    std::snprintf(text, sizeof(text), "%016llx", static_cast<unsigned long long>(f.hash));
    return text;
}

static std::string Hash8(const Fnv &f) {
    char text[16];
    std::snprintf(text, sizeof(text), "%08x",
                  static_cast<unsigned>((f.hash >> 32) ^ (f.hash & UINT64_C(0xffffffff))));
    return text;
}

using Choices = std::vector<std::vector<std::pair<const char *, float>>>;

static void HashChoices(Fnv &f, const Choices &choices) {
    f.I32(static_cast<int>(choices.size()));
    for (const auto &step : choices) {
        f.I32(static_cast<int>(step.size()));
        for (const auto &c : step) {
            f.Str(c.first);
            f.F32(c.second);
        }
    }
}

// The hash of one step of a lattice: every heap (beam index, size, the slots in heap order) with the key, all
// fields of every node, the position (beam index, slot) of its prev node in the previous step and the
// content of its DawgPositionVector.
static std::string StepHash(const std::vector<RecodeBeamSearch::RecodeBeam *> &beam, int t) {
    std::map<const RecodeNode *, std::pair<int, int>> prev_positions;
    if (t > 0) {
        const RecodeBeamSearch::RecodeBeam *prev = beam[t - 1];
        for (int index = 0; index < RecodeBeamSearch::kNumBeams; ++index) {
            for (int i = 0; i < prev->beams_[index].size(); ++i) {
                prev_positions[&prev->beams_[index].get(i).data()] = std::make_pair(index, i);
            }
        }
    }
    Fnv f;
    const RecodeBeamSearch::RecodeBeam *step = beam[t];
    for (int index = 0; index < RecodeBeamSearch::kNumBeams; ++index) {
        const RecodeHeap &heap = step->beams_[index];
        f.I32(index);
        f.I32(heap.size());
        for (int i = 0; i < heap.size(); ++i) {
            const RecodePair &pair = heap.get(i);
            const RecodeNode &node = pair.data();
            f.F64(pair.key());
            f.I32(node.code);
            f.I32(node.unichar_id);
            f.I32(static_cast<int>(node.permuter));
            f.Byte(node.start_of_dawg ? 1 : 0);
            f.Byte(node.start_of_word ? 1 : 0);
            f.Byte(node.end_of_word ? 1 : 0);
            f.Byte(node.duplicate ? 1 : 0);
            f.F32(node.certainty);
            f.F32(node.score);
            f.U64(node.code_hash);
            if (node.prev == nullptr) {
                f.I32(-1);
                f.I32(-1);
            } else {
                auto found = prev_positions.find(node.prev);
                if (found == prev_positions.end()) {
                    std::cerr << "FAIL: a prev node is not in the previous step (step " << t << ")\n";
                    std::exit(1);
                }
                f.I32(found->second.first);
                f.I32(found->second.second);
            }
            if (node.dawgs == nullptr) {
                f.I32(-1);
            } else {
                f.I32(static_cast<int>(node.dawgs->size()));
                for (const DawgPosition &p : *node.dawgs) {
                    f.U64(static_cast<std::uint64_t>(p.dawg_ref));
                    f.U64(static_cast<std::uint64_t>(p.punc_ref));
                    f.I32(p.dawg_index);
                    f.I32(p.punc_index);
                    f.Byte(p.back_to_punc ? 1 : 0);
                }
            }
        }
    }
    return Hash8(f);
}

static std::string AllSteps(const std::vector<RecodeBeamSearch::RecodeBeam *> &beam, int count,
                            std::string *combined) {
    std::string result;
    Fnv all;
    for (int t = 0; t < count; ++t) {
        std::string h = StepHash(beam, t);
        if (t > 0) {
            result += ',';
        }
        result += h;
        for (char c : h) {
            all.Byte(static_cast<std::uint8_t>(c));
        }
    }
    if (combined != nullptr) {
        *combined = Hash16(all);
    }
    return result.empty() ? "-" : result;
}

struct Variant {
    char name;
    float threshold;
    bool upside_down;
};

static const Variant kVariants[] = {
    {'B', 0.7f, false},
    {'E', 0.0f, true},
};

static const double kDictRatio = 2.25;
static const double kCertOffset = -0.085;
static const int kChoiceIterations = 5; // lstm_choice_iterations

struct Case {
    std::string id, quality, lang, image;
};

static std::string Text(const UNICHARSET &unicharset, const std::vector<int> &ids) {
    std::string text;
    for (int id : ids) {
        text += unicharset.id_to_unichar_ext(id);
    }
    return text;
}

// The beam search of one recognizer, the part of LSTMRecognizer::RecognizeLine (first overload) that comes
// before WERD_RES, and the dumps of it.
static void RunBeam(LSTMRecognizer &rec, std::unique_ptr<RecodeBeamSearch> &search, const std::string &prefix,
                    const NetworkIO &outputs, std::ostream &out) {
    // kWorstDictCertainty / kCertaintyScale of linerec.cpp: float constants, float division.
    const float kWorstDictCertainty = -25.0f;
    const float kCertaintyScale = 7.0f;
    const double worst_dict_cert = kWorstDictCertainty / kCertaintyScale;
    const UNICHARSET &unicharset = rec.GetUnicharset();
    if (search == nullptr) {
        search.reset(new RecodeBeamSearch(rec.recoder_, rec.null_char_, rec.SimpleTextOutput(), rec.dict_));
    }
    // Without a choice mode.
    search->excludedUnichars.clear();
    search->Decode(outputs, kDictRatio, kCertOffset, worst_dict_cert, &unicharset, 0);
    out << "STEPS\t" << prefix << '\t' << search->beam_size_ << '\t'
        << AllSteps(search->beam_, search->beam_size_, nullptr) << '\n';
    std::vector<int> labels, label_x;
    search->ExtractBestPathAsLabels(&labels, &label_x);
    out << "LAB\t" << prefix << '\t' << IntList(labels) << '\t' << IntList(label_x) << '\n';
    std::vector<int> ids, xcoords;
    std::vector<float> certs, ratings;
    search->ExtractBestPathAsUnicharIds(false, &unicharset, &ids, &certs, &ratings, &xcoords);
    out << "UID\t" << prefix << '\t' << IntList(ids) << '\t' << FloatList(certs) << '\t' << FloatList(ratings) << '\t'
        << IntList(xcoords) << '\n';
    // The start of ExtractBestPathAsWords.
    {
        std::vector<const RecodeNode *> best_nodes;
        search->character_boundaries_.clear();
        search->ExtractBestPaths(&best_nodes, nullptr);
        RecodeBeamSearch::ExtractPathAsUnicharIds(best_nodes, &ids, &certs, &ratings, &xcoords,
                                                  &search->character_boundaries_);
        out << "CB\t" << prefix << '\t' << IntList(ids) << '\t' << FloatList(certs) << '\t' << FloatList(ratings)
            << '\t' << IntList(xcoords) << '\t' << IntList(search->character_boundaries_) << '\n';
        out << "TXT\t" << prefix << '\t' << Hex(Text(unicharset, ids)) << '\n';
    }
    // With the choice mode of RecognizeLine (lstm_choice_mode 2).
    search->excludedUnichars.clear();
    search->Decode(outputs, kDictRatio, kCertOffset, worst_dict_cert, &unicharset, 2);
    {
        Fnv f;
        HashChoices(f, search->timesteps);
        out << "TS\t" << prefix << '\t' << search->timesteps.size() << '\t' << Hash16(f) << '\n';
    }
    {
        std::vector<const RecodeNode *> best_nodes;
        search->character_boundaries_.clear();
        search->ExtractBestPaths(&best_nodes, nullptr);
        RecodeBeamSearch::ExtractPathAsUnicharIds(best_nodes, &ids, &certs, &ratings, &xcoords,
                                                  &search->character_boundaries_);
    }
    search->extractSymbolChoices(&unicharset);
    for (int i = 0; i < kChoiceIterations; ++i) {
        search->DecodeSecondaryBeams(outputs, kDictRatio, kCertOffset, worst_dict_cert, &unicharset);
        std::string combined;
        AllSteps(search->secondary_beam_, static_cast<int>(search->secondary_beam_.size()), &combined);
        out << "SEC\t" << prefix << '\t' << i << '\t' << search->secondary_beam_.size() << '\t' << combined << '\n';
        search->extractSymbolChoices(&unicharset);
    }
    search->segmentTimestepsByCharacters();
    {
        Fnv f;
        HashChoices(f, search->ctc_choices);
        out << "CTC\t" << prefix << '\t' << search->ctc_choices.size() << '\t' << Hash16(f) << '\n';
        std::string sets;
        for (size_t i = 0; i < search->excludedUnichars.size(); ++i) {
            std::set<int> sorted(search->excludedUnichars[i].begin(), search->excludedUnichars[i].end());
            std::vector<int> values(sorted.begin(), sorted.end());
            if (i > 0) {
                sets += ';';
            }
            sets += IntList(values);
        }
        out << "EXC\t" << prefix << '\t' << search->excludedUnichars.size() << '\t' << (sets.empty() ? "-" : sets)
            << '\n';
        Fnv g;
        g.I32(static_cast<int>(search->segmentedTimesteps.size()));
        for (const auto &segment : search->segmentedTimesteps) {
            HashChoices(g, segment);
        }
        out << "SEG\t" << prefix << '\t' << search->segmentedTimesteps.size() << '\t' << Hash16(g) << '\n';
        Choices combined = search->combineSegmentedTimesteps(&search->segmentedTimesteps);
        Fnv h;
        HashChoices(h, combined);
        out << "COMB\t" << prefix << '\t' << combined.size() << '\t' << Hash16(h) << '\n';
        out << "BND\t" << prefix << '\t' << IntList(search->character_boundaries_) << '\n';
    }
    search->segmentedTimesteps.clear();
    search->ctc_choices.clear();
    search->excludedUnichars.clear();
}

// glibc dispatches expf to a -mfma -mavx2 build on CPUs with FMA and AVX2 and to a plain SSE2 build otherwise;
// they disagree on two floats (tests/native/functions/harness.cpp), the reference needs the FMA one (the
// beam search uses expf through NetworkIO::ProbToCertainty).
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

static bool LoadModel(const std::string &root, const std::string &quality, const std::string &lang,
                      const ParamsVectors *params, bool with_dict, TessdataManager *mgr, LSTMRecognizer *rec) {
    std::string path = root + "/tessdata_" + quality + "/" + lang + ".traineddata";
    if (!mgr->Init(path.c_str())) {
        std::cerr << "FAIL: cannot read " << path << "\n";
        return false;
    }
    if (!rec->Load(params, with_dict ? lang : std::string(), mgr)) {
        std::cerr << "FAIL: cannot load " << path << "\n";
        return false;
    }
    return true;
}

int main(int argc, char **argv) {
    if (argc != 5) {
        std::cerr << "Usage: recodebeam-harness tessdata-root cases.tsv image-dir output-file\n";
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
    out << "HARNESS\trecodebeam\t1\n";
    std::vector<std::pair<std::string, std::string>> models;
    for (const Case &c : cases) {
        std::pair<std::string, std::string> key(c.quality, c.lang);
        if (std::find(models.begin(), models.end(), key) == models.end()) {
            models.push_back(key);
        }
    }
    ParamsVectors no_params;
    int total = 0;
    int beams = 0;
    for (const auto &model : models) {
        TessdataManager mgr_plain, mgr_dict;
        LSTMRecognizer plain, with_dict;
        if (!LoadModel(argv[1], model.first, model.second, &no_params, false, &mgr_plain, &plain) ||
            !LoadModel(argv[1], model.first, model.second, &no_params, true, &mgr_dict, &with_dict)) {
            return 1;
        }
        if (plain.dict_ != nullptr) {
            std::cerr << "FAIL: the plain recognizer has a dictionary\n";
            return 1;
        }
        out << "DICT\t" << model.first << '\t' << model.second << '\t' << (with_dict.dict_ != nullptr ? 1 : 0) << '\t'
            << (with_dict.dict_ != nullptr && with_dict.dict_->IsSpaceDelimitedLang() ? 1 : 0) << '\n';
        std::unique_ptr<RecodeBeamSearch> plain_search, dict_search;
        for (const Case &c : cases) {
            if (c.quality != model.first || c.lang != model.second) {
                continue;
            }
            std::string path = std::string(argv[3]) + "/" + c.image;
            Pix *pix = pixRead(path.c_str());
            if (pix == nullptr) {
                std::cerr << "FAIL: cannot read image " << path << "\n";
                return 1;
            }
            ImageData data(false, pix);
            for (const Variant &v : kVariants) {
                NetworkIO inputs, outputs;
                float scale = 0.0f;
                bool ok = plain.RecognizeLine(data, v.threshold, false, false, v.upside_down, &scale, &inputs,
                                              &outputs);
                std::string head = c.id + "\t" + v.name;
                for (int mode = 0; mode < 2; ++mode) {
                    std::string prefix = head + "\t" + (mode == 0 ? "nodict" : "dict");
                    out << "V\t" << prefix << '\t' << (ok ? 1 : 0) << '\t' << (ok ? outputs.Width() : 0) << '\n';
                    if (!ok || outputs.Width() == 0) {
                        continue;
                    }
                    if (mode == 0) {
                        RunBeam(plain, plain_search, prefix, outputs, out);
                    } else {
                        RunBeam(with_dict, dict_search, prefix, outputs, out);
                    }
                    out << "END\t" << prefix << '\n';
                    ++beams;
                }
            }
            ++total;
        }
    }
    out << "DONE\t" << total << '\t' << beams << '\n';
    std::cerr << total << " cases, " << beams << " beam searches\n";
    return out ? 0 : 1;
}
