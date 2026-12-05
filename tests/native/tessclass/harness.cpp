// Native differential reference for M2.10: the Tesseract class, its initialization (init_tesseract and
// init_tesseract_lang_data for OEM_LSTM_ONLY) and recognition pass 1 (recog_all_words, the LSTM branch of
// classify_word_pass1, LSTMRecognizeWord, SearchWords), run by the real upstream 5.5.5 TessBaseAPI.
//
// The harness links the real library sources of the DISABLED_LEGACY_ENGINE build (tools/reference/
// 310-tessclass-reference.sh compiles the files of cmake/SourceLists.cmake minus TESSERACT_SRC_LEGACY, the
// generic arch files only, with -DDISABLED_LEGACY_ENGINE -DFAST_FLOAT -DGRAPHICS_DISABLED -ffp-contract=off
// and -fno-access-control). No copies and no reimplementations: it calls TessBaseAPI::Init, SetPageSegMode,
// SetImage and Recognize, and reads the results from the page of the API (page_res_, private: -fno-access-control).
//
// For the line images of the recognize cases (fast and best models) the harness
//   1. makes a TessBaseAPI, Init(datapath, lang, OEM_LSTM_ONLY, vars: dotproduct=generic), SIMDDetect::Update();
//   2. dumps the parameters (PrintVariables) of every (quality, language) once, and the loaded languages;
//   3. SetPageSegMode(PSM_RAW_LINE), SetImage(pix of the case), Recognize(nullptr): the real SegmentPage and
//      recog_all_words path;
//   4. dumps every tesseract::WERD_RES of the page: the word, the best and the raw choice (ids, rating and certainty by bits,
//      permuter), the reject map, the flags, the space certainty and the boxes.
//
// Usage: tessclass-harness <tessdata-root> <cases.tsv> <image-dir> <output-file>
//
// Rows (tab separated; floats are IEEE 754 bit patterns in hex; "-" when empty):
//   HARNESS tessclass 1
//   INIT <quality> <lang> <rc> <number of sub languages> <loaded languages, comma separated> <lstm 0|1>
//   PV <quality> <lang> <name> <value>          one row per parameter, in the print order
//   PVEND <quality> <lang> <count>
//   RUN <case> <init rc> <recognize rc> <words>
//   ROW <case> <k> <x_height,ascenders,descenders,body_size,kern,space,lmargin,rmargin,words> <baseline spline>
//       the rows of the page (the first six numbers and the spline are what BaselineDetect and make_single_row,
//       M3.7-M3.10, gave the row: the managed test takes them as input because they decide how PAGE_RES makes the
//       words and how the sub-languages find the line box; the margins and the number of words come out)
//   WORD <case> <k> <fields>
//   DONE <cases>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <iostream>
#include <sstream>
#include <string>
#include <vector>

#include <allheaders.h>

#include <tesseract/baseapi.h>

#include "boxword.h"
#include "coutln.h"
#include "dict.h"
#include "lstmrecognizer.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "pageres.h"
#include "quadratc.h"
#include "quspline.h"
#include "params.h"
#include "ratngs.h"
#include "rejctmap.h"
#include "simddetect.h"
#include "stepblob.h"
#include "tesseractclass.h"
#include "werd.h"

using namespace tesseract;

static std::string N(long long v) {
    return std::to_string(v);
}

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

struct Fnv {
    std::uint64_t hash = 14695981039346656037ULL;
    void Byte(std::uint8_t b) {
        hash ^= b;
        hash *= 1099511628211ULL;
    }
    void U32(std::uint32_t v) {
        for (int i = 0; i < 4; ++i) {
            Byte(static_cast<std::uint8_t>(v >> (8 * i)));
        }
    }
    void I32(int v) {
        U32(static_cast<std::uint32_t>(v));
    }
};

static std::string Hash16(const Fnv &f) {
    char text[32];
    std::snprintf(text, sizeof(text), "%016llx", static_cast<unsigned long long>(f.hash));
    return text;
}

static std::string Bits64(double value) {
    std::uint64_t bits;
    std::memcpy(&bits, &value, sizeof(bits));
    char text[32];
    std::snprintf(text, sizeof(text), "%016llx", static_cast<unsigned long long>(bits));
    return text;
}

// The baseline spline of a row: <segments>/<xcoords>/<a:b:c of every segment> (a is a double, b and c are floats).
static std::string SplineText(const ROW *row) {
    const QSPLINE &bl = row->baseline;
    if (bl.segments == 0) {
        return "0/-/-";
    }
    std::string s = N(bl.segments) + "/";
    for (int i = 0; i <= bl.segments; ++i) {
        s += (i ? "," : "") + N(bl.xcoords[i]);
    }
    s += "/";
    for (int i = 0; i < bl.segments; ++i) {
        s += (i ? "," : "") + Bits64(bl.quadratics[i].a) + ":" + Bits(bl.quadratics[i].b) + ":" + Bits(bl.quadratics[i].c);
    }
    return s;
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

// One tesseract::WERD_RES of the page: the word, the choices, the reject map, the flags and the numbers.
static void DumpWord(std::ostream &out, const std::string &id, int k, tesseract::WERD_RES *r) {
    std::string s = "word=" + WordText(r->word);
    s += " text=" + (r->best_choice != nullptr ? Hex(r->best_choice->unichar_string()) : std::string("null"));
    s += " best=" + ChoiceText(r->best_choice);
    s += " raw=" + ChoiceText(r->raw_choice);
    s += " cooked=" + N(r->best_choices.length());
    s += " box=" + BoxWordText(r->box_word);
    s += " bs=" + IntList(r->best_state);
    s += " rej=" + RejmapText(r->reject_map);
    s += " fl=" + N(r->tess_failed) + N(r->tess_accepted) + N(r->tess_would_adapt) + N(r->done) +
         N(r->small_caps) + N(r->underlined) + N(r->odd_size) + N(r->budget_skipped) + N(r->guessed_x_ht) +
         N(r->guessed_caps_ht) + N(r->combination) + N(r->part_of_combo) + N(r->reject_spaces);
    s += " cr=" + N(r->unlv_crunch_mode) + " lead=" + N(r->leading_space ? 1 : 0) + " end=" + N(r->end);
    // x_height, caps_height, baseline_shift and bln_boxes depend on the baselines of the row (BaselineDetect,
    // M3.10) and are not dumped.
    s += " h=" + Bits(r->space_certainty);
    s += " lang=" + (r->tesseract != nullptr ? Hex(r->tesseract->lang) : std::string("null"));
    out << "WORD\t" << id << '\t' << k << '\t' << s << '\n';
}

// glibc dispatches expf to a -mfma -mavx2 build on CPUs with FMA and AVX2 and to a plain SSE2 build otherwise;
// they disagree on two floats (tests/native/functions/harness.cpp), the reference needs the FMA one.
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

struct Case {
    std::string id, quality, lang, image;
};

// The parameters of the API after Init: "name<TAB>value<TAB>info" lines of PrintVariables.
static std::string ParamsText(const TessBaseAPI &api) {
    FILE *fp = std::tmpfile();
    if (fp == nullptr) {
        return std::string();
    }
    api.PrintVariables(fp);
    std::fflush(fp);
    std::rewind(fp);
    std::string text;
    char buffer[4096];
    size_t n;
    while ((n = std::fread(buffer, 1, sizeof(buffer), fp)) > 0) {
        text.append(buffer, n);
    }
    std::fclose(fp);
    return text;
}

int main(int argc, char **argv) {
    if (argc != 5) {
        std::cerr << "Usage: tessclass-harness tessdata-root cases.tsv image-dir output-file\n";
        return 2;
    }
    const char *problem = ExpfReferenceProblem();
    if (problem != nullptr) {
        std::cerr << "FAIL: " << problem << "\n";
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
    out << "HARNESS\ttessclass\t1\n";
    std::vector<std::string> dumped;
    int done = 0;
    for (const Case &c : cases) {
        std::string datapath = std::string(argv[1]) + "/tessdata_" + c.quality;
        std::vector<std::string> vars = {"dotproduct"};
        std::vector<std::string> vals = {"generic"};
        TessBaseAPI api;
        int init_rc = api.Init(datapath.c_str(), c.lang.c_str(), OEM_LSTM_ONLY, nullptr, 0, &vars, &vals, false);
        // SIMD settings might be overridden by config variable (tesseract.cpp does this after Init).
        SIMDDetect::Update();
        std::string key = c.quality + "\t" + c.lang;
        if (std::find(dumped.begin(), dumped.end(), key) == dumped.end()) {
            dumped.push_back(key);
            std::vector<std::string> langs;
            api.GetLoadedLanguagesAsVector(&langs);
            std::string names;
            for (size_t i = 0; i < langs.size(); ++i) {
                names += (i ? "," : "") + langs[i];
            }
            int subs = api.tesseract_ != nullptr ? api.tesseract_->num_sub_langs() : -1;
            out << "INIT\t" << key << '\t' << init_rc << '\t' << subs << '\t' << (names.empty() ? "-" : names)
                << '\t' << (api.tesseract_ != nullptr && api.tesseract_->lstm_recognizer_ != nullptr ? 1 : 0) << '\n';
            std::istringstream lines(ParamsText(api));
            std::string param_line;
            int count = 0;
            while (std::getline(lines, param_line)) {
                size_t tab1 = param_line.find('\t');
                size_t tab2 = tab1 == std::string::npos ? tab1 : param_line.find('\t', tab1 + 1);
                std::string name = param_line.substr(0, tab1);
                std::string value =
                    tab1 == std::string::npos ? std::string() : param_line.substr(tab1 + 1, tab2 - tab1 - 1);
                out << "PV\t" << key << '\t' << name << '\t' << Hex(value) << '\n';
                ++count;
            }
            out << "PVEND\t" << key << '\t' << count << '\n';
        }
        if (init_rc != 0) {
            out << "RUN\t" << c.id << '\t' << init_rc << "\t-1\t0\n";
            ++done;
            continue;
        }
        api.SetPageSegMode(PSM_RAW_LINE);
        std::string path = std::string(argv[3]) + "/" + c.image;
        Pix *pix = pixRead(path.c_str());
        if (pix == nullptr) {
            std::cerr << "FAIL: cannot read " << path << "\n";
            return 1;
        }
        api.SetImage(pix);
        int rec_rc = api.Recognize(nullptr);
        std::vector<std::string> word_lines;
        int words = 0;
        if (api.page_res_ != nullptr) {
            PAGE_RES_IT it(api.page_res_);
            for (it.restart_page(); it.word() != nullptr; it.forward()) {
                std::ostringstream w;
                DumpWord(w, c.id, words, it.word());
                word_lines.push_back(w.str());
                ++words;
            }
        }
        // The rows of the page: the numbers that BaselineDetect and make_single_row (M3.10, M3.7) give the
        // row, which the managed test takes as input (they decide how PAGE_RES makes the words), and the margins
        // and the number of words that come out.
        std::vector<std::string> row_lines;
        if (api.page_res_ != nullptr) {
            BLOCK_RES_IT block_it(&api.page_res_->block_res_list);
            int row_index = 0;
            for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward()) {
                ROW_RES_IT row_it(&block_it.data()->row_res_list);
                for (row_it.mark_cycle_pt(); !row_it.cycled_list(); row_it.forward()) {
                    ROW *row = row_it.data()->row;
                    std::ostringstream r;
                    r << "ROW\t" << c.id << '\t' << row_index++ << '\t' << Bits(row->x_height()) << ','
                      << Bits(row->ascenders()) << ',' << Bits(row->descenders()) << ',' << Bits(row->body_size())
                      << ',' << row->kern() << ',' << row->space() << ',' << row->lmargin() << ',' << row->rmargin()
                      << ',' << row->word_list()->length() << '\t' << SplineText(row) << '\n';
                    row_lines.push_back(r.str());
                }
            }
        }
        out << "RUN\t" << c.id << '\t' << init_rc << '\t' << rec_rc << '\t' << words << '\n';
        for (const std::string &r : row_lines) {
            out << r;
        }
        for (const std::string &w : word_lines) {
            out << w;
        }
        pixDestroy(&pix);
        api.End();
        ++done;
    }
    out << "DONE\t" << done << '\n';
    return 0;
}
