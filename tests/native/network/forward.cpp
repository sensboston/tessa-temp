// Native differential reference for M1.6 and M1.7: the inference forward passes of the layers,
// the LSTM layers (every NT_LSTM* type, 1-D and 2-D, int8 and float weights, alone and inside
// Series, Parallel and Reversed) included, as the real upstream 5.5.5 classes run them. Built
// against the unchanged
// network.cpp, plumbing.cpp, series.cpp, parallel.cpp, reversed.cpp, input.cpp, dropout.cpp,
// reconfig.cpp, maxpool.cpp, convolve.cpp, fullyconnected.cpp, lstm.cpp, networkio.cpp, stridemap.cpp, weightmatrix.cpp and functions.cpp, no copies and no
// reimplementations, with -DNDEBUG -O2 -ffp-contract=off -DFAST_FLOAT -fno-access-control
// (the last flag lets the harness call Reversed::ReverseData). The dot products are the
// generic ones: the harness fails if a SIMD int matrix is active.
//
// Usage: forward-harness output-dir
//
// Writes output-dir/forward-synthetic.txt and output-dir/forward/<name>.bin. The networks
// are built with the upstream constructors, initialized with InitWeights, converted to int8
// where the name says so, written with the upstream Serialize and reloaded with
// Network::CreateFromFile, so the native and the managed side run the same bytes. Every
// network is run on several inputs. The format of the text file:
//   NET <name> <file> <byte count>
//   CASE <index> <int input 0|1> <scratch int mode 0|1> <seed> <input shape> <scale>
//   T <path> <mode int8|float32> <width> <features> <batch> <height> <stride width> <hex>
//   ENDCASE <index> <tensor count>
//   ENDNET <name> <case count>
// The input shape is "map:HxW,HxW,..." (one StrideMap entry per image of the batch, the
// ragged batch of NetworkIO::ZeroInvalidElements). A network input always has a stride map
// (Input::PreparePixInput); NetworkIO::Resize2d makes an empty map that Resize(src) cannot
// copy, so it is not used. The height of a line image is 1.
// The first tensor of a case is "input". Then the network is walked, the way the containers
// call their children: the root runs on the input, and after every Forward of a node its
// output is written (path "root", "root/0", ...), then, for a container, its children are
// run in their own right on the input they would get (a Series feeds the output of each
// child to the next, a Parallel gives every child the input, a Reversed gives its child the
// reversed copy of the input). Every node is therefore run by its own real Forward,
// containers recursively. The hex payload is the timestep-major activations: 8 hex digits
// of the IEEE 754 bit pattern per float, 2 per int8. The random number generator of the
// Convolve padding is seeded with <seed> before the case, the same call sequence as in the
// managed test, and the generator that fills the inputs is the LCG of tests/native/stdalgo.
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <fstream>
#include <initializer_list>
#include <iostream>
#include <memory>
#include <string>
#include <utility>
#include <vector>

#include "convolve.h"
#include "dropout.h"
#include "fullyconnected.h"
#include "input.h"
#include "lstm.h"
#include "maxpool.h"
#include "network.h"
#include "networkio.h"
#include "networkscratch.h"
#include "parallel.h"
#include "plumbing.h"
#include "reconfig.h"
#include "reversed.h"
#include "serialis.h"
#include "series.h"
#include "simddetect.h"
#include "static_shape.h"
#include "stridemap.h"

using namespace tesseract;

static TRand randomizer;

// The LCG of tests/native/stdalgo/harness.cpp.
static std::uint32_t Next(std::uint64_t &state) {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<std::uint32_t>(state >> 33);
}

static Network *Finish(Network *net, bool to_int = false) {
    net->SetNetworkFlags(0);
    net->InitWeights(0.5f, &randomizer);
    net->SetEnableTraining(TS_DISABLED);
    if (to_int) {
        net->ConvertToInt();
    }
    return net;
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

enum InputKind {
    kOneImage = 1,   // one 6x9 image
    kRagged = 2,     // a batch of two images, 5x7 and 3x4, padded to 5x7
    kLine = 4,       // one image of height 1
    kSmall = 8,      // one 2x3 image, smaller than the scales and windows
    kAll2d = kOneImage | kRagged | kLine | kSmall,
    // Networks that scale the height or the width down need images at least as large as the
    // scale (Maxpool and Reconfig of a smaller image make an empty map, which upstream never
    // runs): no height 1 line, in some cases no ragged batch.
    kScaled = kOneImage | kRagged | kSmall,
};

struct NetDef {
    std::string name;
    Network *net;
    int ni;            // input depth
    int kinds;         // InputKind mask
    bool accepts_int;  // may run on int8 input (no float weight matrix sees it)
    // May run on float input. An int8 softmax layer that sees float input fails an ASSERT_HOST
    // upstream (FullyConnected::Forward converts the weights only for the other types), and a
    // softmax layer always follows another layer that makes int8 output in a real model.
    bool accepts_float;
};

static Network *Lstm(const char *name, int ni, int ns, int no, bool two_d, NetworkType type) {
    return new LSTM(name, ni, ns, no, two_d, type);
}

// M1.7: the LSTM layers with the upstream constructors. A float LSTM runs on float input only
// and an int8 LSTM (ConvertToInt) on int8 input only: the matrix of the other kind is empty
// upstream. A Series that starts with an int8 FullyConnected accepts float input and hands
// int8 data to the LSTM, as the fast models do.
template <class Add>
static void AddLstmNets(Add &add, const StaticShape &shape) {
    // The five types of the LSTM, float and int8.
    add("lstm_1d", Finish(Lstm("L", 5, 7, 7, false, NT_LSTM)), 5, kAll2d, false);
    add("lstm_1d_int", Finish(Lstm("L", 5, 7, 7, false, NT_LSTM), true), 5, kAll2d, true, false);
    add("lstm_1d_wide", Finish(Lstm("L", 13, 33, 33, false, NT_LSTM)), 13, kAll2d, false);
    add("lstm_1d_wide_int", Finish(Lstm("L", 13, 33, 33, false, NT_LSTM), true), 13, kAll2d, true, false);
    add("lstm_1d_tiny", Finish(Lstm("L", 1, 1, 1, false, NT_LSTM)), 1, kAll2d, false);
    add("lstm_2d", Finish(Lstm("L", 5, 6, 6, true, NT_LSTM)), 5, kAll2d, false);
    add("lstm_2d_int", Finish(Lstm("L", 5, 6, 6, true, NT_LSTM), true), 5, kAll2d, true, false);
    add("lstm_2d_wide", Finish(Lstm("L", 9, 17, 17, true, NT_LSTM)), 9, kAll2d, false);
    add("lstm_summary", Finish(Lstm("L", 5, 7, 7, false, NT_LSTM_SUMMARY)), 5, kAll2d, false);
    add("lstm_summary_int", Finish(Lstm("L", 5, 7, 7, false, NT_LSTM_SUMMARY), true), 5, kAll2d, true, false);
    add("lstm_summary_2d", Finish(Lstm("L", 4, 5, 5, true, NT_LSTM_SUMMARY)), 4, kAll2d, false);
    add("lstm_softmax", Finish(Lstm("L", 5, 7, 11, false, NT_LSTM_SOFTMAX)), 5, kAll2d, false);
    add("lstm_softmax_int", Finish(Lstm("L", 5, 7, 11, false, NT_LSTM_SOFTMAX), true), 5, kAll2d, true, false);
    add("lstm_softmax_wide", Finish(Lstm("L", 11, 29, 41, false, NT_LSTM_SOFTMAX)), 11, kAll2d, false);
    add("lstm_softmax_wide_int", Finish(Lstm("L", 11, 29, 41, false, NT_LSTM_SOFTMAX), true), 11, kAll2d, true,
        false);
    add("lstm_encoded", Finish(Lstm("L", 5, 7, 11, false, NT_LSTM_SOFTMAX_ENCODED)), 5, kAll2d, false);
    add("lstm_encoded_int", Finish(Lstm("L", 5, 7, 11, false, NT_LSTM_SOFTMAX_ENCODED), true), 5, kAll2d, true,
        false);
    add("lstm_encoded_pow2", Finish(Lstm("L", 4, 6, 8, false, NT_LSTM_SOFTMAX_ENCODED)), 4, kAll2d, false);
    add("lstm_encoded_two", Finish(Lstm("L", 4, 6, 2, false, NT_LSTM_SOFTMAX_ENCODED)), 4, kAll2d, false);
    add("lstm_encoded_one", Finish(Lstm("L", 4, 6, 1, false, NT_LSTM_SOFTMAX_ENCODED)), 4, kAll2d, false);
    add("lstm_encoded_wide_int", Finish(Lstm("L", 9, 21, 75, false, NT_LSTM_SOFTMAX_ENCODED), true), 9, kAll2d, true,
        false);

    // LSTM inside Series, Parallel and Reversed.
    add("series_lstm_stack",
        Finish(Stack(new Series("S"), {Fc("F", 4, 6, NT_TANH), Lstm("L", 6, 5, 5, false, NT_LSTM),
                                       Lstm("L", 5, 4, 4, false, NT_LSTM), Fc("F", 4, 3, NT_SOFTMAX)})),
        4, kAll2d, false);
    add("series_lstm_stack_int",
        Finish(Stack(new Series("S"), {Fc("F", 4, 6, NT_TANH), Lstm("L", 6, 5, 5, false, NT_LSTM),
                                       Lstm("L", 5, 4, 4, false, NT_LSTM), Fc("F", 4, 3, NT_SOFTMAX)}),
               true),
        4, kAll2d, true);
    add("series_lstm_summary_softmax",
        Finish(Stack(new Series("S"), {Lstm("L", 4, 5, 5, false, NT_LSTM), Lstm("L", 5, 6, 6, false, NT_LSTM_SUMMARY),
                                       Lstm("L", 6, 4, 9, false, NT_LSTM_SOFTMAX)})),
        4, kAll2d, false);
    add("series_lstm_encoded_after_2d",
        Finish(Stack(new Series("S"), {Lstm("L", 3, 4, 4, true, NT_LSTM), Lstm("L", 4, 5, 6, false, NT_LSTM_SOFTMAX_ENCODED)})),
        3, kAll2d, false);
    add("par_rl_lstm",
        Finish(Stack(new Parallel("B", NT_PAR_RL_LSTM),
                     {Lstm("L", 4, 5, 5, false, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 4, 5, 5, false, NT_LSTM))})),
        4, kAll2d, false);
    add("par_rl_lstm_int",
        Finish(Stack(new Parallel("B", NT_PAR_RL_LSTM),
                     {Lstm("L", 4, 5, 5, false, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 4, 5, 5, false, NT_LSTM))}),
               true),
        4, kAll2d, true, false);
    add("par_rl_summary",
        Finish(Stack(new Parallel("B", NT_PAR_RL_LSTM),
                     {Lstm("L", 4, 5, 5, false, NT_LSTM_SUMMARY),
                      Rev("Rx", NT_XREVERSED, Lstm("L", 4, 5, 5, false, NT_LSTM_SUMMARY))})),
        4, kAll2d, false);
    add("par_ud_lstm",
        Finish(Stack(new Parallel("U", NT_PAR_UD_LSTM),
                     {Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 4, 5, 5, false, NT_LSTM)),
                      Rev("Txy", NT_XYTRANSPOSE, Rev("Rx", NT_XREVERSED, Lstm("L", 4, 5, 5, false, NT_LSTM)))})),
        4, kAll2d, false);
    add("par_ud_lstm_int",
        Finish(Stack(new Parallel("U", NT_PAR_UD_LSTM),
                     {Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 4, 5, 5, false, NT_LSTM)),
                      Rev("Txy", NT_XYTRANSPOSE, Rev("Rx", NT_XREVERSED, Lstm("L", 4, 5, 5, false, NT_LSTM)))}),
               true),
        4, kAll2d, true, false);
    add("par_2d_lstm",
        Finish(Stack(new Parallel("2", NT_PAR_2D_LSTM),
                     {Lstm("L", 4, 3, 3, false, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 4, 3, 3, false, NT_LSTM)),
                      Rev("Ry", NT_YREVERSED, Lstm("L", 4, 3, 3, false, NT_LSTM)),
                      Rev("Ry", NT_YREVERSED, Rev("Rx", NT_XREVERSED, Lstm("L", 4, 3, 3, false, NT_LSTM)))})),
        4, kAll2d, false);
    add("par_2d_lstm_int",
        Finish(Stack(new Parallel("2", NT_PAR_2D_LSTM),
                     {Lstm("L", 4, 3, 3, false, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 4, 3, 3, false, NT_LSTM)),
                      Rev("Ry", NT_YREVERSED, Lstm("L", 4, 3, 3, false, NT_LSTM)),
                      Rev("Ry", NT_YREVERSED, Rev("Rx", NT_XREVERSED, Lstm("L", 4, 3, 3, false, NT_LSTM)))}),
               true),
        4, kAll2d, true, false);
    add("par_2d_lstm_true2d",
        Finish(Stack(new Parallel("2", NT_PAR_2D_LSTM),
                     {Lstm("L", 3, 2, 2, true, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 3, 2, 2, true, NT_LSTM)),
                      Rev("Ry", NT_YREVERSED, Lstm("L", 3, 2, 2, true, NT_LSTM)),
                      Rev("Ry", NT_YREVERSED, Rev("Rx", NT_XREVERSED, Lstm("L", 3, 2, 2, true, NT_LSTM)))})),
        3, kAll2d, false);
    add("reversed_x_lstm", Finish(Rev("Rx", NT_XREVERSED, Lstm("L", 4, 5, 5, false, NT_LSTM))), 4, kAll2d, false);
    add("reversed_y_lstm_2d", Finish(Rev("Ry", NT_YREVERSED, Lstm("L", 4, 5, 5, true, NT_LSTM))), 4, kAll2d, false);
    add("transposed_lstm_summary",
        Finish(Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 4, 5, 5, false, NT_LSTM_SUMMARY))), 4, kAll2d, false);
    add("transposed_lstm_summary_int",
        Finish(Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 4, 5, 5, false, NT_LSTM_SUMMARY)), true), 4, kAll2d, true, false);
    // The shape of a model: Input, Convolve, Maxpool, FullyConnected, bidirectional LSTM,
    // softmax LSTM.
    add("series_lstm_model_like",
        Finish(Stack(new Series("S"),
                     {new Input("I", shape),
                      Stack(new Series("S"), {new Convolve("C", 1, 1, 1), Fc("F", 9, 8, NT_TANH)}),
                      new Maxpool("M", 8, 3, 3), Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 8, 6, 6, false, NT_LSTM_SUMMARY)),
                      Stack(new Parallel("B", NT_PAR_RL_LSTM),
                            {Lstm("L", 6, 5, 5, false, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 6, 5, 5, false, NT_LSTM))}),
                      Lstm("L", 10, 7, 12, false, NT_LSTM_SOFTMAX)})),
        1, kOneImage | kRagged, false);
    add("series_lstm_model_like_int",
        Finish(Stack(new Series("S"),
                     {new Input("I", shape),
                      Stack(new Series("S"), {new Convolve("C", 1, 1, 1), Fc("F", 9, 8, NT_TANH)}),
                      new Maxpool("M", 8, 3, 3), Rev("Txy", NT_XYTRANSPOSE, Lstm("L", 8, 6, 6, false, NT_LSTM_SUMMARY)),
                      Stack(new Parallel("B", NT_PAR_RL_LSTM),
                            {Lstm("L", 6, 5, 5, false, NT_LSTM), Rev("Rx", NT_XREVERSED, Lstm("L", 6, 5, 5, false, NT_LSTM))}),
                      Lstm("L", 10, 7, 12, false, NT_LSTM_SOFTMAX)}),
               true),
        1, kOneImage | kRagged, false);
    // A float input into an int8 first layer, then int8 LSTMs.
    add("series_fc_int_lstm_int",
        Finish(Stack(new Series("S"), {Fc("F", 5, 6, NT_TANH), Lstm("L", 6, 7, 7, false, NT_LSTM),
                                       Lstm("L", 7, 5, 8, false, NT_LSTM_SOFTMAX_ENCODED)}),
               true),
        5, kAll2d, true);
}

static std::vector<NetDef> BuildNets() {
    std::vector<NetDef> nets;
    auto add = [&](const std::string &name, Network *net, int ni, int kinds, bool accepts_int,
                   bool accepts_float = true) {
        nets.push_back({name, net, ni, kinds, accepts_int, accepts_float});
    };
    StaticShape shape;
    shape.SetShape(1, 36, 0, 1);
    add("input", Finish(new Input("I", shape)), 1, kAll2d, true);
    add("convolve_3_1_1", Finish(new Convolve("C", 3, 1, 1)), 3, kAll2d, true);
    add("convolve_wide", Finish(new Convolve("C", 2, 2, 0)), 2, kAll2d, true);
    add("convolve_tall", Finish(new Convolve("C", 1, 0, 2)), 1, kAll2d, true);
    add("convolve_big", Finish(new Convolve("C", 2, 4, 4)), 2, kAll2d, true);
    add("convolve_1_1", Finish(new Convolve("C", 5, 0, 0)), 5, kAll2d, true);
    add("maxpool_3_2", Finish(new Maxpool("M", 5, 3, 2)), 5, kScaled, true);
    add("maxpool_2_2", Finish(new Maxpool("M", 4, 2, 2)), 4, kScaled, true);
    add("maxpool_1_1", Finish(new Maxpool("M", 3, 1, 1)), 3, kAll2d, true);
    add("maxpool_5_3", Finish(new Maxpool("M", 2, 5, 3)), 2, kOneImage, true);
    add("reconfig_2_2", Finish(new Reconfig("S", 3, 2, 2)), 3, kScaled, true);
    add("reconfig_3_2", Finish(new Reconfig("S", 4, 3, 2)), 4, kScaled, true);
    add("reconfig_1_4", Finish(new Reconfig("S", 2, 1, 4)), 2, kOneImage, true);
    add("dropout", Finish(new Dropout("D", 6, 0.5f)), 6, kAll2d, true);
    add("dropout_dim", Finish(new Dropout("D", 6, 0.1f, 2)), 6, kAll2d, true);

    struct Activation {
        const char *name;
        NetworkType type;
    };
    const Activation activations[] = {
        {"tanh", NT_TANH},     {"logistic", NT_LOGISTIC}, {"relu", NT_RELU},
        {"linear", NT_LINEAR}, {"posclip", NT_POSCLIP},   {"symclip", NT_SYMCLIP},
        {"softmax", NT_SOFTMAX}, {"softmax_no_ctc", NT_SOFTMAX_NO_CTC},
    };
    for (const Activation &a : activations) {
        add(std::string("fc_") + a.name, Finish(Fc("F", 9, 6, a.type)), 9, kAll2d, false);
        add(std::string("fc_int_") + a.name, Finish(Fc("F", 9, 6, a.type), true), 9, kAll2d, true,
            a.type != NT_SOFTMAX);
    }
    add("fc_wide", Finish(Fc("F", 40, 17, NT_TANH)), 40, kAll2d, false);
    add("fc_wide_int", Finish(Fc("F", 40, 17, NT_RELU), true), 40, kAll2d, true);
    add("fc_wide_softmax_int", Finish(Fc("F", 37, 23, NT_SOFTMAX), true), 37, kAll2d, true, false);

    add("series_two", Finish(Stack(new Series("S"), {Fc("F", 4, 6, NT_TANH), Fc("F", 6, 3, NT_SOFTMAX)})), 4,
        kAll2d, false);
    add("series_three", Finish(Stack(new Series("S"), {Fc("F", 4, 6, NT_RELU), new Dropout("D", 6, 0.25f),
                                                       Fc("F", 6, 2, NT_SOFTMAX_NO_CTC)})),
        4, kAll2d, false);
    add("series_four", Finish(Stack(new Series("S"), {new Reconfig("R", 2, 3, 1), new Reconfig("R", 6, 1, 2),
                                                      Fc("F", 12, 5, NT_SYMCLIP), Fc("F", 5, 4, NT_LOGISTIC)})),
        2, kScaled, false);
    add("series_five", Finish(Stack(new Series("S"), {Fc("F", 3, 5, NT_TANH), Fc("F", 5, 5, NT_POSCLIP),
                                                      Fc("F", 5, 4, NT_LINEAR), Fc("F", 4, 4, NT_RELU),
                                                      Fc("F", 4, 3, NT_SOFTMAX)})),
        3, kAll2d, false);
    add("series_input_conv_pool_fc",
        Finish(Stack(new Series("S"), {new Input("I", shape), new Convolve("C", 1, 1, 1), new Maxpool("M", 9, 2, 2),
                                       Fc("F", 9, 7, NT_SOFTMAX)})),
        1, kScaled, false);
    add("series_nested", Finish(Stack(new Series("O"), {Fc("F", 3, 4, NT_TANH),
                                                        Stack(new Series("S"), {Fc("F", 4, 6, NT_RELU), Fc("F", 6, 5, NT_TANH)}),
                                                        Fc("F", 5, 3, NT_SOFTMAX)})),
        3, kAll2d, false);
    // The shape of the first layers of the eng models: [Input [C3,3 Ft16] Mp3,3 ... Fc111].
    add("series_model_like_int",
        Finish(Stack(new Series("S"),
                     {new Input("I", shape),
                      Stack(new Series("S"), {new Convolve("C", 1, 1, 1), Fc("F", 9, 16, NT_TANH)}),
                      new Maxpool("M", 16, 3, 3), Fc("F", 16, 11, NT_SOFTMAX)}),
               true),
        1, kOneImage | kRagged, false);
    add("series_model_like_int_in_int",
        Finish(Stack(new Series("S"),
                     {Fc("F", 5, 8, NT_TANH), new Maxpool("M", 8, 2, 1), Fc("F", 8, 7, NT_SOFTMAX)}), true),
        5, kAll2d, true);
    add("series_dropout_int",
        Finish(Stack(new Series("S"), {Fc("F", 4, 6, NT_RELU), new Dropout("D", 6, 0.25f), Fc("F", 6, 2, NT_SOFTMAX)}),
               true),
        4, kAll2d, true);

    add("parallel_plain",
        Finish(Stack(new Parallel("P", NT_PARALLEL), {Fc("F", 4, 3, NT_TANH), Fc("F", 4, 2, NT_RELU)})), 4,
        kAll2d, false);
    add("parallel_three",
        Finish(Stack(new Parallel("P", NT_PARALLEL),
                     {Fc("F", 4, 3, NT_LOGISTIC), new Dropout("D", 4, 0.5f), Fc("F", 4, 1, NT_SYMCLIP)})),
        4, kAll2d, false);
    add("parallel_int",
        Finish(Stack(new Parallel("P", NT_PARALLEL), {Fc("F", 4, 3, NT_TANH), Fc("F", 4, 2, NT_RELU)}), true), 4,
        kAll2d, true);
    add("replicated",
        Finish(Stack(new Parallel("R", NT_REPLICATED),
                     {new Convolve("C", 2, 1, 0), new Convolve("C", 2, 1, 0), new Convolve("C", 2, 1, 0)})),
        2, kAll2d, true);
    add("parallel_conv_dropout",
        Finish(Stack(new Parallel("P", NT_PARALLEL), {new Convolve("C", 2, 1, 1), new Dropout("D", 2, 0.5f)})), 2,
        kAll2d, true);
    add("parallel_series",
        Finish(Stack(new Parallel("P", NT_PARALLEL),
                     {Stack(new Series("S"), {Fc("F", 3, 4, NT_TANH), Fc("F", 4, 2, NT_RELU)}), Fc("F", 3, 5, NT_LINEAR)})),
        3, kAll2d, false);
    add("series_parallel",
        Finish(Stack(new Series("S"),
                     {new Reconfig("R", 2, 2, 2),
                      Stack(new Parallel("P", NT_PARALLEL), {Fc("F", 8, 3, NT_TANH), Fc("F", 8, 3, NT_SOFTMAX)}),
                      Fc("F", 6, 4, NT_SOFTMAX_NO_CTC)})),
        2, kScaled, false);
    // The children of a Parallel must agree on the mode of their output (CopyPacking asserts):
    // an int8 softmax makes float output, the other int8 layers int8 output.
    // The LSTM container forms with children that are not LSTM: Parallel::Forward only
    // looks at the type to select the layout of the children.
    add("par_rl",
        Finish(Stack(new Parallel("B", NT_PAR_RL_LSTM), {Fc("F", 4, 3, NT_TANH), Rev("Rx", NT_XREVERSED, Fc("F", 4, 3, NT_RELU))})),
        4, kAll2d, false);
    add("par_rl_int",
        Finish(Stack(new Parallel("B", NT_PAR_RL_LSTM), {Fc("F", 4, 3, NT_TANH), Rev("Rx", NT_XREVERSED, Fc("F", 4, 3, NT_RELU))}),
               true),
        4, kAll2d, true);
    add("par_ud",
        Finish(Stack(new Parallel("U", NT_PAR_UD_LSTM),
                     {Rev("Txy", NT_XYTRANSPOSE, Fc("F", 4, 3, NT_TANH)),
                      Rev("Txy", NT_XYTRANSPOSE, Rev("Rx", NT_XREVERSED, Fc("F", 4, 3, NT_LOGISTIC)))})),
        4, kAll2d, false);
    add("par_2d",
        Finish(Stack(new Parallel("2", NT_PAR_2D_LSTM),
                     {Fc("F", 4, 2, NT_TANH), Rev("Rx", NT_XREVERSED, Fc("F", 4, 2, NT_RELU)),
                      Rev("Ry", NT_YREVERSED, Fc("F", 4, 2, NT_SYMCLIP)),
                      Rev("Ry", NT_YREVERSED, Rev("Rx", NT_XREVERSED, Fc("F", 4, 2, NT_POSCLIP)))})),
        4, kAll2d, false);
    add("par_2d_int",
        Finish(Stack(new Parallel("2", NT_PAR_2D_LSTM),
                     {Fc("F", 4, 2, NT_TANH), Rev("Rx", NT_XREVERSED, Fc("F", 4, 3, NT_RELU)),
                      Rev("Ry", NT_YREVERSED, Fc("F", 4, 2, NT_LOGISTIC)),
                      Rev("Ry", NT_YREVERSED, Rev("Rx", NT_XREVERSED, Fc("F", 4, 1, NT_LINEAR)))}),
               true),
        4, kAll2d, true);
    add("par_2d_conv",
        Finish(Stack(new Parallel("2", NT_PAR_2D_LSTM),
                     {new Convolve("C", 2, 1, 0), Rev("Rx", NT_XREVERSED, new Convolve("C", 2, 0, 1)),
                      Rev("Ry", NT_YREVERSED, new Dropout("D", 2, 0.25f)),
                      Rev("Txy", NT_XYTRANSPOSE, new Convolve("C", 2, 1, 1))})),
        2, kAll2d, true);

    add("reversed_x_fc", Finish(Rev("Rx", NT_XREVERSED, Fc("F", 4, 3, NT_TANH))), 4, kAll2d, false);
    add("reversed_x_convolve", Finish(Rev("Rx", NT_XREVERSED, new Convolve("C", 2, 1, 1))), 2, kAll2d, true);
    add("reversed_y_fc", Finish(Rev("Ry", NT_YREVERSED, Fc("F", 4, 3, NT_LOGISTIC))), 4, kAll2d, false);
    add("reversed_y_maxpool", Finish(Rev("Ry", NT_YREVERSED, new Maxpool("M", 3, 2, 2))), 3, kScaled, true);
    add("transposed_fc", Finish(Rev("Txy", NT_XYTRANSPOSE, Fc("F", 4, 3, NT_RELU))), 4, kAll2d, false);
    add("transposed_convolve", Finish(Rev("Txy", NT_XYTRANSPOSE, new Convolve("C", 2, 1, 1))), 2, kAll2d, true);
    add("transposed_reconfig", Finish(Rev("Txy", NT_XYTRANSPOSE, new Reconfig("R", 2, 2, 1))), 2, kScaled, true);
    add("transposed_reversed", Finish(Rev("Txy", NT_XYTRANSPOSE, Rev("Rx", NT_XREVERSED, Fc("F", 4, 3, NT_SOFTMAX)))), 4,
        kAll2d, false);
    add("transposed_series",
        Finish(Rev("Txy", NT_XYTRANSPOSE, Stack(new Series("S"), {Fc("F", 2, 3, NT_TANH), Fc("F", 3, 2, NT_RELU)}))), 2,
        kAll2d, false);
    add("reversed_series_int",
        Finish(Rev("Ry", NT_YREVERSED, Stack(new Series("S"), {Fc("F", 2, 3, NT_TANH), Fc("F", 3, 2, NT_SOFTMAX)})),
               true),
        2, kAll2d, true);
    add("series_reversed_chain",
        Finish(Stack(new Series("S"),
                     {Rev("Rx", NT_XREVERSED, new Convolve("C", 2, 1, 0)),
                      Rev("Ry", NT_YREVERSED, Fc("F", 6, 4, NT_TANH)),
                      Rev("Txy", NT_XYTRANSPOSE, new Maxpool("M", 4, 2, 2))})),
        2, kScaled, false);
    AddLstmNets(add, shape);
    return nets;
}

struct Context {
    std::ostream &out;
    NetworkScratch scratch;
    int tensors = 0;
};

static const char *const kDigits = "0123456789abcdef";

static void Record(Context &ctx, const std::string &path, const NetworkIO &io) {
    ctx.tensors++;
    std::string hex;
    for (int t = 0; t < io.Width(); ++t) {
        for (int f = 0; f < io.NumFeatures(); ++f) {
            if (io.int_mode()) {
                auto v = static_cast<uint8_t>(io.i(t)[f]);
                hex += kDigits[v >> 4];
                hex += kDigits[v & 15];
            } else {
                float value = io.f(t)[f];
                uint32_t bits = 0;
                std::memcpy(&bits, &value, sizeof(bits));
                for (int shift = 28; shift >= 0; shift -= 4) {
                    hex += kDigits[(bits >> shift) & 15];
                }
            }
        }
    }
    ctx.out << "T " << path << ' ' << (io.int_mode() ? "int8" : "float32") << ' ' << io.Width() << ' '
            << io.NumFeatures() << ' ' << io.stride_map().Size(FD_BATCH) << ' ' << io.stride_map().Size(FD_HEIGHT)
            << ' ' << io.stride_map().Size(FD_WIDTH) << ' ' << (hex.empty() ? "-" : hex) << '\n';
}

// Runs net on input with its own real Forward, writes the output and then runs the children
// of a container in their own right.
static void Run(Context &ctx, Network *net, const std::string &path, const NetworkIO &input, NetworkIO *output) {
    net->Forward(false, input, nullptr, &ctx.scratch, output);
    Record(ctx, path, *output);
    auto *plumbing = dynamic_cast<Plumbing *>(net);
    if (plumbing == nullptr) {
        return;
    }
    if (net->type() == NT_SERIES) {
        NetworkIO current(input);
        for (size_t i = 0; i < plumbing->stack_.size(); ++i) {
            NetworkIO next;
            Run(ctx, plumbing->stack_[i], path + "/" + std::to_string(i), current, &next);
            current = next;
        }
    } else if (net->type() == NT_XREVERSED || net->type() == NT_YREVERSED || net->type() == NT_XYTRANSPOSE) {
        NetworkIO reversed;
        static_cast<Reversed *>(net)->ReverseData(input, &reversed);
        NetworkIO child_output;
        Run(ctx, plumbing->stack_[0], path + "/0", reversed, &child_output);
    } else {
        for (size_t i = 0; i < plumbing->stack_.size(); ++i) {
            NetworkIO child_output;
            Run(ctx, plumbing->stack_[i], path + "/" + std::to_string(i), input, &child_output);
        }
    }
}

static void MakeInput(NetworkIO *io, int kind, bool int_mode, int depth, float scale, std::uint64_t &lcg,
                      std::string *description) {
    std::vector<std::pair<int, int>> dims;
    if (kind == kOneImage) {
        dims = {{6, 9}};
    } else if (kind == kRagged) {
        dims = {{5, 7}, {3, 4}};
    } else if (kind == kLine) {
        dims = {{1, 13}};
    } else {
        dims = {{2, 3}};
    }
    StrideMap map;
    map.SetStride(dims);
    io->ResizeToMap(int_mode, map, depth);
    *description = "map:";
    for (size_t i = 0; i < dims.size(); ++i) {
        *description += (i ? "," : "") + std::to_string(dims[i].first) + "x" + std::to_string(dims[i].second);
    }
    for (int t = 0; t < io->Width(); ++t) {
        for (int j = 0; j < depth; ++j) {
            if (int_mode) {
                io->i_[t][j] = static_cast<int8_t>(static_cast<int>(Next(lcg) % 255) - 127);
            } else {
                io->f(t)[j] = (static_cast<int>(Next(lcg) % 4001) - 2000) / 1000.0f * scale;
            }
        }
    }
    io->ZeroInvalidElements();
}

static bool WriteAll(const std::string &dir) {
    std::ofstream out(dir + "/forward-synthetic.txt");
    if (!out) {
        std::cerr << "Cannot write forward-synthetic.txt\n";
        return false;
    }
    randomizer.set_seed(0x6F17);
    std::vector<NetDef> nets = BuildNets();
    std::uint64_t lcg = 0x1234567;
    int seed = 1000;
    int total_cases = 0;
    int total_tensors = 0;
    for (const NetDef &def : nets) {
        std::vector<char> data;
        TFile fp;
        fp.OpenWrite(&data);
        if (!def.net->Serialize(&fp)) {
            std::cerr << "FAIL: cannot serialize " << def.name << '\n';
            return false;
        }
        std::string file = "forward/" + def.name + ".bin";
        std::ofstream bin(dir + "/" + file, std::ios::binary);
        if (!bin) {
            std::cerr << "Cannot write " << file << '\n';
            return false;
        }
        bin.write(data.data(), static_cast<std::streamsize>(data.size()));
        bin.close();
        TFile reader;
        reader.Open(data.data(), data.size());
        std::unique_ptr<Network> net(Network::CreateFromFile(&reader));
        if (net == nullptr || reader.RemainingBytes() != 0) {
            std::cerr << "FAIL: cannot reload " << def.name << '\n';
            return false;
        }
        net->SetRandomizer(&randomizer);
        out << "NET " << def.name << ' ' << file << ' ' << data.size() << '\n';
        int cases = 0;
        for (int kind : {kOneImage, kRagged, kLine, kSmall}) {
            if ((def.kinds & kind) == 0) {
                continue;
            }
            for (int variant = 0; variant < 4; ++variant) {
                // 0: float, 1: float scaled up, 2: int8, 3: float with the scratch in int mode.
                bool int_mode = variant == 2;
                if ((int_mode && !def.accepts_int) || (!int_mode && !def.accepts_float)) {
                    continue;
                }
                float scale = variant == 1 ? 8.0f : 1.0f;
                bool scratch_int = variant == 3;
                Context ctx{out, NetworkScratch(), 0};
                ctx.scratch.set_int_mode(scratch_int);
                NetworkIO input;
                std::string description;
                MakeInput(&input, kind, int_mode, def.ni, scale, lcg, &description);
                ++seed;
                out << "CASE " << cases << ' ' << (int_mode ? 1 : 0) << ' ' << (scratch_int ? 1 : 0) << ' ' << seed << ' '
                    << description << ' ' << static_cast<int>(scale) << '\n';
                Record(ctx, "input", input);
                randomizer.set_seed(static_cast<uint64_t>(seed));
                randomizer.IntRand();
                NetworkIO output;
                Run(ctx, net.get(), "root", input, &output);
                out << "ENDCASE " << cases << ' ' << ctx.tensors << '\n';
                total_tensors += ctx.tensors;
                ++cases;
            }
        }
        out << "ENDNET " << def.name << ' ' << cases << '\n';
        total_cases += cases;
        delete def.net;
    }
    std::cerr << nets.size() << " networks, " << total_cases << " cases, " << total_tensors << " tensors\n";
    return true;
}

int main(int argc, char **argv) {
    if (argc != 2) {
        std::cerr << "Usage: forward-harness output-dir\n";
        return 2;
    }
    SIMDDetect::Update();
    if (IntSimdMatrix::intSimdMatrix != nullptr) {
        std::cerr << "FAIL: a SIMD int matrix is active, the reference must be generic\n";
        return 1;
    }
    return WriteAll(argv[1]) ? 0 : 1;
}
