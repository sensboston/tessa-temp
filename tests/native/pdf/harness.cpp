// Native reference for M5.3: TessPDFRenderer of the real upstream 5.5.5 library (src/api/pdfrenderer.cpp), on the
// line images of the tessclass reference (the fast and best models of eng, deu, ara and hin, PSM 13, dotproduct=generic).
//
// For every case the harness runs the variant img (the page image with the text layer, one image in the document). For
// the first two cases of every (quality, language) it also runs text (the text layer only) and chain3 (the page image
// three times in one document). Every variant makes one TessBaseAPI, Init (OEM_LSTM_ONLY, dotproduct=generic, and the
// Devanagari split strategies set to NO_SPLIT: the splitter is M3.14 and is not ported), SetPageSegMode(PSM_RAW_LINE),
// SetImage(Pix), and then one TessPDFRenderer with BeginDocument, AddImage and EndDocument. The renderer writes
// <outbase>.pdf itself; the harness only reads the size back.
//
// The data directory of the renderer is an empty directory, so both sides use the built-in font of pdf_ttf.h. The
// library is built with -DNDEBUG (see tools/reference/360-pdf-reference.sh), so the streams are compressed and
// DEBUG_PDF is off, as in the managed port.
//
// A variant whose image cannot be encoded (Leptonica rejects it, for example "max asperity > 50") returns false from
// AddImage, as upstream does. The renderer still writes the document (AddImage does not stop it, see renderer.cpp),
// so the harness keeps that PDF and records the result of BeginDocument, every AddImage and EndDocument as ok or fail.
//
// Usage: pdf-harness <tessdata-root> <cases.tsv> <image-dir> <output-dir>
// Writes <output-dir>/pdf/<case>_<variant>.pdf and <output-dir>/pdf-expected.txt, one row per PDF:
//   HARNESS	pdf	1
//   VERSION	<version>
//   CASE	<case>	<variant>	<file relative to output-dir>	<bytes>	<ok or fail>
//   DONE	<count>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <map>
#include <sstream>
#include <string>
#include <system_error>
#include <vector>

#include <allheaders.h>

#include <tesseract/baseapi.h>
#include <tesseract/renderer.h>

namespace fs = std::filesystem;

namespace {

struct Case {
    std::string id;
    std::string quality;
    std::string lang;
    std::string image;
};

struct Variant {
    std::string name;
    bool textonly;
    int images;
};

// Reads the cases (id, quality, language, image file) of the tessclass reference. Header and comment lines are skipped.
bool ReadCases(const std::string &path, std::vector<Case> &cases) {
    std::ifstream in(path);
    if (!in) {
        return false;
    }
    std::string line;
    while (std::getline(in, line)) {
        if (line.empty() || line[0] == '#') {
            continue;
        }
        std::istringstream fields(line);
        Case c;
        if (!std::getline(fields, c.id, '\t') || !std::getline(fields, c.quality, '\t') ||
            !std::getline(fields, c.lang, '\t') || !std::getline(fields, c.image, '\t')) {
            return false;
        }
        if (c.id == "id") {
            continue;
        }
        cases.push_back(c);
    }
    return true;
}

// Renders one case with one variant into <pdf_dir>/<case>_<variant>.pdf. ok receives the result of the renderer calls
// (false when an image could not be encoded). Returns false when no PDF was written.
bool RenderVariant(const Case &c, const Variant &v, const std::string &models, const std::string &image_dir,
                   const std::string &nodata_dir, const std::string &pdf_dir, std::string &file, long &bytes, bool &ok) {
    std::string datapath = models + "/tessdata_" + c.quality;
    std::vector<std::string> vars = {"dotproduct", "ocr_devanagari_split_strategy", "pageseg_devanagari_split_strategy"};
    std::vector<std::string> vals = {"generic", "0", "0"};
    tesseract::TessBaseAPI api;
    if (api.Init(datapath.c_str(), c.lang.c_str(), tesseract::OEM_LSTM_ONLY, nullptr, 0, &vars, &vals, false) != 0) {
        std::cerr << "FAIL: Init for " << c.id << "\n";
        return false;
    }
    api.SetPageSegMode(tesseract::PSM_RAW_LINE);
    Pix *pix = pixRead((image_dir + "/" + c.image).c_str());
    if (pix == nullptr) {
        std::cerr << "FAIL: cannot read " << c.image << "\n";
        return false;
    }
    api.SetImage(pix);
    std::string outbase = pdf_dir + "/" + c.id + "_" + v.name;
    ok = false;
    {
        tesseract::TessPDFRenderer renderer(outbase.c_str(), nodata_dir.c_str(), v.textonly);
        ok = renderer.BeginDocument("Tesseract PDF reference");
        for (int i = 0; i < v.images; ++i) {
            ok = renderer.AddImage(&api) && ok;
        }
        ok = renderer.EndDocument() && ok;
    }
    api.End();
    pixDestroy(&pix);
    file = c.id + "_" + v.name + ".pdf";
    std::ifstream check(outbase + ".pdf", std::ios::binary | std::ios::ate);
    if (!check) {
        return false;
    }
    bytes = static_cast<long>(check.tellg());
    return bytes > 0;
}

} // namespace

int main(int argc, char **argv) {
    if (argc != 5) {
        std::cerr << "Usage: pdf-harness tessdata-root cases.tsv image-dir output-dir\n";
        return 2;
    }
    std::vector<Case> cases;
    if (!ReadCases(argv[2], cases) || cases.empty()) {
        std::cerr << "FAIL: cannot read the cases of " << argv[2] << "\n";
        return 1;
    }
    const std::string models = argv[1];
    const std::string image_dir = argv[3];
    const std::string out_dir = argv[4];
    const std::string pdf_dir = out_dir + "/pdf";
    const std::string nodata_dir = out_dir + "/nodata";
    std::error_code ec;
    fs::create_directories(pdf_dir, ec);
    fs::create_directories(nodata_dir, ec);
    if (ec) {
        std::cerr << "FAIL: cannot create " << pdf_dir << ": " << ec.message() << "\n";
        return 1;
    }
    std::ofstream expected(out_dir + "/pdf-expected.txt");
    if (!expected) {
        std::cerr << "FAIL: cannot write pdf-expected.txt\n";
        return 1;
    }
    expected << "HARNESS\tpdf\t1\n";
    expected << "VERSION\t" << tesseract::TessBaseAPI::Version() << "\n";

    std::map<std::string, int> seen_per_model;
    int count = 0;
    for (const Case &c : cases) {
        int index = seen_per_model[c.quality + "|" + c.lang]++;
        std::vector<Variant> variants = {{"img", false, 1}};
        if (index < 2) {
            variants.push_back({"text", true, 1});
            variants.push_back({"chain3", false, 3});
        }
        for (const Variant &v : variants) {
            std::string file;
            long bytes = 0;
            bool ok = false;
            if (!RenderVariant(c, v, models, image_dir, nodata_dir, pdf_dir, file, bytes, ok)) {
                std::cerr << "FAIL: " << c.id << "/" << v.name << "\n";
                return 1;
            }
            expected << "CASE\t" << c.id << "\t" << v.name << "\tpdf/" << file << "\t" << bytes << "\t"
                     << (ok ? "ok" : "fail") << "\n";
            ++count;
        }
    }
    expected << "DONE\t" << count << "\n";
    expected.close();
    if (!expected) {
        std::cerr << "FAIL: cannot finish pdf-expected.txt\n";
        return 1;
    }
    std::cout << "PDF references written: " << count << "\n";
    return 0;
}
