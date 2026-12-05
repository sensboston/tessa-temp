// Native differential reference for M1.5: the network graph as the real upstream 5.5.5
// classes load it. Built against the unchanged network.cpp, plumbing.cpp, series.cpp,
// parallel.cpp, reversed.cpp, input.cpp, dropout.cpp, reconfig.cpp, maxpool.cpp,
// convolve.cpp, fullyconnected.cpp, lstm.cpp and weightmatrix.cpp, no copies and no
// reimplementations, with -DNDEBUG -O2 -ffp-contract=off -DFAST_FLOAT -fno-access-control
// (the last flag lets the harness read the private members of the unchanged classes).
// LSTMRecognizer is not linked: its destructor pulls the dictionary and the beam search. The
// harness does what LSTMRecognizer::DeSerialize does with the "lstm" component: it builds
// the graph with Network::CreateFromFile and then reads the recognizer header fields that
// follow the graph in the component (lstmrecognizer.cpp, DeSerialize).
//
// Usage: graph-harness output-dir model.traineddata...
//
// Writes output-dir/network-models.txt: for every model, the recognizer header and the
// layer walk (Plumbing children in stack order, then the softmax of a softmax LSTM):
//   MODEL <index> <path below "models/">
//   HEADER <inline charsets> <network_str hex> <training_flags> <training_iteration>
//          <sample_iteration> <null_char> <adam_beta> <learning_rate> <momentum> <rest>
//   LAYER <path> <type> <name> <ni> <no> <num_weights> <flags> <training> <backprop>
//         <spec> <x scale> <kind> <kind fields...>
//   SHAPE <path> <input b h w d loss> <output b h w d loss>
//   END <model index> <layer count>
// and output-dir/network-synthetic.txt with output-dir/synthetic/<name>.bin: networks built
// with the upstream constructors (every layer type and spec branch, int and float weights,
// training on and off, layer-specific learning rates, adam), written with the upstream
// Serialize, with the same LAYER and SHAPE walk:
//   NET <name> <file> <byte count>
//   LAYER ... / SHAPE ... / END <name> <layer count>
// Paths start at "root"; "/N" is the zero-based child index in a Plumbing and "/softmax"
// is the softmax of a softmax LSTM. Layer names have spaces replaced by '_'. Floats are
// int32 bit patterns. The kind fields are:
//   input    <batch> <height> <width> <depth> <loss type>      (shape_)
//   convolve <half_x> <half_y>
//   reconfig <x_scale> <y_scale>                               (Reconfig and Maxpool)
//   dropout  <rate> <dim>
//   fc       <int mode> <dim1> <dim2> <scale count>
//   lstm     <na> <ns> <nf> <is_2d>
//   plumbing <stack size> <learning rate count> <learning rates...>
// The SHAPE input of the root is InputShape(); a Series feeds the output of each child to
// the next, a parallel type gives every child its own input, a transposing Reversed swaps
// width and height for its child, and the softmax of an LSTM gets the LSTM shape before the
// softmax (lstm.cpp, OutputShape).
#include <algorithm>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <initializer_list>
#include <iostream>
#include <memory>
#include <string>
#include <vector>

#include "convolve.h"
#include "dropout.h"
#include "fullyconnected.h"
#include "input.h"
#include "lstm.h"
#include "maxpool.h"
#include "network.h"
#include "parallel.h"
#include "plumbing.h"
#include "reconfig.h"
#include "reversed.h"
#include "serialis.h"
#include "series.h"
#include "simddetect.h"
#include "static_shape.h"
#include "tessdatamanager.h"
#include "weightmatrix.h"

using namespace tesseract;

static int32_t Bits(float value) {
    uint32_t bits = 0;
    std::memcpy(&bits, &value, sizeof(bits));
    return static_cast<int32_t>(bits);
}

static std::string NoSpaces(std::string s) {
    std::replace(s.begin(), s.end(), ' ', '_');
    return s;
}

static std::string Hex(const std::string &s) {
    static const char *const kDigits = "0123456789abcdef";
    std::string out;
    for (unsigned char c : s) {
        out += kDigits[c >> 4];
        out += kDigits[c & 15];
    }
    return out.empty() ? "-" : out;
}

static void WriteShape(std::ostream &out, const StaticShape &shape) {
    out << ' ' << shape.batch() << ' ' << shape.height() << ' ' << shape.width() << ' ' << shape.depth()
        << ' ' << static_cast<int>(shape.loss_type());
}

struct Context {
    std::ostream &out;
    int count;
};

static void Walk(Context &ctx, Network *net, const std::string &path, const StaticShape &input) {
    std::ostream &out = ctx.out;
    ctx.count++;
    out << "LAYER " << path << ' ' << static_cast<int>(net->type()) << ' ' << NoSpaces(net->name()) << ' '
        << net->NumInputs() << ' ' << net->NumOutputs() << ' ' << net->num_weights() << ' ' << net->network_flags_
        << ' ' << (net->IsTraining() ? 1 : 0) << ' ' << (net->needs_to_backprop() ? 1 : 0) << ' ' << net->spec()
        << ' ' << net->XScaleFactor();
    if (auto *input_layer = dynamic_cast<Input *>(net)) {
        out << " input";
        WriteShape(out, input_layer->shape_);
    } else if (auto *convolve = dynamic_cast<Convolve *>(net)) {
        out << " convolve " << convolve->half_x_ << ' ' << convolve->half_y_;
    } else if (auto *reconfig = dynamic_cast<Reconfig *>(net)) {
        // Maxpool derives from Reconfig.
        out << " reconfig " << reconfig->x_scale_ << ' ' << reconfig->y_scale_;
    } else if (auto *dropout = dynamic_cast<Dropout *>(net)) {
        out << " dropout " << Bits(dropout->dropout_rate_) << ' ' << dropout->dropout_dim_;
    } else if (auto *fc = dynamic_cast<FullyConnected *>(net)) {
        out << " fc " << (fc->weights_.is_int_mode() ? 1 : 0) << ' ' << fc->weights_.Dim1() << ' '
            << fc->weights_.Dim2() << ' ' << fc->weights_.scales_.size();
    } else if (auto *lstm = dynamic_cast<LSTM *>(net)) {
        out << " lstm " << lstm->na_ << ' ' << lstm->ns_ << ' ' << lstm->nf_ << ' ' << (lstm->Is2D() ? 1 : 0);
    } else if (auto *plumbing = dynamic_cast<Plumbing *>(net)) {
        out << " plumbing " << plumbing->stack_.size() << ' ' << plumbing->learning_rates_.size();
        for (float rate : plumbing->learning_rates_) {
            out << ' ' << Bits(rate);
        }
    } else {
        out << " other";
    }
    out << '\n';
    StaticShape output = net->OutputShape(input);
    out << "SHAPE " << path;
    WriteShape(out, input);
    WriteShape(out, output);
    out << '\n';

    if (auto *lstm = dynamic_cast<LSTM *>(net)) {
        if (lstm->softmax_ != nullptr) {
            // lstm.cpp OutputShape: the softmax sees the LSTM shape before the softmax.
            StaticShape before(input);
            before.set_depth(lstm->NumOutputs());
            if (lstm->type() == NT_LSTM_SUMMARY) {
                before.set_width(1);
            }
            Walk(ctx, lstm->softmax_, path + "/softmax", before);
        }
    } else if (auto *plumbing = dynamic_cast<Plumbing *>(net)) {
        StaticShape child_input(input);
        if (net->type() == NT_XYTRANSPOSE) {
            child_input.set_width(input.height());
            child_input.set_height(input.width());
        }
        for (size_t i = 0; i < plumbing->stack_.size(); ++i) {
            Network *child = plumbing->stack_[i];
            Walk(ctx, child, path + "/" + std::to_string(i), child_input);
            if (net->type() == NT_SERIES) {
                child_input = child->OutputShape(child_input);
            }
        }
    }
}

static bool WriteModels(const char *output_dir, int count, char **paths) {
    std::string file = std::string(output_dir) + "/network-models.txt";
    std::ofstream out(file);
    if (!out) {
        std::cerr << "Cannot write " << file << '\n';
        return false;
    }
    for (int model = 0; model < count; ++model) {
        const char *path = paths[model];
        TessdataManager mgr;
        if (!mgr.Init(path)) {
            std::cerr << "FAIL: cannot read " << path << '\n';
            return false;
        }
        TFile fp;
        if (!mgr.GetComponent(TESSDATA_LSTM, &fp)) {
            std::cerr << "FAIL: no lstm component in " << path << '\n';
            return false;
        }
        std::unique_ptr<Network> network(Network::CreateFromFile(&fp));
        if (network == nullptr) {
            std::cerr << "FAIL: cannot load the network of " << path << '\n';
            return false;
        }
        // The label is the path below "models/" (tessdata_fast/eng.traineddata).
        std::string label(path);
        size_t pos = label.rfind("models/");
        if (pos != std::string::npos) {
            label = label.substr(pos + 7);
        }
        out << "MODEL " << model << ' ' << label << '\n';
        // lstmrecognizer.cpp DeSerialize: the charsets are inline only if the manager has
        // no recoder or no unicharset component.
        bool include_charsets =
            !mgr.IsComponentAvailable(TESSDATA_LSTM_RECODER) || !mgr.IsComponentAvailable(TESSDATA_LSTM_UNICHARSET);
        if (include_charsets) {
            // Not expected for the corpus models: the unicharset would have to be read here.
            out << "HEADER 1\n";
        } else {
            std::string network_str;
            int32_t training_flags = 0;
            int32_t training_iteration = 0;
            int32_t sample_iteration = 0;
            int32_t null_char = 0;
            float adam_beta = 0.0f;
            float learning_rate = 0.0f;
            float momentum = 0.0f;
            if (!fp.DeSerialize(network_str) || !fp.DeSerialize(&training_flags) ||
                !fp.DeSerialize(&training_iteration) || !fp.DeSerialize(&sample_iteration) ||
                !fp.DeSerialize(&null_char) || !fp.DeSerialize(&adam_beta) || !fp.DeSerialize(&learning_rate) ||
                !fp.DeSerialize(&momentum)) {
                std::cerr << "FAIL: cannot read the recognizer header of " << path << '\n';
                return false;
            }
            out << "HEADER 0 " << Hex(network_str) << ' ' << training_flags << ' ' << training_iteration << ' '
                << sample_iteration << ' ' << null_char << ' ' << Bits(adam_beta) << ' ' << Bits(learning_rate)
                << ' ' << Bits(momentum) << ' ' << fp.RemainingBytes() << '\n';
        }
        Context ctx{out, 0};
        Walk(ctx, network.get(), "root", network->InputShape());
        out << "END " << model << ' ' << ctx.count << '\n';
    }
    return true;
}

// === Synthetic networks, built with the upstream constructors. ===

static TRand randomizer;

// Initializes the weights of a freshly built network (InitWeights sets num_weights_ of
// every layer and of the containers) and freezes it like a recognition model.
static Network *Finish(Network *net, bool training = false, uint32_t flags = 0) {
    net->SetNetworkFlags(flags);
    net->InitWeights(0.1f, &randomizer);
    if (!training) {
        net->SetEnableTraining(TS_DISABLED);
    }
    return net;
}

static Network *Lstm(const char *name, int ni, int ns, int no, bool two_d, NetworkType type) {
    return new LSTM(name, ni, ns, no, two_d, type);
}

static Network *Fc(const char *name, int ni, int no, NetworkType type) {
    return new FullyConnected(name, ni, no, type);
}

static Plumbing *Stack(Plumbing *plumbing, std::initializer_list<Network *> children) {
    for (Network *child : children) {
        plumbing->AddToStack(child);
    }
    return plumbing;
}

static Network *Rev(const char *name, NetworkType type, Network *child) {
    auto *reversed = new Reversed(name, type);
    reversed->AddToStack(child);
    return reversed;
}

struct Synthetic {
    const char *name;
    Network *net;
};

static std::vector<Synthetic> BuildSynthetic() {
    std::vector<Synthetic> nets;
    StaticShape in_shape;
    in_shape.SetShape(1, 36, 0, 1);
    nets.push_back({"input", Finish(new Input("I", in_shape))});
    StaticShape flat_shape;
    flat_shape.SetShape(1, 1, 0, 3);
    nets.push_back({"input_flat", Finish(new Input("I", flat_shape))});
    nets.push_back({"convolve", Finish(new Convolve("C", 3, 1, 1))});
    nets.push_back({"convolve_wide", Finish(new Convolve("C", 2, 2, 0))});
    nets.push_back({"maxpool", Finish(new Maxpool("M", 16, 3, 2))});
    nets.push_back({"reconfig", Finish(new Reconfig("S", 4, 3, 2))});
    nets.push_back({"dropout_half", Finish(new Dropout("D", 8, 0.5f))});
    nets.push_back({"dropout_dim", Finish(new Dropout("D", 8, 0.1f, 1))});
    nets.push_back({"dropout_third", Finish(new Dropout("D", 8, 1.0f / 3.0f, 2))});
    nets.push_back({"dropout_zero", Finish(new Dropout("D", 8, 0.0f))});
    nets.push_back({"dropout_tiny", Finish(new Dropout("D", 8, 1e-5f))});
    nets.push_back({"dropout_tenth_e", Finish(new Dropout("D", 8, 0.00012345f, 2))});
    nets.push_back({"fc_tanh", Finish(Fc("F", 4, 5, NT_TANH))});
    nets.push_back({"fc_logistic", Finish(Fc("F", 4, 5, NT_LOGISTIC))});
    nets.push_back({"fc_relu", Finish(Fc("F", 4, 5, NT_RELU))});
    nets.push_back({"fc_linear", Finish(Fc("F", 4, 5, NT_LINEAR))});
    nets.push_back({"fc_posclip", Finish(Fc("F", 4, 5, NT_POSCLIP))});
    nets.push_back({"fc_symclip", Finish(Fc("F", 4, 5, NT_SYMCLIP))});
    nets.push_back({"fc_softmax", Finish(Fc("F", 4, 5, NT_SOFTMAX))});
    nets.push_back({"fc_softmax_no_ctc", Finish(Fc("F", 4, 5, NT_SOFTMAX_NO_CTC))});
    nets.push_back({"fc_int", Finish(Fc("F", 6, 3, NT_SOFTMAX))});
    nets.back().net->ConvertToInt();
    nets.push_back({"lstm", Finish(Lstm("L", 6, 4, 4, false, NT_LSTM))});
    nets.push_back({"lstm_summary", Finish(Lstm("L", 6, 4, 4, false, NT_LSTM_SUMMARY))});
    nets.push_back({"lstm_softmax", Finish(Lstm("L", 6, 4, 7, false, NT_LSTM_SOFTMAX))});
    nets.push_back({"lstm_encoded", Finish(Lstm("L", 6, 4, 7, false, NT_LSTM_SOFTMAX_ENCODED))});
    nets.push_back({"lstm_encoded_pow2", Finish(Lstm("L", 6, 4, 8, false, NT_LSTM_SOFTMAX_ENCODED))});
    nets.push_back({"lstm_2d", Finish(Lstm("L", 6, 4, 4, true, NT_LSTM))});
    nets.push_back({"lstm_int", Finish(Lstm("L", 6, 4, 4, false, NT_LSTM))});
    nets.back().net->ConvertToInt();
    nets.push_back({"lstm_softmax_int", Finish(Lstm("L", 6, 4, 7, false, NT_LSTM_SOFTMAX))});
    nets.back().net->ConvertToInt();
    nets.push_back({"lstm_2d_int", Finish(Lstm("L", 6, 4, 4, true, NT_LSTM))});
    nets.back().net->ConvertToInt();

    nets.push_back({"series", Finish(Stack(new Series("S"), {new Input("I", in_shape), new Convolve("C", 1, 1, 1),
                                                             new Maxpool("M", 9, 3, 3), Lstm("L", 9, 4, 4, false, NT_LSTM),
                                                             Fc("F", 4, 5, NT_SOFTMAX)}))});
    nets.push_back({"series_reconfig", Finish(Stack(new Series("S"), {new Reconfig("R", 2, 3, 1), new Reconfig("R", 6, 1, 2),
                                                                      Fc("F", 12, 3, NT_TANH)}))});
    nets.push_back({"series_dropout", Finish(Stack(new Series("S"), {Fc("F", 4, 6, NT_RELU), new Dropout("D", 6, 0.25f),
                                                                     Fc("F", 6, 2, NT_SOFTMAX_NO_CTC)}))});
    nets.push_back({"parallel_plain", Finish(Stack(new Parallel("P", NT_PARALLEL), {Fc("F", 4, 3, NT_TANH), Fc("F", 4, 2, NT_RELU)}))});
    nets.push_back({"replicated", Finish(Stack(new Parallel("R", NT_REPLICATED),
                                               {new Convolve("C", 2, 1, 0), new Convolve("C", 2, 1, 0), new Convolve("C", 2, 1, 0)}))});
    nets.push_back({"par_rl", Finish(Stack(new Parallel("B", NT_PAR_RL_LSTM),
                                           {Lstm("L", 5, 3, 3, false, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 5, 3, 3, false, NT_LSTM))}))});
    nets.push_back({"par_rl_summary", Finish(Stack(new Parallel("B", NT_PAR_RL_LSTM),
                                                   {Lstm("L", 5, 3, 3, false, NT_LSTM_SUMMARY),
                                                    Rev("Rx", NT_XREVERSED, Lstm("L", 5, 3, 3, false, NT_LSTM_SUMMARY))}))});
    nets.push_back({"par_ud", Finish(Stack(new Parallel("U", NT_PAR_UD_LSTM),
                                           {Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 5, 3, 3, false, NT_LSTM)),
                                            Rev("Txy", NT_XYTRANSPOSE, Rev("Rx", NT_XREVERSED, Lstm("L", 5, 3, 3, false, NT_LSTM)))}))});
    nets.push_back({"par_2d", Finish(Stack(new Parallel("2", NT_PAR_2D_LSTM),
                                           {Lstm("L", 5, 2, 2, true, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 5, 2, 2, true, NT_LSTM)),
                                            Rev("Ry", NT_YREVERSED, Lstm("L", 5, 2, 2, true, NT_LSTM)),
                                            Rev("Ry", NT_YREVERSED, Rev("Rx", NT_XREVERSED, Lstm("L", 5, 2, 2, true, NT_LSTM)))}))});
    nets.push_back({"reversed_x", Finish(Rev("Rx", NT_XREVERSED, Lstm("L", 5, 3, 3, false, NT_LSTM)))});
    nets.push_back({"reversed_y", Finish(Rev("Ry", NT_YREVERSED, Lstm("L", 5, 3, 3, false, NT_LSTM)))});
    nets.push_back({"transposed", Finish(Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 5, 3, 3, false, NT_LSTM)))});
    nets.push_back({"transposed_reversed", Finish(Rev("Txy", NT_XYTRANSPOSE, Rev("Rx", NT_XREVERSED, Lstm("L", 5, 3, 3, false, NT_LSTM))))});
    nets.push_back({"reversed_summary", Finish(Rev("Rx", NT_XREVERSED, Lstm("L", 5, 3, 3, false, NT_LSTM_SUMMARY)))});
    nets.push_back({"reversed_convolve", Finish(Rev("Rx", NT_XREVERSED, new Convolve("C", 2, 1, 1)))});
    nets.push_back({"transposed_series", Finish(Rev("Txy", NT_XYTRANSPOSE, Stack(new Series("S"), {Fc("F", 2, 3, NT_TANH), Fc("F", 3, 2, NT_RELU)})))});
    nets.push_back({"vgsl_like", Finish(Stack(new Series("S"),
                                              {new Input("I", in_shape), new Convolve("C", 1, 1, 1), Fc("F", 9, 16, NT_TANH),
                                               new Maxpool("M", 16, 3, 3),
                                               Stack(new Parallel("B", NT_PAR_RL_LSTM),
                                                     {Lstm("L", 16, 8, 8, false, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 16, 8, 8, false, NT_LSTM))}),
                                               Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 16, 6, 6, false, NT_LSTM_SUMMARY)),
                                               Lstm("L", 6, 5, 5, false, NT_LSTM), Fc("F", 5, 11, NT_SOFTMAX)}))});
    nets.push_back({"int_series", Finish(Stack(new Series("S"), {Lstm("L", 6, 4, 4, false, NT_LSTM), Fc("F", 4, 5, NT_SOFTMAX)}))});
    nets.back().net->ConvertToInt();
    nets.push_back({"training_series", Finish(Stack(new Series("S"), {Lstm("L", 6, 4, 4, false, NT_LSTM), Fc("F", 4, 5, NT_SOFTMAX)}), true)});
    nets.push_back({"adam_series", Finish(Stack(new Series("S"), {Lstm("L", 6, 4, 4, false, NT_LSTM), Fc("F", 4, 5, NT_SOFTMAX)}), true, NF_ADAM)});
    nets.push_back({"adam_frozen", Finish(Stack(new Series("S"), {Lstm("L", 6, 4, 4, false, NT_LSTM), Fc("F", 4, 5, NT_SOFTMAX)}), false, NF_ADAM)});
    {
        auto *series = Stack(new Series("S"), {Fc("F", 4, 6, NT_RELU), Fc("F", 6, 2, NT_SOFTMAX)});
        Finish(series, false, NF_LAYER_SPECIFIC_LR);
        series->learning_rates_ = {0.001f, 0.0025f};
        nets.push_back({"layer_lr", series});
    }
    {
        auto *inner = Stack(new Series("S"), {Fc("F", 4, 6, NT_RELU), Fc("F", 6, 2, NT_SOFTMAX)});
        auto *outer = Stack(new Series("O"), {Fc("F", 3, 4, NT_TANH), inner});
        Finish(outer, true, NF_LAYER_SPECIFIC_LR | NF_ADAM);
        outer->learning_rates_ = {0.5f, 0.25f};
        inner->learning_rates_ = {0.125f};
        nets.push_back({"layer_lr_nested", outer});
    }
    return nets;
}

static bool WriteSynthetic(const char *output_dir) {
    std::string index_file = std::string(output_dir) + "/network-synthetic.txt";
    std::ofstream out(index_file);
    if (!out) {
        std::cerr << "Cannot write " << index_file << '\n';
        return false;
    }
    randomizer.set_seed(0x5A17);
    std::vector<Synthetic> nets = BuildSynthetic();
    for (const Synthetic &item : nets) {
        std::vector<char> data;
        TFile fp;
        fp.OpenWrite(&data);
        if (!item.net->Serialize(&fp)) {
            std::cerr << "FAIL: cannot serialize " << item.name << '\n';
            return false;
        }
        std::string file = std::string("synthetic/") + item.name + ".bin";
        std::ofstream bin(std::string(output_dir) + "/" + file, std::ios::binary);
        if (!bin) {
            std::cerr << "Cannot write " << file << '\n';
            return false;
        }
        bin.write(data.data(), static_cast<std::streamsize>(data.size()));
        bin.close();
        // The reference walk is of the reloaded network, as the managed side sees it.
        TFile reader;
        reader.Open(data.data(), data.size());
        std::unique_ptr<Network> reloaded(Network::CreateFromFile(&reader));
        if (reloaded == nullptr) {
            std::cerr << "FAIL: cannot reload " << item.name << '\n';
            return false;
        }
        if (reader.RemainingBytes() != 0) {
            std::cerr << "FAIL: " << item.name << " left " << reader.RemainingBytes() << " bytes\n";
            return false;
        }
        out << "NET " << item.name << ' ' << file << ' ' << data.size() << '\n';
        Context ctx{out, 0};
        Walk(ctx, reloaded.get(), "root", reloaded->InputShape());
        out << "END " << item.name << ' ' << ctx.count << '\n';
        delete item.net;
    }
    return true;
}

int main(int argc, char **argv) {
    if (argc < 2) {
        std::cerr << "Usage: graph-harness output-dir model.traineddata...\n";
        return 2;
    }
    SIMDDetect::Update();
    if (IntSimdMatrix::intSimdMatrix != nullptr) {
        std::cerr << "FAIL: a SIMD int matrix is active, the reference must be generic\n";
        return 1;
    }
    if (!WriteModels(argv[1], argc - 2, argv + 2)) {
        return 1;
    }
    if (!WriteSynthetic(argv[1])) {
        return 1;
    }
    return 0;
}
