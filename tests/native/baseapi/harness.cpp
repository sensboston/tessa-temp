// Native differential reference for M2.12: the TessBaseAPI subset (Init, SetVariable and the Get*Variable family,
// SetPageSegMode, SetImage, SetSourceResolution, SetRectangle, GetThresholdedImage, Recognize, GetUTF8Text, GetTSVText,
// MeanTextConf, AllWordConfidences, Clear, End, IsValidWord) and the text and TSV renderers of the real upstream 5.5.5
// library.
//
// The harness links the real library sources of the DISABLED_LEGACY_ENGINE build exactly as the harness of the
// iterators reference does (tools/reference/340-baseapi-reference.sh compiles the files of cmake/SourceLists.cmake minus
// TESSERACT_SRC_LEGACY, the generic arch files only, with -DDISABLED_LEGACY_ENGINE -DFAST_FLOAT -DGRAPHICS_DISABLED
// -ffp-contract=off and -fno-access-control). No copies and no reimplementations: it runs the real TessBaseAPI and the
// real renderers (the renderers write files that the harness reads back).
//
// For every case of cases.tsv (the line images of the tessclass reference, the sub-language cases and the edge cases)
// the harness makes one TessBaseAPI, Init (OEM_LSTM_ONLY, dotproduct=generic, and the Devanagari split strategies set to
// NO_SPLIT: the splitter is M3.14 and is not ported) and runs the variants below on it: main for every case, the others
// for the first two cases of every (quality, language) only (each needs a recognition). Every variant sets what it
// needs and dumps what the API returns (see Dump).
//
//   main      PSM 13, SetImage(Pix), Recognize, then the getters; also the renderers (text and TSV chained, two images)
//   lazy      SetImage; GetTSVText first (it recognizes), then the other getters
//   lazy2     SetImage; MeanTextConf first
//   rect      SetImage; SetRectangle(w/4, 0, w/2, h); Recognize
//   rect_out  SetRectangle outside of the image: Recognize fails (-1), the getters return null / 0
//   raw       SetImage(8 bit grey bytes, width, height, 1, width): the image has no resolution
//   dpi       SetImage; SetSourceResolution(150); Recognize
//   wl        SetImage; SetVariable(tessedit_char_whitelist, 0123456789); Recognize
//   psm7      PSM 7 (single line, the layout of upstream, not the raw line one); Recognize
//   clear     Recognize, then Clear(): no results, no image
//   reinit    Init again with the same arguments (keeps the engine); SetImage; Recognize
//   end       End(); the getters; Init; SetPageSegMode(13), SetImage, Recognize
//
// Usage: baseapi-harness <tessdata-root> <cases.tsv> <image-dir> <output-file>
//
// Rows (tab separated; floats are IEEE 754 bit patterns in hex; texts are hex of the bytes, "-" when empty, "null" for a
// null pointer):
//   HARNESS baseapi 1
//   VERSION <version>
//   RUN <run> <init rc> <recognize rc> <words>          run = <case>/<variant>
//   ROW <run> <k> <numbers> <baseline spline>
//   GET <run> <what> <value>                            what: psm, utf8, tsv0, tsv2, mean, confs, thr, scale, ...
//   REND <run> <ok> <imagenum> <txt> <tsv>
//   VAR <case> <name> <fields>
//   WORD <case> <word hex> <rc>
//   SETVAR <case> <name> <rc>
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
#include <tesseract/renderer.h>
#include <tesseract/resultiterator.h>

#include "mutableiterator.h"
#include "ocrblock.h"
#include "ocrrow.h"
#include "pageres.h"
#include "params.h"
#include "quadratc.h"
#include "quspline.h"
#include "simddetect.h"
#include "tesseractclass.h"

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
};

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
    char text[32];
    std::snprintf(text, sizeof(text), "%016llx", static_cast<unsigned long long>(f.hash));
    return N(w) + "x" + N(h) + "x" + N(d) + ":" + text;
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

// The text of a returned buffer (freed): "null" for a null pointer, else the hex of the bytes.
static std::string TextField(char *text) {
    if (text == nullptr) {
        return "null";
    }
    std::string s(text);
    delete[] text;
    return Hex(s);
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

static std::string ReadFile(const std::string &path) {
    std::ifstream in(path, std::ios::binary);
    if (!in) {
        return std::string();
    }
    std::stringstream buffer;
    buffer << in.rdbuf();
    return buffer.str();
}

static void DumpRows(std::ostream &out, const std::string &run, TessBaseAPI &api);

// The recognition result of the run, and the numbers of the rows of the page (the managed test takes them as input for the
// layout stages that are not ported yet, as in the tessclass and iterators references).
static void DumpRun(std::ostream &out, const std::string &run, TessBaseAPI &api, int init_rc, int rec_rc) {
    int words = 0;
    if (api.page_res_ != nullptr) {
        PAGE_RES_IT wit(api.page_res_);
        for (wit.restart_page(); wit.word() != nullptr; wit.forward()) {
            ++words;
        }
    }
    out << "RUN\t" << run << '\t' << init_rc << '\t' << rec_rc << '\t' << words << '\n';
    DumpRows(out, run, api);
}

// The rows of the page.
static void DumpRows(std::ostream &out, const std::string &run, TessBaseAPI &api) {
    if (api.page_res_ != nullptr) {
        BLOCK_RES_IT block_it(&api.page_res_->block_res_list);
        int row_index = 0;
        for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward()) {
            ROW_RES_IT row_it(&block_it.data()->row_res_list);
            for (row_it.mark_cycle_pt(); !row_it.cycled_list(); row_it.forward()) {
                ROW *row = row_it.data()->row;
                out << "ROW\t" << run << '\t' << row_index++ << '\t' << Bits(row->x_height()) << ','
                    << Bits(row->ascenders()) << ',' << Bits(row->descenders()) << ',' << Bits(row->body_size())
                    << ',' << row->kern() << ',' << row->space() << ',' << row->lmargin() << ',' << row->rmargin()
                    << ',' << row->word_list()->length() << '\t' << Spline(row) << '\n';
            }
        }
    }
}

// What the getters return. Every call goes through the real API (the implicit Recognize of the first call is part of
// the test); the order of the calls is given by tsv_first / mean_first.
static void Dump(std::ostream &out, const std::string &run, TessBaseAPI &api, bool tsv_first, bool mean_first,
                 bool thresholded = true) {
    std::string utf8, tsv0, tsv2, confs_text, mean_text;
    std::string confs_field;
    auto confs = [&]() {
        int *conf = api.AllWordConfidences();
        if (conf == nullptr) {
            confs_field = "null";
            return;
        }
        std::string s;
        for (int *p = conf; *p >= 0; ++p) {
            s += (p == conf ? "" : ",") + N(*p);
        }
        delete[] conf;
        confs_field = s.empty() ? "-" : s;
    };
    int mean = 0;
    if (tsv_first) {
        tsv0 = TextField(api.GetTSVText(0));
    }
    if (mean_first) {
        mean = api.MeanTextConf();
    }
    utf8 = TextField(api.GetUTF8Text());
    if (!tsv_first) {
        tsv0 = TextField(api.GetTSVText(0));
    }
    tsv2 = TextField(api.GetTSVText(2));
    if (!mean_first) {
        mean = api.MeanTextConf();
    }
    confs();
    out << "GET\t" << run << "\tutf8\t" << utf8 << '\n';
    out << "GET\t" << run << "\ttsv0\t" << tsv0 << '\n';
    out << "GET\t" << run << "\ttsv2\t" << tsv2 << '\n';
    out << "GET\t" << run << "\tmean\t" << mean << '\n';
    out << "GET\t" << run << "\tconfs\t" << confs_field << '\n';
    out << "GET\t" << run << "\tpsm\t" << static_cast<int>(api.GetPageSegMode()) << '\n';
    out << "GET\t" << run << "\tscale\t" << api.GetThresholdedImageScaleFactor() << '\n';
    if (thresholded) {
        // Not after Clear(): upstream then thresholds the cleared image and crashes.
        Pix *thr = api.GetThresholdedImage();
        out << "GET\t" << run << "\tthr\t" << PixText(thr) << '\n';
        pixDestroy(&thr);
    }
    std::unique_ptr<ResultIterator> it(api.GetIterator());
    out << "GET\t" << run << "\titer\t" << (it != nullptr ? 1 : 0) << '\n';
    std::unique_ptr<MutableIterator> mit(api.GetMutableIterator());
    out << "GET\t" << run << "\tmiter\t" << (mit != nullptr ? 1 : 0) << '\n';
}

static void DumpRenderers(std::ostream &out, const std::string &run, TessBaseAPI &api, const std::string &base) {
    std::string base_txt = base + ".render1";
    std::string base_tsv = base + ".render2";
    bool ok = true;
    int imagenum = -2;
    {
        std::unique_ptr<TessTextRenderer> text(new TessTextRenderer(base_txt.c_str()));
        text->insert(new TessTsvRenderer(base_tsv.c_str()));
        ok = text->BeginDocument("title") && ok;
        ok = text->AddImage(&api) && ok;
        ok = text->AddImage(&api) && ok;
        imagenum = text->imagenum();
        ok = text->EndDocument() && ok;
        ok = text->happy() && ok;
    }
    out << "REND\t" << run << '\t' << (ok ? 1 : 0) << '\t' << imagenum << '\t' << Hex(ReadFile(base_txt + ".txt"))
        << '\t' << Hex(ReadFile(base_tsv + ".tsv")) << '\n';
    std::remove((base_txt + ".txt").c_str());
    std::remove((base_tsv + ".tsv").c_str());
}

// The 8 bit grey bytes of a Pix, one row after the other.
static std::vector<unsigned char> GreyBytes(Pix *pix, int *w, int *h) {
    Pix *grey = pixConvertTo8(pix, 0);
    *w = pixGetWidth(grey);
    *h = pixGetHeight(grey);
    std::vector<unsigned char> bytes(static_cast<size_t>(*w) * *h);
    for (int y = 0; y < *h; ++y) {
        for (int x = 0; x < *w; ++x) {
            l_uint32 v = 0;
            pixGetPixel(grey, x, y, &v);
            bytes[static_cast<size_t>(y) * *w + x] = static_cast<unsigned char>(v);
        }
    }
    pixDestroy(&grey);
    return bytes;
}

static void VarRows(std::ostream &out, const std::string &id, TessBaseAPI &api) {
    const char *names[] = {"tessedit_pageseg_mode", "user_defined_dpi", "thresholding_method", "lstm_choice_mode",
                           "paragraph_text_based", "invert_threshold", "page_separator", "no_such_parameter"};
    for (const char *name : names) {
        int iv = -7;
        bool bv = false;
        double dv = -7.0;
        bool fi = api.GetIntVariable(name, &iv);
        bool fb = api.GetBoolVariable(name, &bv);
        bool fd = api.GetDoubleVariable(name, &dv);
        const char *sv = api.GetStringVariable(name);
        std::string as_string;
        bool fs = api.GetVariableAsString(name, &as_string);
        out << "VAR\t" << id << '\t' << name << '\t' << fi << ',' << iv << '\t' << fb << ',' << bv << '\t' << fd << ','
            << Bits64(dv) << '\t' << (sv != nullptr ? Hex(sv) : "null") << '\t' << fs << ',' << Hex(as_string) << '\n';
    }
}

int main(int argc, char **argv) {
    if (argc != 5) {
        std::cerr << "Usage: baseapi-harness tessdata-root cases.tsv image-dir output-file\n";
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
    std::string output_path = argv[4];
    std::ofstream out(output_path);
    if (!out) {
        std::cerr << "FAIL: cannot write " << argv[4] << "\n";
        return 1;
    }
    out << "HARNESS\tbaseapi\t1\n";
    out << "VERSION\t" << TessBaseAPI::Version() << '\n';
    {
        TessBaseAPI fresh;
        out << "FRESH\tpsm\t" << static_cast<int>(fresh.GetPageSegMode()) << '\n';
        std::unique_ptr<ResultIterator> none(fresh.GetIterator());
        out << "FRESH\titer\t" << (none != nullptr ? 1 : 0) << '\n';
        out << "FRESH\tutf8\t" << TextField(fresh.GetUTF8Text()) << '\n';
        out << "FRESH\tmean\t" << fresh.MeanTextConf() << '\n';
        int *confs = fresh.AllWordConfidences();
        out << "FRESH\tconfs\t" << (confs != nullptr ? 1 : 0) << '\n';
        std::vector<std::string> dummy;
        out << "FRESH\tsetvar\t" << fresh.SetVariable("tessedit_char_whitelist", "abc") << '\n';
        out << "FRESH\tinit\t" << fresh.Init("/nonexistent-tessdata-directory", "eng", OEM_LSTM_ONLY) << '\n';
        fresh.End();
    }
    std::map<std::string, int> per_model; // (quality, lang) -> number of cases seen
    int done = 0;
    for (const Case &c : cases) {
        int seen = per_model[c.quality + "|" + c.lang]++;
        bool extended = seen < 2;
        std::string datapath = std::string(argv[1]) + "/tessdata_" + c.quality;
        std::vector<std::string> vars = {"dotproduct", "ocr_devanagari_split_strategy",
                                         "pageseg_devanagari_split_strategy"};
        std::vector<std::string> vals = {"generic", "0", "0"};
        TessBaseAPI api;
        int init_rc = api.Init(datapath.c_str(), c.lang.c_str(), OEM_LSTM_ONLY, nullptr, 0, &vars, &vals, false);
        // SIMD settings might be overridden by config variable (tesseract.cpp does this after Init).
        SIMDDetect::Update();
        if (init_rc != 0) {
            out << "RUN\t" << c.id << "/main\t" << init_rc << "\t-1\t0\n";
            ++done;
            continue;
        }
        std::string path = std::string(argv[3]) + "/" + c.image;
        Pix *pix = pixRead(path.c_str());
        if (pix == nullptr) {
            std::cerr << "FAIL: cannot read " << path << "\n";
            return 1;
        }
        int w = pixGetWidth(pix);
        int h = pixGetHeight(pix);
        out << "PSM0\t" << c.id << '\t' << static_cast<int>(api.GetPageSegMode()) << '\n';
        VarRows(out, c.id, api);
        out << "SETVAR\t" << c.id << "\tno_such_parameter\t" << api.SetVariable("no_such_parameter", "1") << '\n';
        out << "SETVAR\t" << c.id << "\tuser_defined_dpi_text\t" << api.SetVariable("user_defined_dpi", "abc") << '\n';
        out << "SETVAR\t" << c.id << "\tpage_separator\t" << api.SetVariable("page_separator", "\x0c") << '\n';
        {
            const char *words[] = {"the", "and", "xqzv", "Haus", "und", "a", "1234", "\xd9\x85"};
            for (const char *word : words) {
                out << "WORD\t" << c.id << '\t' << Hex(word) << '\t' << api.IsValidWord(word) << '\n';
            }
        }

        // main
        {
            std::string run = c.id + "/main";
            api.SetPageSegMode(PSM_RAW_LINE);
            api.SetImage(pix);
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false);
            DumpRenderers(out, run, api, output_path);
            ++done;
        }
        // The other variants run for the first two cases of every (quality, language) only: they need a recognition each.
        if (extended) {
        {
            std::string run = c.id + "/lazy";
            api.SetImage(pix);
            Dump(out, run, api, true, false);
            DumpRun(out, run, api, init_rc, 0);
            ++done;
        }
        {
            std::string run = c.id + "/lazy2";
            api.SetImage(pix);
            Dump(out, run, api, false, true);
            DumpRun(out, run, api, init_rc, 0);
            ++done;
        }
        {
            std::string run = c.id + "/rect";
            api.SetImage(pix);
            api.SetRectangle(w / 4, 0, w / 2, h);
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false);
            ++done;
        }
        {
            std::string run = c.id + "/rect_out";
            api.SetImage(pix);
            api.SetRectangle(w + 5, 0, 10, 10);
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false);
            ++done;
        }
        {
            std::string run = c.id + "/raw";
            int rw = 0, rh = 0;
            std::vector<unsigned char> bytes = GreyBytes(pix, &rw, &rh);
            api.SetImage(bytes.data(), rw, rh, 1, rw);
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false);
            ++done;
        }
        {
            std::string run = c.id + "/dpi";
            api.SetImage(pix);
            api.SetSourceResolution(150);
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false);
            ++done;
        }
        {
            std::string run = c.id + "/wl";
            api.SetImage(pix);
            out << "SETVAR\t" << c.id << "\ttessedit_char_whitelist\t"
                << api.SetVariable("tessedit_char_whitelist", "0123456789") << '\n';
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false);
            api.SetVariable("tessedit_char_whitelist", "");
            ++done;
        }
        {
            std::string run = c.id + "/psm7";
            api.SetPageSegMode(PSM_SINGLE_LINE);
            api.SetImage(pix);
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false);
            api.SetPageSegMode(PSM_RAW_LINE);
            ++done;
        }
        {
            std::string run = c.id + "/clear";
            api.SetImage(pix);
            int rc = api.Recognize(nullptr);
            DumpRows(out, run, api); // The page is gone after Clear(): the rows are the input of the managed layout.
            api.Clear();
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false, false);
            ++done;
        }
        {
            std::string run = c.id + "/reinit";
            int rc2 = api.Init(datapath.c_str(), c.lang.c_str(), OEM_LSTM_ONLY, nullptr, 0, &vars, &vals, false);
            out << "SETVAR\t" << c.id << "\treinit\t" << rc2 << '\n';
            api.SetImage(pix);
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, init_rc, rc);
            Dump(out, run, api, false, false);
            ++done;
        }
        {
            std::string run = c.id + "/end";
            api.End();
            out << "GET\t" << run << "\tutf8_after_end\t" << TextField(api.GetUTF8Text()) << '\n';
            out << "GET\t" << run << "\tmean_after_end\t" << api.MeanTextConf() << '\n';
            int rc2 = api.Init(datapath.c_str(), c.lang.c_str(), OEM_LSTM_ONLY, nullptr, 0, &vars, &vals, false);
            SIMDDetect::Update();
            api.SetPageSegMode(PSM_RAW_LINE);
            api.SetImage(pix);
            int rc = api.Recognize(nullptr);
            DumpRun(out, run, api, rc2, rc);
            Dump(out, run, api, false, false);
            ++done;
        }
        }
        pixDestroy(&pix);
        api.End();
    }
    out << "DONE\t" << done << '\n';
    return 0;
}
