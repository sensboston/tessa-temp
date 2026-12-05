// Native differential reference for M2.11: the result iterators (PageIterator, LTRResultIterator, ResultIterator,
// ChoiceIterator, MutableIterator) of the real upstream 5.5.5 library on the recognition results of PSM 13 line
// images.
//
// The harness links the real library sources of the DISABLED_LEGACY_ENGINE build exactly as the harness of the
// tessclass reference does (tools/reference/330-iterators-reference.sh compiles the files of
// cmake/SourceLists.cmake minus TESSERACT_SRC_LEGACY, the generic arch files only, with -DDISABLED_LEGACY_ENGINE
// -DFAST_FLOAT -DGRAPHICS_DISABLED -ffp-contract=off and -fno-access-control). No copies and no
// reimplementations: it runs the real TessBaseAPI (Init with OEM_LSTM_ONLY and dotproduct=generic, PSM 13,
// SetImage, Recognize) and then walks the real iterators of the page.
//
// For every case of cases.tsv (the line images of the recognize reference and the sub-language cases) the harness
// makes a run with lstm_choice_mode 0 (the default) and, for the first two cases of every (quality, language),
// runs with lstm_choice_mode 1 and 2. After the recognition it
//   1. dumps the rows of the page (the numbers that the page layout gave the row: the managed test takes them as
//      input for the layout stages that are not ported yet, as in the tessclass reference) and the numbers of
//      the API (scale, scaled_yres, the rectangle, the size of the binary image);
//   2. walks api.GetIterator() (ResultIterator::StartOfParagraph(LTRResultIterator(...))) from Begin at every level
//      (block, paragraph, text line, word, symbol) with Next(level) and dumps at every position what the iterators
//      return: Empty, IsAtBeginningOf (reading order and PageIterator), IsAtFinalElement, Cmp, the bounding boxes
//      (BoundingBox, with padding, BoundingBoxInternal), the baselines, the text of the ResultIterator and of an
//      LTRResultIterator copy, the confidences, the word attributes, the directions, the symbol attributes, the
//      block type and polygon, the row attributes, the orientation, the paragraph information, the raw LSTM
//      choices (hashed), the alternatives of ChoiceIterator, RestartRow, RestartParagraph and the images;
//   3. dumps the page text with other separators, the bounding boxes with the dots of the words included and the
//      same walk with other scale and rectangle arguments.
//
// Usage: iterators-harness <tessdata-root> <cases.tsv> <image-dir> <output-file>
//
// Rows (tab separated; floats are IEEE 754 bit patterns in hex; "-" when empty, "null" for a null pointer):
//   HARNESS iterators 1
//   RUN <run> <init rc> <recognize rc> <words>            run = <case>/m<lstm_choice_mode>
//   ROW <run> <k> <numbers> <baseline spline>
//   API <run> <scale> <scaled_yres> <rect_left> <rect_top> <rect_width> <rect_height> <binary width> <binary height>
//   POS <run> <walk level> <i> <fields>
//   SEP <run> <fields>
//   DOTS <run> <i> <fields>
//   SCALE <run> <config> <i> <fields>
//   DONE <runs>
#include <algorithm>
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

#include <tesseract/baseapi.h>
#include <tesseract/ltrresultiterator.h>
#include <tesseract/pageiterator.h>
#include <tesseract/resultiterator.h>

#include "boxword.h"
#include "coutln.h"
#include "dict.h"
#include "lstmrecognizer.h"
#include "mutableiterator.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "pageres.h"
#include "quadratc.h"
#include "quspline.h"
#include "params.h"
#include "ratngs.h"
#include "simddetect.h"
#include "stepblob.h"
#include "tesseractclass.h"
#include "thresholder.h"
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

static std::string Bits64(double value) {
    std::uint64_t bits;
    std::memcpy(&bits, &value, sizeof(bits));
    char text[32];
    std::snprintf(text, sizeof(text), "%016llx", static_cast<unsigned long long>(bits));
    return text;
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
    void F32(float v) {
        std::uint32_t bits;
        std::memcpy(&bits, &v, sizeof(bits));
        U32(bits);
    }
    void Str(const char *s) {
        for (; *s != 0; ++s) {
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

static std::string Spline(const ROW *row) {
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

static const PageIteratorLevel kLevels[5] = {RIL_BLOCK, RIL_PARA, RIL_TEXTLINE, RIL_WORD, RIL_SYMBOL};

// The UTF-8 text of an iterator (from GetUTF8Text, the buffer is freed): "null" for a null pointer, the hex of the
// bytes ("-" for an empty text) when full is set, else the length and a hash of the bytes.
static std::string TextField(char *text, bool full) {
    if (text == nullptr) {
        return "null";
    }
    std::string s(text);
    delete[] text;
    if (full) {
        return Hex(s);
    }
    Fnv f;
    for (unsigned char c : s) {
        f.Byte(c);
    }
    return "h" + N(static_cast<long long>(s.size())) + ":" + Hash16(f);
}

static std::string Box4(bool ok, int l, int t, int r, int b) {
    return ok ? N(l) + "," + N(t) + "," + N(r) + "," + N(b) : "-";
}

static std::string PixText(Pix *pix) {
    if (pix == nullptr) {
        return "null";
    }
    int w = pixGetWidth(pix);
    int h = pixGetHeight(pix);
    int d = pixGetDepth(pix);
    Fnv f;
    for (int y = 0; y < h; ++y) {
        for (int x = 0; x < w; ++x) {
            l_uint32 v = 0;
            pixGetPixel(pix, x, y, &v);
            f.U32(v);
        }
    }
    return N(w) + "x" + N(h) + "x" + N(d) + ":" + Hash16(f);
}

static void HashChoices(Fnv &f, const std::vector<std::pair<const char *, float>> &choices) {
    f.I32(static_cast<int>(choices.size()));
    for (const auto &p : choices) {
        f.Str(p.first);
        f.F32(p.second);
    }
}

static std::string ChoicesHash(const std::vector<std::vector<std::pair<const char *, float>>> *v) {
    if (v == nullptr) {
        return "null";
    }
    Fnv f;
    f.I32(static_cast<int>(v->size()));
    for (const auto &inner : *v) {
        HashChoices(f, inner);
    }
    return N(static_cast<long long>(v->size())) + ":" + Hash16(f);
}

static std::string TimestepsHash(const std::vector<std::vector<std::vector<std::pair<const char *, float>>>> *v) {
    if (v == nullptr) {
        return "null";
    }
    Fnv f;
    f.I32(static_cast<int>(v->size()));
    for (const auto &middle : *v) {
        f.I32(static_cast<int>(middle.size()));
        for (const auto &inner : middle) {
            HashChoices(f, inner);
        }
    }
    return N(static_cast<long long>(v->size())) + ":" + Hash16(f);
}

// The boxes of an iterator at all levels: BoundingBox with the given padding (BoundingBoxInternal when
// internal is set).
static std::string BoxesField(const PageIterator &it, int padding, bool internal) {
    std::string s;
    for (int k = 0; k < 5; ++k) {
        int l = 0, t = 0, r = 0, b = 0;
        bool ok = internal ? it.BoundingBoxInternal(kLevels[k], &l, &t, &r, &b)
                           : it.BoundingBox(kLevels[k], padding, &l, &t, &r, &b);
        s += (k ? ";" : "") + Box4(ok, l, t, r, b);
    }
    return s;
}

static std::string BaselinesField(const PageIterator &it) {
    std::string s;
    for (int k = 0; k < 5; ++k) {
        int x1 = 0, y1 = 0, x2 = 0, y2 = 0;
        bool ok = it.Baseline(kLevels[k], &x1, &y1, &x2, &y2);
        s += (k ? ";" : "") + Box4(ok, x1, y1, x2, y2);
    }
    return s;
}

static std::string AttributesField(const LTRResultIterator &it) {
    bool b = false, i = false, u = false, m = false, se = false, sc = false;
    int pointsize = -7, font_id = -7;
    const char *name = it.WordFontAttributes(&b, &i, &u, &m, &se, &sc, &pointsize, &font_id);
    return N(b) + N(i) + N(u) + N(m) + N(se) + N(sc) + "," + N(pointsize) + "," + N(font_id) + "," +
           (name != nullptr ? Hex(name) : std::string("null"));
}

static std::string PolygonField(const PageIterator &it) {
    Pta *pta = it.BlockPolygon();
    if (pta == nullptr) {
        return "null";
    }
    std::string s = N(ptaGetCount(pta));
    for (int i = 0; i < ptaGetCount(pta); ++i) {
        l_float32 x = 0, y = 0;
        ptaGetPt(pta, i, &x, &y);
        s += ";" + Bits(x) + "," + Bits(y);
    }
    ptaDestroy(&pta);
    return s;
}

// GetBinaryImage and GetImage (with the binary image of the page as the original image) at the given level.
static std::string ImageField(const PageIterator &it, PageIteratorLevel level, Pix *original) {
    std::string s;
    Pix *binary = it.GetBinaryImage(level);
    s += PixText(binary);
    pixDestroy(&binary);
    int left = -7, top = -7;
    Pix *grey = it.GetImage(level, 3, original, &left, &top);
    // The position is only set when there is an object at this level.
    s += grey == nullptr ? std::string("/null") : "/" + N(left) + "," + N(top) + "," + PixText(grey);
    pixDestroy(&grey);
    return s;
}

// One position of an iterator walk. walk is the level of the walk, images selects the image fields.
static std::string DumpPosition(const ResultIterator &it, PageIteratorLevel walk, bool images, Pix *original) {
    std::string s;
    s += "\tpos=" + N(it.word_length_) + "," + N(it.blob_index_) + "," + N(it.cblob_it_ != nullptr ? 1 : 0);
    s += "\temp=";
    for (int k = 0; k < 5; ++k) {
        s += it.Empty(kLevels[k]) ? '1' : '0';
    }
    s += "\tbeg=";
    for (int k = 0; k < 5; ++k) {
        s += it.IsAtBeginningOf(kLevels[k]) ? '1' : '0';
    }
    s += "\tpbeg=";
    for (int k = 0; k < 5; ++k) {
        s += it.PageIterator::IsAtBeginningOf(kLevels[k]) ? '1' : '0';
    }
    s += "\tfin=";
    for (int k = 0; k < 5; ++k) {
        for (int e = k; e < 5; ++e) {
            s += it.IsAtFinalElement(kLevels[k], kLevels[e]) ? '1' : '0';
        }
    }
    PageIterator begin(it);
    begin.Begin();
    s += "\tcmp=" + N(it.Cmp(begin)) + N(begin.Cmp(it));
    s += "\tfwf=" + N(it.IsWithinFirstTextlineOfParagraph() ? 1 : 0);
    s += "\tbb=" + BoxesField(it, 0, false);
    s += "\tbp=" + BoxesField(it, 7, false);
    s += "\tbi=" + BoxesField(it, 0, true);
    s += "\tbl=" + BaselinesField(it);
    LTRResultIterator ltr(it);
    s += "\ttxt=";
    for (int k = 0; k < 5; ++k) {
        s += (k ? ";" : "") + TextField(it.GetUTF8Text(kLevels[k]), kLevels[k] == walk || k >= 3);
    }
    s += "\tltxt=";
    for (int k = 0; k < 5; ++k) {
        s += (k ? ";" : "") + TextField(ltr.GetUTF8Text(kLevels[k]), kLevels[k] == walk || k >= 3);
    }
    s += "\tcf=";
    for (int k = 0; k < 5; ++k) {
        s += (k ? ";" : "") + Bits(it.Confidence(kLevels[k]));
    }
    s += "\twa=" + AttributesField(it);
    const char *lang = it.WordRecognitionLanguage();
    s += "\tlang=" + (lang != nullptr ? Hex(lang) : std::string("null"));
    s += "\tdir=" + N(it.WordDirection());
    s += "\twd=" + N(it.WordIsFromDictionary()) + N(it.WordIsNumeric()) + N(it.HasBlamerInfo()) +
         N(it.HasTruthString());
    s += "\tblank=" + N(it.BlanksBeforeWord()) + "," + N(ltr.BlanksBeforeWord());
    char *normed = it.WordNormedUTF8Text();
    s += "\tnrm=" + TextField(normed, true);
    s += "\tsym=" + N(it.SymbolIsSuperscript()) + N(it.SymbolIsSubscript()) + N(it.SymbolIsDropcap());
    s += "\tltr=" + N(it.ParagraphIsLtr());
    if (!it.Empty(RIL_WORD)) {
        float row_height = 0, descenders = 0, ascenders = 0;
        it.RowAttributes(&row_height, &descenders, &ascenders);
        s += "\tra=" + Bits(row_height) + "," + Bits(descenders) + "," + Bits(ascenders);
    } else {
        s += "\tra=-";
    }
    tesseract::Orientation orientation;
    tesseract::WritingDirection direction;
    tesseract::TextlineOrder order;
    float deskew = 0;
    it.Orientation(&orientation, &direction, &order, &deskew);
    s += "\tor=" + N(orientation) + "," + N(direction) + "," + N(order) + "," + Bits(deskew);
    tesseract::ParagraphJustification just;
    bool list_item = false, crown = false;
    int indent = 0;
    it.ParagraphInfo(&just, &list_item, &crown, &indent);
    s += "\tpi=" + N(just) + "," + N(list_item) + "," + N(crown) + "," + N(indent);
    bool has_para = it.it_->row() != nullptr && it.it_->row()->row != nullptr &&
                    it.it_->row()->row->para() != nullptr;
    bool has_model = has_para && it.it_->row()->row->para()->model != nullptr;
    s += "\tpm=" + N(has_para ? 1 : 0) + N(has_model ? 1 : 0);
    s += "\tbt=" + N(it.BlockType()) + "\tpoly=" + PolygonField(it);
    s += "\tlsc=" + ChoicesHash(it.GetBestLSTMSymbolChoices()) + "\trts=" + TimestepsHash(it.GetRawLSTMTimesteps());
    // The alternatives of the current symbol.
    if (!it.Empty(RIL_SYMBOL)) {
        ChoiceIterator ci(it);
        std::string alternatives;
        int guard = 0;
        do {
            const char *t = ci.GetUTF8Text();
            alternatives += ";" + (t != nullptr ? Hex(t) : std::string("null")) + ":" + Bits(ci.Confidence());
        } while (ci.Next() && ++guard < 1000);
        s += "\tch=" + alternatives.substr(1);
        auto *steps = ci.Timesteps();
        s += "\tts=" + ChoicesHash(steps);
    } else {
        s += "\tch=-\tts=-";
    }
    // RestartRow and RestartParagraph on copies.
    ResultIterator row_start(it);
    row_start.RestartRow();
    s += "\trr=" + TextField(row_start.GetUTF8Text(RIL_WORD), true) + "," + N(row_start.IsAtBeginningOf(RIL_TEXTLINE));
    ResultIterator para_start(it);
    para_start.RestartParagraph();
    s += "\trp=" + TextField(para_start.GetUTF8Text(RIL_WORD), true) + "," + N(para_start.IsAtBeginningOf(RIL_PARA));
    if (images) {
        s += "\timg=";
        for (int k = 0; k < 5; ++k) {
            s += (k ? ";" : "") + ImageField(it, kLevels[k], original);
        }
    }
    return s;
}

// The fields of the walk with other scale and rectangle arguments.
static std::string DumpScaled(const ResultIterator &it) {
    std::string s;
    s += "\tbb=" + BoxesField(it, 0, false);
    s += "\tbp=" + BoxesField(it, 5, false);
    s += "\tbl=" + BaselinesField(it);
    s += "\twa=" + AttributesField(it);
    s += "\tpoly=" + PolygonField(it);
    return s;
}

static std::string DumpPlain(const PageIterator &it) {
    std::string s;
    s += "\tbb=" + BoxesField(it, 0, false);
    return s;
}

struct Case {
    std::string id, quality, lang, image;
};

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

// Walks the iterator at the given level from Begin, dumping every position.
static void Walk(std::ostream &out, const std::string &run, ResultIterator *it, PageIteratorLevel level,
                 bool images, Pix *original) {
    it->Begin();
    int i = 0;
    do {
        out << "POS\t" << run << '\t' << static_cast<int>(level) << '\t' << i++
            << DumpPosition(*it, level, images && (level == RIL_BLOCK || level == RIL_WORD), original) << '\n';
    } while (it->Next(level) && i < 5000);
}

int main(int argc, char **argv) {
    if (argc != 5) {
        std::cerr << "Usage: iterators-harness tessdata-root cases.tsv image-dir output-file\n";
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
    out << "HARNESS\titerators\t1\n";
    std::map<std::string, int> per_model; // (quality, lang) -> number of cases seen
    int done = 0;
    for (const Case &c : cases) {
        int seen = per_model[c.quality + "\t" + c.lang]++;
        // lstm_choice_mode 1 and 2 for the first two cases of every model.
        int modes = seen < 2 ? 3 : 1;
        for (int mode = 0; mode < modes; ++mode) {
            std::string run = c.id + "/m" + N(mode);
            std::string datapath = std::string(argv[1]) + "/tessdata_" + c.quality;
            std::vector<std::string> vars = {"dotproduct"};
            std::vector<std::string> vals = {"generic"};
            if (mode > 0) {
                vars.push_back("lstm_choice_mode");
                vals.push_back(N(mode));
            }
            TessBaseAPI api;
            int init_rc = api.Init(datapath.c_str(), c.lang.c_str(), OEM_LSTM_ONLY, nullptr, 0, &vars, &vals, false);
            // SIMD settings might be overridden by config variable (tesseract.cpp does this after Init).
            SIMDDetect::Update();
            if (init_rc != 0) {
                out << "RUN\t" << run << '\t' << init_rc << "\t-1\t0\n";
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
            int words = 0;
            if (api.page_res_ != nullptr) {
                PAGE_RES_IT wit(api.page_res_);
                for (wit.restart_page(); wit.word() != nullptr; wit.forward()) {
                    ++words;
                }
            }
            out << "RUN\t" << run << '\t' << init_rc << '\t' << rec_rc << '\t' << words << '\n';
            if (api.page_res_ != nullptr) {
                BLOCK_RES_IT block_it(&api.page_res_->block_res_list);
                int row_index = 0;
                for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward()) {
                    ROW_RES_IT row_it(&block_it.data()->row_res_list);
                    for (row_it.mark_cycle_pt(); !row_it.cycled_list(); row_it.forward()) {
                        ROW *row = row_it.data()->row;
                        out << "ROW\t" << run << '\t' << row_index++ << '\t' << Bits(row->x_height()) << ','
                            << Bits(row->ascenders()) << ',' << Bits(row->descenders()) << ',' << Bits(row->body_size())
                            << ',' << row->kern() << ',' << row->space() << ',' << row->lmargin() << ','
                            << row->rmargin() << ',' << row->word_list()->length() << '\t' << Spline(row) << '\n';
                    }
                }
            }
            std::unique_ptr<ResultIterator> it(api.GetIterator());
            if (it != nullptr) {
                Tesseract *tess = api.tesseract_;
                int bin_w = pixGetWidth(tess->pix_binary());
                int bin_h = pixGetHeight(tess->pix_binary());
                out << "API\t" << run << '\t' << api.thresholder_->GetScaleFactor() << '\t'
                    << api.thresholder_->GetScaledYResolution() << '\t' << api.rect_left_ << '\t' << api.rect_top_
                    << '\t' << api.rect_width_ << '\t' << api.rect_height_ << '\t' << bin_w << '\t' << bin_h << '\n';
                Pix *original = tess->pix_binary();
                for (PageIteratorLevel level : kLevels) {
                    Walk(out, run, it.get(), level, true, original);
                }
                // The page text with other separators.
                it->Begin();
                it->SetLineSeparator("|");
                it->SetParagraphSeparator("#");
                out << "SEP\t" << run;
                for (int k = 0; k < 4; ++k) {
                    out << '\t' << TextField(it->GetUTF8Text(kLevels[k]), true);
                }
                LTRResultIterator ltr_sep(*it);
                for (int k = 0; k < 4; ++k) {
                    out << '\t' << TextField(ltr_sep.GetUTF8Text(kLevels[k]), true);
                }
                out << '\n';
                it->SetLineSeparator("\n");
                it->SetParagraphSeparator("\n");
                // The boxes with the dots of the words included.
                it->Begin();
                it->SetBoundingBoxComponents(true, true);
                int i = 0;
                do {
                    out << "DOTS\t" << run << '\t' << i++ << DumpPlain(*it) << '\n';
                } while (it->Next(RIL_WORD));
                it->SetBoundingBoxComponents(false, false);
                // Other arguments of the iterator: another scale, resolution and rectangle.
                struct Config {
                    int scale, yres, left, top, width, height;
                };
                const Config configs[2] = {{2, 600, 13, 9, bin_w, bin_h},
                                           {3, 0, 5, 7, bin_w / 4, bin_h / 2}};
                for (int cfg = 0; cfg < 2; ++cfg) {
                    std::unique_ptr<ResultIterator> scaled(ResultIterator::StartOfParagraph(
                        LTRResultIterator(api.page_res_, tess, configs[cfg].scale, configs[cfg].yres,
                                          configs[cfg].left, configs[cfg].top, configs[cfg].width,
                                          configs[cfg].height)));
                    int j = 0;
                    do {
                        out << "SCALE\t" << run << '\t' << cfg << '\t' << j++ << DumpScaled(*scaled) << '\n';
                    } while (scaled->Next(RIL_WORD));
                }
                // The MutableIterator gives the PAGE_RES_IT.
                MutableIterator mutable_it(api.page_res_, tess, 1, 300, 0, 0, bin_w, bin_h);
                out << "MUT\t" << run << '\t' << (mutable_it.PageResIt()->word() != nullptr ? 1 : 0) << '\t'
                    << TextField(mutable_it.GetUTF8Text(RIL_BLOCK), true) << '\n';
            }
            pixDestroy(&pix);
            api.End();
            ++done;
        }
    }
    out << "DONE\t" << done << '\n';
    return 0;
}
