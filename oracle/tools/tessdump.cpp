///////////////////////////////////////////////////////////////////////
// File:        tessdump.cpp
// Description: Native dump tool for the Tesseract oracle.
// Author:      Tesseract.Managed project
//
// (C) Copyright 2026, Tesseract.Managed authors.
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
// http://www.apache.org/licenses/LICENSE-2.0
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
//
///////////////////////////////////////////////////////////////////////
//
// tessdump prints the state the managed tests compare against, using the same
// code the dump points of the patched oracle build write (docs/DUMPS.md):
//
//   tessdump tessdata   <tessdata-dir> <lang>
//   tessdump unicharset <tessdata-dir> <lang>
//   tessdump recoder    <tessdata-dir> <lang>
//   tessdump model      <tessdata-dir> <lang> [--out <dir>]
//   tessdump params     <tessdata-dir> <lang> [config...] [-c name=value]...
//   tessdump binarize   <tessdata-dir> <lang> <image> <out.pnm>
//                       [--psm N] [-c name=value]...
//
// `model` writes the three model dumps of the language into
// <dir>/<model set>/<lang>/, the same layout the TESS_DUMP_DIR dump points
// use. (The dump points write into <model set>/<lang>/ under TESS_DUMP_DIR;
// `--out` replaces TESS_DUMP_DIR here.)
//
// Every command that needs a model loads it through the same classes the
// engine uses (TessdataManager, LSTMRecognizer, TessBaseAPI), so the output
// comes from the real native code, never from a reimplementation.

#include "lstmrecognizer.h"
#include "lstmdump.h"
#include "params.h"
#include "tessdatamanager.h"
#include "tessdump.h"
#include "unicharcompress.h"
#include "unicharset.h"

#include "simddetect.h" // for SIMDDetect::Update

#include <tesseract/baseapi.h>
#include <tesseract/publictypes.h>

#include <allheaders.h>

#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <memory>
#include <string>
#include <vector>

namespace {

void Usage() {
  fprintf(stderr,
          "Usage: tessdump <command> <tessdata-dir> <lang> [options]\n"
          "\n"
          "Commands:\n"
          "  tessdata     component directory of <lang>.traineddata\n"
          "  unicharset   loaded unicharset with all properties\n"
          "  recoder      loaded recoder code table\n"
          "  network      model spec and weight count\n"
          "  model        all three, into <dir>/<model set>/<lang>/ (--out or TESS_DUMP_DIR)\n"
          "  params       parameter values after loading configs, like\n"
          "               `tesseract --print-parameters`\n"
          "  binarize     binarized image of an image file, as a PNM\n"
          "\n"
          "Options:\n"
          "  --out <dir>       model: output directory (default: TESS_DUMP_DIR)\n"
          "  --psm <n>         binarize: page segmentation mode (default: 3)\n"
          "  -c <name>=<value> params, binarize: set a parameter before use\n");
}

void Print(const std::string &text) {
  fwrite(text.data(), 1, text.size(), stdout);
}

// Loads <dir>/<lang>.traineddata and the LSTM model in it, without a
// dictionary, exactly as Tesseract does for the LSTM-only engine.
//
// The recognizer owns the loaded UNICHARSET and UnicharCompress and hands them
// out by const reference; UNICHARSET has no usable copy assignment, so the
// loader keeps the recognizer alive instead of copying them.
class ModelLoader {
public:
  const std::string &tessdata_path() const {
    return tessdata_path_;
  }
  const tesseract::TessdataManager &mgr() const {
    return mgr_;
  }
  const tesseract::Network &network() const {
    return recognizer_->GetNetworkObject();
  }
  const tesseract::UNICHARSET &unicharset() const {
    return recognizer_->GetUnicharset();
  }
  const tesseract::UnicharCompress &recoder() const {
    return recognizer_->GetRecoder();
  }

  bool Load(const std::string &datadir, const std::string &lang) {
    tessdata_path_ = datadir + "/" + lang + ".traineddata";
    if (!mgr_.Init(tessdata_path_.c_str())) {
      fprintf(stderr, "tessdump: cannot open %s\n", tessdata_path_.c_str());
      return false;
    }
    if (!mgr_.IsLSTMAvailable()) {
      fprintf(stderr, "tessdump: %s has no LSTM model\n", tessdata_path_.c_str());
      return false;
    }
    // LSTMRecognizer::Load reads TESSDATA_LSTM and, from the manager, the
    // unicharset and the recoder (LSTMRecognizer::LoadCharsets). An empty
    // language skips the dictionary load, which the dumps do not need.
    recognizer_ = std::make_unique<tesseract::LSTMRecognizer>();
    if (!recognizer_->Load(nullptr, "", &mgr_)) {
      fprintf(stderr, "tessdump: cannot load the LSTM model from %s\n", tessdata_path_.c_str());
      recognizer_.reset();
      return false;
    }
    return true;
  }

private:
  tesseract::TessdataManager mgr_;
  std::string tessdata_path_;
  std::unique_ptr<tesseract::LSTMRecognizer> recognizer_;
};

// Parses the "name=value" of a -c argument.
bool SplitAssignment(const char *arg, std::string *name, std::string *value) {
  const char *equal = strchr(arg, '=');
  if (equal == nullptr || equal == arg) {
    fprintf(stderr, "tessdump: expected name=value, got '%s'\n", arg);
    return false;
  }
  *name = std::string(arg, equal - arg);
  *value = equal + 1;
  return true;
}

int CommandModelDump(const char *command, const std::vector<std::string> &args) {
  ModelLoader model;
  if (!model.Load(args[0], args[1])) {
    return 1;
  }
  if (strcmp(command, "tessdata") == 0) {
    Print(tesseract::TessdataDumpText(model.mgr(), model.tessdata_path()));
  } else if (strcmp(command, "network") == 0) {
    Print("tessdump 1 network\n" + tesseract::LSTMNetworkSummary(model.network()));
  } else if (strcmp(command, "unicharset") == 0) {
    Print(tesseract::UnicharsetDumpText(model.unicharset()));
  } else {
    Print(tesseract::RecoderDumpText(model.unicharset(), model.recoder()));
  }
  return 0;
}

int CommandModelFiles(const std::vector<std::string> &args) {
  std::string out;
  for (size_t i = 2; i < args.size(); ++i) {
    if (args[i] == "--out" && i + 1 < args.size()) {
      out = args[++i];
    } else {
      fprintf(stderr, "tessdump: unknown argument '%s'\n", args[i].c_str());
      return 2;
    }
  }
  if (!out.empty()) {
    // DumpModelData reads TESS_DUMP_DIR; set it for this process.
    setenv("TESS_DUMP_DIR", out.c_str(), 1);
  }
  if (tesseract::TessDumpDir() == nullptr) {
    fprintf(stderr, "tessdump: set TESS_DUMP_DIR or pass --out <dir>\n");
    return 2;
  }
  ModelLoader model;
  if (!model.Load(args[0], args[1])) {
    return 1;
  }
  std::string written_to;
  if (!tesseract::DumpModelData(model.mgr(), model.tessdata_path(), model.unicharset(),
                                model.recoder(), args[1].c_str(), &written_to)) {
    return 1;
  }
  printf("wrote %s\n", written_to.c_str());
  return 0;
}

// Splits args into positionals and -c assignments.
bool SplitArgs(const std::vector<std::string> &args, std::vector<std::string> *positional,
               std::vector<std::string> *names, std::vector<std::string> *values) {
  for (size_t i = 0; i < args.size(); ++i) {
    if (args[i] == "-c") {
      if (i + 1 >= args.size()) {
        fprintf(stderr, "tessdump: -c needs name=value\n");
        return false;
      }
      std::string name;
      std::string value;
      if (!SplitAssignment(args[++i].c_str(), &name, &value)) {
        return false;
      }
      names->push_back(name);
      values->push_back(value);
    } else {
      positional->push_back(args[i]);
    }
  }
  return true;
}

int CommandParams(const std::vector<std::string> &args) {
  std::vector<std::string> positional;
  std::vector<std::string> names;
  std::vector<std::string> values;
  if (!SplitArgs(args, &positional, &names, &values)) {
    return 2;
  }
  if (positional.size() < 2) {
    fprintf(stderr, "tessdump: params needs <tessdata-dir> <lang>\n");
    return 2;
  }
  const std::string datadir = positional[0];
  const std::string lang = positional[1];
  // The remaining positionals are config files, resolved like the tesseract
  // CLI does: <datadir>/configs/<name>, then <datadir>/tessconfigs/<name>,
  // then the name as given.
  std::vector<std::string> configs;
  for (size_t i = 2; i < positional.size(); ++i) {
    const std::string name = positional[i];
    std::string path = datadir + "/configs/" + name;
    if (!std::filesystem::exists(path)) {
      path = datadir + "/tessconfigs/" + name;
      if (!std::filesystem::exists(path)) {
        path = name;
      }
    }
    configs.push_back(path);
  }
  std::vector<char *> config_argv;
  for (auto &config : configs) {
    config_argv.push_back(config.data());
  }
  tesseract::TessBaseAPI api;
  if (api.Init(datadir.c_str(), lang.c_str(), tesseract::OEM_LSTM_ONLY, config_argv.data(),
               static_cast<int>(config_argv.size()), &names, &values, false) != 0) {
    fprintf(stderr, "tessdump: initialization failed\n");
    return 1;
  }
  // The CLI calls SIMDDetect::Update() right after Init and before it prints
  // (src/tesseract.cpp), and Update() writes the selected dot product method
  // back into the dotproduct parameter. Call it too, or dotproduct would
  // print as "auto" and the dump would not be byte identical to the CLI.
  tesseract::SIMDDetect::Update();
  // Byte for byte what `tesseract --print-parameters` prints.
  printf("Tesseract parameters:\n");
  api.PrintVariables(stdout);
  api.End();
  return 0;
}

int CommandBinarize(const std::vector<std::string> &args) {
  std::vector<std::string> positional;
  std::vector<std::string> names;
  std::vector<std::string> values;
  int psm = -1;
  bool psm_set = false;
  std::vector<std::string> rest;
  for (size_t i = 0; i < args.size(); ++i) {
    if (args[i] == "--psm" && i + 1 < args.size()) {
      psm = atoi(args[++i].c_str());
      psm_set = true;
    } else if (args[i] == "-c") {
      if (i + 1 >= args.size()) {
        fprintf(stderr, "tessdump: -c needs name=value\n");
        return 2;
      }
      rest.push_back(args[i]);
      rest.push_back(args[++i]);
    } else {
      rest.push_back(args[i]);
    }
  }
  if (!SplitArgs(rest, &positional, &names, &values)) {
    return 2;
  }
  if (positional.size() != 4) {
    fprintf(stderr, "tessdump: binarize needs <tessdata-dir> <lang> <image> <out.pnm>\n");
    return 2;
  }
  tesseract::TessBaseAPI api;
  if (api.Init(positional[0].c_str(), positional[1].c_str(), tesseract::OEM_LSTM_ONLY, nullptr, 0,
               &names, &values, false) != 0) {
    fprintf(stderr, "tessdump: initialization failed\n");
    return 1;
  }
  Pix *pix = pixRead(positional[2].c_str());
  if (pix == nullptr) {
    fprintf(stderr, "tessdump: cannot read %s\n", positional[2].c_str());
    api.End();
    return 1;
  }
  api.SetImage(pix);
  // Thresholding itself does not depend on the page segmentation mode, but a
  // caller that compares against a full OCR run may set the same mode.
  if (psm_set) {
    api.SetPageSegMode(static_cast<tesseract::PageSegMode>(psm));
  }
  Pix *binary = api.GetThresholdedImage();
  pixDestroy(&pix);
  if (binary == nullptr) {
    fprintf(stderr, "tessdump: thresholding failed\n");
    api.End();
    return 1;
  }
  const int rc = pixWrite(positional[3].c_str(), binary, IFF_PNM);
  pixDestroy(&binary);
  api.End();
  if (rc != 0) {
    fprintf(stderr, "tessdump: cannot write %s\n", positional[3].c_str());
    return 1;
  }
  return 0;
}

} // namespace

int main(int argc, char **argv) {
  if (argc < 2) {
    Usage();
    return 2;
  }
  const std::string command = argv[1];
  std::vector<std::string> args(argv + 2, argv + argc);
  if (command == "-h" || command == "--help" || command == "help") {
    Usage();
    return 0;
  }
  if (command == "params") {
    return CommandParams(args);
  }
  if (command == "binarize") {
    return CommandBinarize(args);
  }
  if (command == "model") {
    return CommandModelFiles(args);
  }
  if (command == "tessdata" || command == "unicharset" || command == "recoder" || command == "network") {
    if (args.size() != 2) {
      fprintf(stderr, "tessdump: %s needs <tessdata-dir> <lang>\n", command.c_str());
      return 2;
    }
    return CommandModelDump(command.c_str(), args);
  }
  fprintf(stderr, "tessdump: unknown command '%s'\n", command.c_str());
  Usage();
  return 2;
}
