// Native differential reference for M5.2: the hOCR, ALTO, PAGE, WordStr and LSTM box API methods and renderers of the
// real upstream Tesseract 5.5.5 build (tools/reference/350-renderers-reference.sh).
//
// The harness uses the DISABLED_LEGACY_ENGINE build of the sources in cmake/SourceLists.cmake, links the real
// TessBaseAPI and renderers, and runs PSM 13 for every case in the tessclass reference. It records the native row data
// for LineLayoutStandIn, API text for page numbers 0 and 2, and a five-renderer chain that writes three images to files.
// The first case of each quality and language also covers hOCR LSTM-choice modes 1 and 2 with and without character
// boxes, the font-info renderer option, and PAGE word-level polygons.
//
// Rows are tab separated. Renderer text is hex encoded; "-" means empty and "null" means a null pointer. PAGE renderer
// metadata contains the wall clock time, so Created and LastChange contents are normalized before their output is
// recorded. The actual XML around those values is compared byte for byte.
//
// Usage: renderers-harness <tessdata-root> <cases.tsv> <image-dir> <output-file>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <cstdint>
#include <fstream>
#include <iostream>
#include <initializer_list>
#include <map>
#include <memory>
#include <sstream>
#include <string>
#include <vector>

#include <allheaders.h>

#include <tesseract/baseapi.h>
#include <tesseract/renderer.h>

#include "ocrblock.h"
#include "ocrrow.h"
#include "pageres.h"
#include "quadratc.h"
#include "quspline.h"
#include "simddetect.h"
#include "tesseractclass.h"

using namespace tesseract;

static std::string Hex(const std::string &value) {
    static const char *digits = "0123456789abcdef";
    std::string result;
    for (unsigned char byte : value) {
        result += digits[byte >> 4];
        result += digits[byte & 15];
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

// The text of a returned buffer (freed): "null" for a null pointer, else the hex of the bytes.
static std::string TextField(char *text) {
    if (text == nullptr) {
        return "null";
    }
    std::string value(text);
    delete[] text;
    return Hex(value);
}

static std::string ReadFile(const std::string &path) {
    std::ifstream input(path, std::ios::binary);
    if (!input) {
        return std::string();
    }
    std::stringstream buffer;
    buffer << input.rdbuf();
    return buffer.str();
}

static void NormalizeElement(std::string &xml, const std::string &tag) {
    const std::string start = "<" + tag + ">";
    const std::string end = "</" + tag + ">";
    std::size_t start_at = xml.find(start);
    if (start_at == std::string::npos) {
        return;
    }
    start_at += start.size();
    std::size_t end_at = xml.find(end, start_at);
    if (end_at != std::string::npos) {
        xml.replace(start_at, end_at - start_at, "__TIMESTAMP__");
    }
}

static std::string NormalizePage(std::string xml) {
    NormalizeElement(xml, "Created");
    NormalizeElement(xml, "LastChange");
    return xml;
}

static std::string PageTextField(char *text) {
    if (text == nullptr) {
        return "null";
    }
    std::string value(text);
    delete[] text;
    return Hex(NormalizePage(value));
}

struct Case {
    std::string id;
    std::string quality;
    std::string language;
    std::string image;
};

static void DumpRows(std::ostream &out, const std::string &run, TessBaseAPI &api) {
    if (api.page_res_ == nullptr) {
        return;
    }
    BLOCK_RES_IT block_it(&api.page_res_->block_res_list);
    int row_index = 0;
    for (block_it.mark_cycle_pt(); !block_it.cycled_list(); block_it.forward()) {
        ROW_RES_IT row_it(&block_it.data()->row_res_list);
        for (row_it.mark_cycle_pt(); !row_it.cycled_list(); row_it.forward()) {
            ROW *row = row_it.data()->row;
            out << "ROW\t" << run << '\t' << row_index++ << '\t' << Bits(row->x_height()) << ','
                << Bits(row->ascenders()) << ',' << Bits(row->descenders()) << ',' << Bits(row->body_size()) << ','
                << row->kern() << ',' << row->space() << ',' << row->lmargin() << ',' << row->rmargin() << ','
                << row->word_list()->length() << '\t';
            const QSPLINE &baseline = row->baseline;
            if (baseline.segments == 0) {
                out << "0/-/-";
            } else {
                out << baseline.segments << '/';
                for (int index = 0; index <= baseline.segments; ++index) {
                    out << (index == 0 ? "" : ",") << baseline.xcoords[index];
                }
                out << '/';
                for (int index = 0; index < baseline.segments; ++index) {
                    if (index != 0) {
                        out << ',';
                    }
                    out << Bits64(baseline.quadratics[index].a) << ':' << Bits(baseline.quadratics[index].b) << ':'
                        << Bits(baseline.quadratics[index].c);
                }
            }
            out << '\n';
        }
    }
}

static void DumpApiText(std::ostream &out, const std::string &run, TessBaseAPI &api) {
    for (int page_number : {0, 2}) {
        out << "API\t" << run << "\thocr" << page_number << '\t' << TextField(api.GetHOCRText(page_number)) << '\n';
        out << "API\t" << run << "\talto" << page_number << '\t' << TextField(api.GetAltoText(page_number)) << '\n';
        out << "API\t" << run << "\tpage" << page_number << '\t' << PageTextField(api.GetPAGEText(page_number)) << '\n';
        out << "API\t" << run << "\twordstr" << page_number << '\t' << TextField(api.GetWordStrBoxText(page_number)) << '\n';
        out << "API\t" << run << "\tlstmbox" << page_number << '\t' << TextField(api.GetLSTMBoxText(page_number)) << '\n';
    }
}

static void DumpRendererChain(std::ostream &out, const std::string &run, TessBaseAPI &api,
                              const std::string &output_path) {
    const std::string base = output_path + "." + run.substr(0, run.find('/'));
    const std::string hocr_base = base + "_hocr";
    const std::string alto_base = base + "_alto";
    const std::string page_base = base + "_page";
    const std::string wordstr_base = base + "_wordstr";
    const std::string lstmbox_base = base + "_lstmbox";

    bool ok;
    int image_number;
    {
        auto renderer = std::make_unique<TessHOcrRenderer>(hocr_base.c_str());
        renderer->insert(new TessAltoRenderer(alto_base.c_str()));
        renderer->insert(new TessPAGERenderer(page_base.c_str()));
        renderer->insert(new TessWordStrBoxRenderer(wordstr_base.c_str()));
        renderer->insert(new TessLSTMBoxRenderer(lstmbox_base.c_str()));
        ok = renderer->BeginDocument("title");
        ok = renderer->AddImage(&api) && ok;
        ok = renderer->AddImage(&api) && ok;
        ok = renderer->AddImage(&api) && ok;
        image_number = renderer->imagenum();
        ok = renderer->EndDocument() && ok;
        ok = renderer->happy() && ok;
    }

    const std::string hocr = ReadFile(hocr_base + ".hocr");
    const std::string alto = ReadFile(alto_base + ".xml");
    const std::string page = NormalizePage(ReadFile(page_base + ".page.xml"));
    const std::string wordstr = ReadFile(wordstr_base + ".box");
    const std::string lstmbox = ReadFile(lstmbox_base + ".box");
    out << "FILE\t" << run << '\t' << (ok ? 1 : 0) << '\t' << image_number << '\t' << Hex(hocr) << '\t'
        << Hex(alto) << '\t' << Hex(page) << '\t' << Hex(wordstr) << '\t' << Hex(lstmbox) << '\n';

    std::remove((hocr_base + ".hocr").c_str());
    std::remove((alto_base + ".xml").c_str());
    std::remove((page_base + ".page.xml").c_str());
    std::remove((wordstr_base + ".box").c_str());
    std::remove((lstmbox_base + ".box").c_str());
}

static void DumpHOCRRenderer(std::ostream &out, const std::string &run, TessBaseAPI &api,
                             const std::string &output_path) {
    const std::string base = output_path + "." + run.substr(0, run.find('/')) + "_hocr_font_info";
    bool ok;
    int image_number;
    {
        auto renderer = std::make_unique<TessHOcrRenderer>(base.c_str(), true);
        ok = renderer->BeginDocument("title");
        ok = renderer->AddImage(&api) && ok;
        image_number = renderer->imagenum();
        ok = renderer->EndDocument() && ok;
        ok = renderer->happy() && ok;
    }
    const std::string text = ReadFile(base + ".hocr");
    out << "FILEHOCR\t" << run << '\t' << (ok ? 1 : 0) << '\t' << image_number << '\t' << Hex(text) << '\n';
    std::remove((base + ".hocr").c_str());
}

static void DumpHOCRVariant(std::ostream &out, const std::string &run, TessBaseAPI &api, Pix *pix,
                            int choice_mode, bool character_boxes, bool font_info, const std::string &output_path) {
    const std::string mode = std::to_string(choice_mode);
    const char *boxes = character_boxes ? "1" : "0";
    const char *fonts = font_info ? "1" : "0";
    if (!api.SetVariable("lstm_choice_mode", mode.c_str()) ||
        !api.SetVariable("hocr_char_boxes", boxes) || !api.SetVariable("hocr_font_info", fonts)) {
        std::cerr << "FAIL: cannot set hOCR choice parameters for " << run << '\n';
        std::exit(1);
    }
    api.SetPageSegMode(PSM_RAW_LINE);
    api.SetImage(pix);
    int recognize_rc = api.Recognize(nullptr);
    out << "RUN\t" << run << "\t0\t" << recognize_rc << '\n';
    DumpRows(out, run, api);
    if (recognize_rc >= 0) {
        out << "API\t" << run << "\thocr0\t" << TextField(api.GetHOCRText(0)) << '\n';
        if (choice_mode == 1 && character_boxes && font_info) {
            DumpHOCRRenderer(out, run, api, output_path);
        }
    }
}

static void DumpPAGEVariant(std::ostream &out, const std::string &run, TessBaseAPI &api, Pix *pix) {
    if (!api.SetVariable("page_xml_polygon", "1") || !api.SetVariable("page_xml_level", "1")) {
        std::cerr << "FAIL: cannot set PAGE polygon parameters for " << run << '\n';
        std::exit(1);
    }
    api.SetPageSegMode(PSM_RAW_LINE);
    api.SetImage(pix);
    int recognize_rc = api.Recognize(nullptr);
    out << "RUN\t" << run << "\t0\t" << recognize_rc << '\n';
    DumpRows(out, run, api);
    if (recognize_rc >= 0) {
        out << "API\t" << run << "\tpage0\t" << PageTextField(api.GetPAGEText(0)) << '\n';
    }
}

static void DumpConfiguredVariants(std::ostream &out, const Case &value, TessBaseAPI &api, Pix *pix,
                                   const std::string &output_path) {
    const std::string prefix = value.id + "/";
    DumpHOCRVariant(out, prefix + "lstm1_boxes", api, pix, 1, true, true, output_path);
    DumpHOCRVariant(out, prefix + "lstm1_raw", api, pix, 1, false, false, output_path);
    DumpHOCRVariant(out, prefix + "lstm2_boxes", api, pix, 2, true, true, output_path);
    DumpHOCRVariant(out, prefix + "lstm2_ctc", api, pix, 2, false, false, output_path);
    DumpPAGEVariant(out, prefix + "page_word_polygon", api, pix);
}

int main(int argc, char **argv) {
    if (argc != 5) {
        std::cerr << "Usage: renderers-harness tessdata-root cases.tsv image-dir output-file\n";
        return 2;
    }
    std::ifstream cases_file(argv[2]);
    if (!cases_file) {
        std::cerr << "FAIL: cannot read " << argv[2] << '\n';
        return 1;
    }
    std::vector<Case> cases;
    std::string line;
    while (std::getline(cases_file, line)) {
        if (line.empty() || line[0] == '#') {
            continue;
        }
        std::istringstream fields(line);
        Case value;
        if (!std::getline(fields, value.id, '\t') || !std::getline(fields, value.quality, '\t') ||
            !std::getline(fields, value.language, '\t') || !std::getline(fields, value.image, '\t')) {
            std::cerr << "FAIL: bad case row: " << line << '\n';
            return 1;
        }
        if (value.id != "id") {
            cases.push_back(value);
        }
    }
    std::ofstream out(argv[4]);
    if (!out) {
        std::cerr << "FAIL: cannot write " << argv[4] << '\n';
        return 1;
    }
    out << "HARNESS\trenderers\t1\n";
    out << "VERSION\t" << TessBaseAPI::Version() << '\n';

    int done = 0;
    std::map<std::string, int> per_model;
    for (const Case &value : cases) {
        const std::string run = value.id + "/main";
        const int model_index = per_model[value.quality + "|" + value.language]++;
        const std::string datapath = std::string(argv[1]) + "/tessdata_" + value.quality;
        const std::string image_path = std::string(argv[3]) + "/" + value.image;
        std::vector<std::string> variables = {"dotproduct", "ocr_devanagari_split_strategy",
                                               "pageseg_devanagari_split_strategy"};
        std::vector<std::string> values = {"generic", "0", "0"};
        TessBaseAPI api;
        int init_rc = api.Init(datapath.c_str(), value.language.c_str(), OEM_LSTM_ONLY, nullptr, 0,
                               &variables, &values, false);
        SIMDDetect::Update();
        if (init_rc != 0) {
            out << "RUN\t" << run << '\t' << init_rc << "\t-1\n";
            ++done;
            continue;
        }
        Pix *pix = pixRead(image_path.c_str());
        if (pix == nullptr) {
            std::cerr << "FAIL: cannot read " << image_path << '\n';
            return 1;
        }
        api.SetPageSegMode(PSM_RAW_LINE);
        api.SetImage(pix);
        int recognize_rc = api.Recognize(nullptr);
        out << "RUN\t" << run << '\t' << init_rc << '\t' << recognize_rc << '\n';
        DumpRows(out, run, api);
        if (recognize_rc >= 0) {
            DumpApiText(out, run, api);
            DumpRendererChain(out, run, api, argv[4]);
            if (model_index == 0) {
                DumpConfiguredVariants(out, value, api, pix, argv[4]);
            }
        }
        pixDestroy(&pix);
        api.End();
        ++done;
    }
    out << "DONE\t" << done << '\n';
    return 0;
}
