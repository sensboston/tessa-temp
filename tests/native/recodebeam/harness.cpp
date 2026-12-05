// Native differential reference for M2.6: the real upstream 5.5.5 RecodeBeamSearch on the network
// outputs of line images, with and without the dictionary. Built against the unchanged recodebeam.cpp,
// lstmrecognizer.cpp, the layers of lstm/ and the ccutil, ccstruct, dict and arch files they need (the same
// list as tests/native/recognize/sources.txt), with the flags of the M1.8 harness (-DFAST_FLOAT
// -DGRAPHICS_DISABLED -fno-access-control -ffp-contract=off, generic dot products only, so the reference is
// dotproduct=generic). No copies and no reimplementations: the harness only runs the real functions and
// prints what they return. -fno-access-control lets it read the private lattice (beam_,
// secondary_beam_) and call the private ExtractBestPaths and ExtractPathAsUnicharIds, which are the first
// half of the public ExtractBestPathAsWords.
//
// The words: for every case the harness also calls the real LSTMRecognizer::RecognizeLine that fills a
// PointerVector<WERD_RES> (ExtractBestPathAsWords, InitializeWord and the lstm_choice_mode part), see
// RunWords, and dumps every WERD_RES (DumpWord) to the second output file (words-file):
//   HARNESS words 1
//   WV <case> <variant> <mode> <ok 0|1> <width>      the network run of the variant (B or R) and mode
//   WS <p> <line box> <number of words>              <p> = <case> <variant> <mode> <lstm_choice_mode>
//   WD <p> <k> <fields of word k>                    the WERD (box, blobs), best_choice, raw_choice, the
//                                                    cooked choices, reject map, flags, numbers
//   WM <p> <k> <dimension> <bandwidth> <cells>       the ratings matrix, every cell with its BLOB_CHOICEs
//   WT <p> <k> <timesteps> <hash> <segmented> <hash> <symbol choices> <hash>
//   WE <p>
//   DONE <cases> <runs>
// The real RecognizeLine runs the network itself with upside_down false: variant R rotates the image by 180
// degrees before (and uses invert_threshold 0.0), variant B is invert_threshold 0.7. The line box moves with
// the index of the case (LineBox). lstm_choice_mode and lstm_choice_amount: 0/5, 1/3 and 2/5.
//
// Usage: recodebeam-harness <tessdata-root> <cases.tsv> <image-dir> <output-file> <words-file>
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

#include "boxword.h"
#include "coutln.h"
#include "dict.h"
#include "image.h"
#include "imagedata.h"
#include "input.h"
#include "intsimdmatrix.h"
#include "lstmrecognizer.h"
#include "networkio.h"
#include "pageres.h"
#include "params.h"
#include "ratngs.h"
#include "recodebeam.h"
#include "rejctmap.h"
#include "serialis.h"
#include "stepblob.h"
#include "simddetect.h"
#include "tessdatamanager.h"
#include "werd.h"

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

// ---- the words of the first RecognizeLine overload ------------------------------------------------

static std::string N(long long v) {
    return std::to_string(v);
}

static std::string BoxText(const tesseract::TBOX &b) {
    return N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());
}

static std::string RejText(const REJ &r) {
    std::string s;
    for (int f = R_TESS_FAILURE; f <= R_MINIMAL_REJ_ACCEPT; ++f) {
        s += r.flag(static_cast<REJ_FLAGS>(f)) ? '1' : '0';
    }
    s += r.display_char();
    s += r.perm_rejected() ? 'p' : '-';
    s += r.rejected() ? 'r' : '-';
    s += r.accept_if_good_quality() ? 'g' : '-';
    s += r.recoverable() ? 'v' : '-';
    return s;
}

static std::string RejmapText(const REJMAP &m) {
    std::string s = N(m.length()) + "/" + N(m.accept_count()) + "/" + N(m.reject_count()) + "/" +
                    (m.recoverable_rejects() ? "1" : "0") + (m.quality_recoverable_rejects() ? "1" : "0");
    for (unsigned i = 0; i < m.length(); ++i) {
        s += " " + RejText(m[i]);
    }
    return s;
}

static std::string ChoiceText(const WERD_CHOICE *c) {
    if (c == nullptr) {
        return "null";
    }
    std::string s = "len=" + N(c->length()) + " r=" + Bits(c->rating()) + " c=" + Bits(c->certainty()) +
                    " p=" + N(c->permuter()) + " af=" + Bits(c->adjust_factor()) +
                    " da=" + N(c->dangerous_ambig_found() ? 1 : 0) +
                    " so=" + N(c->unichars_in_script_order() ? 1 : 0) + " xh=" + Bits(c->min_x_height()) + "," +
                    Bits(c->max_x_height()) + " ids=";
    for (unsigned i = 0; i < c->length(); ++i) {
        s += (i ? "," : "") + N(c->unichar_id(i));
    }
    s += " st=";
    for (unsigned i = 0; i < c->length(); ++i) {
        s += (i ? "," : "") + N(c->state(i));
    }
    s += " ce=";
    for (unsigned i = 0; i < c->length(); ++i) {
        s += (i ? "," : "") + Bits(c->certainty(i));
    }
    s += " sp=";
    for (unsigned i = 0; i < c->length(); ++i) {
        s += (i ? "," : "") + N(c->BlobPosition(i));
    }
    s += " u=" + Hex(c->unichar_string());
    return s;
}

static std::string BlobChoiceText(BLOB_CHOICE *b) {
    return N(b->unichar_id()) + ":" + Bits(b->rating()) + ":" + Bits(b->certainty()) + ":" + N(b->fontinfo_id()) +
           ":" + N(b->fontinfo_id2()) + ":" + N(b->script_id()) + ":" + N(b->matrix_cell().col) + "/" +
           N(b->matrix_cell().row) + ":" + Bits(b->min_xheight()) + ":" + Bits(b->max_xheight()) + ":" +
           Bits(b->yshift()) + ":" + N(b->classifier());
}

static std::string BoxWordText(const BoxWord *b) {
    if (b == nullptr) {
        return "null";
    }
    std::string s = N(b->length()) + ":" + BoxText(b->bounding_box());
    for (unsigned i = 0; i < b->length(); ++i) {
        s += ";" + BoxText(b->BlobBox(i));
    }
    return s;
}

// The blobs of a list: the box, the number of outlines and for every outline its box, start, path length, area,
// number of children and a hash of all steps.
static std::string BlobsText(C_BLOB_LIST *list) {
    std::string s;
    C_BLOB_IT it(list);
    for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
        C_BLOB *blob = it.data();
        s += ";" + BoxText(blob->bounding_box()) + "/" + N(blob->out_list()->length());
        C_OUTLINE_IT oit(blob->out_list());
        for (oit.mark_cycle_pt(); !oit.cycled_list(); oit.forward()) {
            C_OUTLINE *o = oit.data();
            Fnv f;
            for (int i = 0; i < o->pathlength(); ++i) {
                f.I32(o->step_dir(i).get_dir());
            }
            s += "{" + BoxText(o->bounding_box()) + "," + N(o->start_pos().x()) + "," + N(o->start_pos().y()) + "," +
                 N(o->pathlength()) + "," + N(o->area()) + "," + N(o->child()->length()) + "," + Hash16(f) + "}";
        }
    }
    return s.empty() ? "-" : s.substr(1);
}

static std::string WordText(WERD *w) {
    if (w == nullptr) {
        return "null";
    }
    int flags = 0;
    for (int f = W_SEGMENTED; f <= W_INVERSE; ++f) {
        if (w->flag(static_cast<WERD_FLAGS>(f))) {
            flags |= 1 << f;
        }
    }
    return N(w->space()) + " " + N(flags) + " " + N(w->script_id()) + " " + BoxText(w->bounding_box()) + " " +
           N(w->cblob_list()->length()) + " " + N(w->rej_cblob_list()->length()) + " " + Hex(w->text()) + " " +
           BlobsText(w->cblob_list()) + " " + BlobsText(w->rej_cblob_list());
}

// The lines of one tesseract::WERD_RES: WD (the fields), WM (the ratings matrix: every cell of the band with its
// BLOB_CHOICE list), WT (the timesteps, the segmented timesteps and the symbol choices).
static void DumpWord(std::ostream &out, const std::string &prefix, int k, tesseract::WERD_RES *r) {
    std::string s = "word=" + WordText(r->word);
    s += " bln=" + BoxWordText(r->bln_boxes);
    s += " row=" + N(r->blob_row != nullptr ? 1 : 0);
    s += " uch=" + N(r->uch_set != nullptr ? static_cast<int>(r->uch_set->size()) : -1);
    s += " chop=" + N(r->chopped_word != nullptr ? 1 : 0);
    s += " seams=" + N(r->seam_array.size());
    s += " bw=" + IntList(r->blob_widths) + " bg=" + IntList(r->blob_gaps);
    s += " lead=" + N(r->leading_space ? 1 : 0) + " end=" + N(r->end);
    int best_index = -1;
    {
        int i = 0;
        WERD_CHOICE_IT it(&r->best_choices);
        for (it.mark_cycle_pt(); !it.cycled_list(); it.forward(), ++i) {
            if (it.data() == r->best_choice) {
                best_index = i;
            }
        }
    }
    s += " best=" + N(best_index) + "/" + ChoiceText(r->best_choice);
    s += " raw=" + ChoiceText(r->raw_choice);
    s += " ep=" + ChoiceText(r->ep_choice);
    s += " cooked=" + N(r->best_choices.length());
    {
        WERD_CHOICE_IT it(&r->best_choices);
        for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
            s += ";" + ChoiceText(it.data());
        }
    }
    s += " bb=" + N(r->blamer_bundle != nullptr ? 1 : 0);
    s += " rb=" + N(r->rebuild_word != nullptr ? 1 : 0);
    s += " box=" + BoxWordText(r->box_word);
    s += " bs=" + IntList(r->best_state);
    s += " ct=" + N(r->correct_text.size());
    s += " rej=" + RejmapText(r->reject_map);
    s += " fl=" + N(r->tess_failed) + N(r->tess_accepted) + N(r->tess_would_adapt) + N(r->done) +
         N(r->small_caps) + N(r->underlined) + N(r->odd_size) + N(r->budget_skipped) + N(r->guessed_x_ht) +
         N(r->guessed_caps_ht) + N(r->combination) + N(r->part_of_combo) + N(r->reject_spaces) +
         N(r->fontinfo != nullptr) + N(r->fontinfo2 != nullptr);
    s += " fc=" + N(r->fontinfo_id_count) + "," + N(r->fontinfo_id2_count) + " cr=" + N(r->unlv_crunch_mode);
    s += " h=" + Bits(r->x_height) + "," + Bits(r->caps_height) + "," + Bits(r->baseline_shift) + "," +
         Bits(r->space_certainty);
    out << "WD\t" << prefix << '\t' << k << '\t' << s << '\n';
    // The ratings matrix.
    MATRIX *m = r->ratings;
    if (m == nullptr) {
        out << "WM\t" << prefix << '\t' << k << "\tnull\n";
    } else {
        std::string cells;
        for (int col = 0; col < m->dimension(); ++col) {
            for (int row = col; row < m->dimension() && row < col + m->bandwidth(); ++row) {
                BLOB_CHOICE_LIST *list = m->get(col, row);
                cells += " " + N(col) + "," + N(row) + ":";
                if (list == nullptr) {
                    cells += "null";
                } else {
                    cells += N(list->length());
                    tesseract::BLOB_CHOICE_IT it(list);
                    for (it.mark_cycle_pt(); !it.cycled_list(); it.forward()) {
                        cells += "|" + BlobChoiceText(it.data());
                    }
                }
            }
        }
        out << "WM\t" << prefix << '\t' << k << '\t' << m->dimension() << '\t' << m->bandwidth() << '\t'
            << (cells.empty() ? "-" : cells.substr(1)) << '\n';
    }
    // The timesteps and the symbol choices: counts and hashes of every entry.
    Fnv t;
    HashChoices(t, r->timesteps);
    Fnv g;
    g.I32(static_cast<int>(r->segmented_timesteps.size()));
    size_t inner = 0;
    for (const auto &segment : r->segmented_timesteps) {
        HashChoices(g, segment);
        inner += segment.size();
    }
    Fnv c;
    HashChoices(c, r->CTC_symbol_choices);
    out << "WT\t" << prefix << '\t' << k << '\t' << r->timesteps.size() << '\t' << Hash16(t) << '\t'
        << r->segmented_timesteps.size() << '/' << inner << '\t' << Hash16(g) << '\t'
        << r->CTC_symbol_choices.size() << '\t' << Hash16(c) << '\n';
}

// The variants of the words: B (invert_threshold 0.7) and R (the image is rotated by 180 degrees before it is
// given to the recognizer, invert_threshold 0.0: the outputs are noise). The real RecognizeLine runs the
// network itself with upside_down false, so the rotation is made on the image.
struct WordsVariant {
    char name;
    float threshold;
    bool rotate;
};

static const WordsVariant kWordsVariants[] = {
    {'B', 0.7f, false},
    {'R', 0.0f, true},
};

// lstm_choice_mode and lstm_choice_amount of the calls.
static const int kChoiceModes[3][2] = {{0, 5}, {1, 3}, {2, 5}};

// The line box of the case with this index: left and bottom move with the index (also below zero), the box has
// the size of the image.
static tesseract::TBOX LineBox(int index, int width, int height) {
    int left = (index * 37) % 211 - 40;
    int bottom = (index * 11) % 97 - 5;
    return tesseract::TBOX(static_cast<int16_t>(left), static_cast<int16_t>(bottom), static_cast<int16_t>(left + width),
                static_cast<int16_t>(bottom + height));
}

// The real LSTMRecognizer::RecognizeLine that fills the words, and the dump of the words.
static void RunWords(LSTMRecognizer &rec, const ImageData &data, float threshold, int index, int width, int height,
                     int choice_mode, int choice_amount, const std::string &prefix, std::ostream &out) {
    // kWorstDictCertainty / kCertaintyScale of linerec.cpp: float constants, float division.
    const float kWorstDictCertainty = -25.0f;
    const float kCertaintyScale = 7.0f;
    const double worst_dict_cert = kWorstDictCertainty / kCertaintyScale;
    PointerVector<tesseract::WERD_RES> words;
    tesseract::TBOX line_box = LineBox(index, width, height);
    rec.RecognizeLine(data, threshold, false, worst_dict_cert, line_box, &words, choice_mode, choice_amount);
    out << "WS\t" << prefix << '\t' << BoxText(line_box) << '\t' << words.size() << '\n';
    for (size_t k = 0; k < words.size(); ++k) {
        DumpWord(out, prefix, static_cast<int>(k), words[k]);
    }
    out << "WE\t" << prefix << '\n';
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
    if (argc != 6) {
        std::cerr << "Usage: recodebeam-harness tessdata-root cases.tsv image-dir output-file words-file\n";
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
    std::ofstream words_out(argv[5]);
    if (!words_out) {
        std::cerr << "FAIL: cannot write " << argv[5] << "\n";
        return 1;
    }
    int word_runs = 0;
    words_out << "HARNESS\twords\t1\n";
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
            // ImageData takes the Pix and destroys it: the words below work on copies.
            const int width = static_cast<int>(pixGetWidth(pix));
            const int height = static_cast<int>(pixGetHeight(pix));
            Pix *original = pixCopy(nullptr, pix);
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
            // The real RecognizeLine that fills the words: for both variants, with and without the dictionary
            // and for lstm_choice_mode 0, 1 and 2. The first call of a recognizer makes its search_.
            const int case_index = static_cast<int>(&c - cases.data());
            for (const WordsVariant &wv : kWordsVariants) {
                Pix *variant_pix = wv.rotate ? pixRotate180(nullptr, original) : pixCopy(nullptr, original);
                if (variant_pix == nullptr) {
                    std::cerr << "FAIL: cannot copy or rotate " << path << "\n";
                    return 1;
                }
                ImageData words_data(false, variant_pix);
                NetworkIO inputs, outputs;
                float scale = 0.0f;
                bool ok = plain.RecognizeLine(words_data, wv.threshold, false, false, false, &scale, &inputs,
                                              &outputs);
                for (int mode = 0; mode < 2; ++mode) {
                    std::string prefix = c.id + "\t" + wv.name + "\t" + (mode == 0 ? "nodict" : "dict");
                    words_out << "WV\t" << prefix << '\t' << (ok ? 1 : 0) << '\t' << (ok ? outputs.Width() : 0) << '\n';
                    if (!ok || outputs.Width() == 0) {
                        continue;
                    }
                    for (const auto &choice : kChoiceModes) {
                        RunWords(mode == 0 ? plain : with_dict, words_data, wv.threshold, case_index, width, height,
                                 choice[0], choice[1], prefix + "\t" + N(choice[0]), words_out);
                        ++word_runs;
                    }
                }
            }
            pixDestroy(&original);
            ++total;
        }
    }
    words_out << "DONE\t" << total << '\t' << word_runs << '\n';
    out << "DONE\t" << total << '\t' << beams << '\n';
    std::cerr << total << " cases, " << beams << " beam searches\n";
    return out && words_out ? 0 : 1;
}
