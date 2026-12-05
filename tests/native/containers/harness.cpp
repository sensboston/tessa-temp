// Native differential reference for the M0.7 containers and helpers.
#include "helpers.h"
#include "kdpair.h"
#include "genericheap.h"
#include "sorthelper.h"
#include "genericvector.h"

#include <cstdint>
#include <cstdlib>
#include <iomanip>
#include <iostream>
#include <limits>
#include <vector>

using namespace tesseract;

static uint32_t Next(uint64_t &state) {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<uint32_t>(state >> 33);
}

template <typename Key>
static void DumpHeap(int scenario, char kind, int step, int operation, Key argument, int data,
                     const GenericHeap<KDPairInc<Key, int>> &heap) {
    std::cout << "H " << scenario << ' ' << kind << ' ' << step << ' ' << operation << ' '
              << argument << ' ' << data << ' ' << heap.size();
    for (int i = 0; i < heap.size(); ++i) {
        std::cout << ' ' << heap.get(i).key() << ':' << heap.get(i).data();
    }
    std::cout << '\n';
}

template <typename Key>
static void HeapScenarios(char kind, int count) {
    for (int scenario = 0; scenario < count; ++scenario) {
        GenericHeap<KDPairInc<Key, int>> heap;
        uint64_t state = UINT64_C(0x91E10DA5C79E7B1D) + static_cast<uint64_t>(scenario) * 0x9E3779B97F4A7C15ULL;
        int next_data = 0;
        const int operations = 65 + scenario % 37;
        for (int step = 0; step < operations; ++step) {
            uint32_t choice = Next(state) % 100;
            int op;
            Key argument{};
            int data = -1;
            if (heap.empty() || (choice < 43 && heap.size() < 48)) {
                Key key;
                if constexpr (std::is_same<Key, int>::value) {
                    key = static_cast<int>(Next(state) % 7) - 3;
                } else {
                    key = static_cast<double>(static_cast<int>(Next(state) % 7) - 3) / 2.0;
                }
                data = next_data++;
                argument = key;
                KDPairInc<Key, int> pair(key, data);
                heap.Push(&pair);
                op = 0;
            } else if (choice < 68) {
                heap.Pop(nullptr);
                op = 1;
            } else if (choice < 87) {
                heap.PopWorst(nullptr);
                op = 2;
            } else {
                int index = static_cast<int>(Next(state) % heap.size());
                Key key;
                if constexpr (std::is_same<Key, int>::value) {
                    key = static_cast<int>(Next(state) % 7) - 3;
                } else {
                    key = static_cast<double>(static_cast<int>(Next(state) % 7) - 3) / 2.0;
                }
                heap.heap()[index].key() = key;
                heap.Reshuffle(KDPairInc<Key, int>::RecastDataPointer(&heap.heap()[index].data()));
                argument = key;
                data = index;
                op = 3;
            }
            DumpHeap(scenario, kind, step, op, argument, data, heap);
        }
    }
}

static void Helpers() {
    const double values[] = {-2.5, -1.5, -0.5, 0.0, 0.5, 1.5, 2.5, 2147483000.0, -2147483000.0};
    for (double value : values) {
        std::cout << "R D " << std::setprecision(17) << value << ' ' << IntCastRounded(value) << '\n';
        float f = static_cast<float>(value);
        if (f >= static_cast<float>(INT_MAX) || f <= static_cast<float>(INT_MIN)) {
            f = value > 0 ? 2000000000.0F : -2000000000.0F;
        }
        std::cout << "R F " << std::setprecision(9) << f << ' ' << IntCastRounded(f) << '\n';
    }
    const int clips[][3] = {{-9, -4, 7}, {-4, -4, 7}, {0, -4, 7}, {7, -4, 7}, {10, -4, 7}};
    for (const auto &v : clips) {
        std::cout << "C I " << v[0] << ' ' << v[1] << ' ' << v[2] << ' ' << ClipToRange(v[0], v[1], v[2]) << '\n';
    }
    const double clip_values[] = {-2.5, -1.5, -0.5, 0.5, 1.5, 2.5};
    for (double value : clip_values) {
        std::cout << "C F " << value << " -1.5 1.5 " << ClipToRange(value, -1.5, 1.5) << '\n';
    }
    int lower = 0;
    int upper = 10;
    UpdateRange(-3, &lower, &upper);
    UpdateRange(14, &lower, &upper);
    UpdateRange(-5, 20, &lower, &upper);
    std::cout << "U " << lower << ' ' << upper << '\n';
    const int divisions[][2] = {{1, 3}, {0, 3}, {-1, 3}, {-2, 3}, {-3, 3}, {-4, 3}, {5, -2}, {-5, -2}, {2147483000, 3}, {-2147483000, 3}};
    for (const auto &v : divisions) {
        std::cout << "D " << v[0] << ' ' << v[1] << ' ' << DivRounded(v[0], v[1]) << '\n';
    }
    const int modulos[][2] = {{0, 7}, {1, 7}, {-1, 7}, {-8, 7}, {-14, 7}, {14, 7}, {2147483000, 97}, {-2147483000, 97}};
    for (const auto &v : modulos) {
        std::cout << "M " << v[0] << ' ' << v[1] << ' ' << Modulo(v[0], v[1]) << '\n';
    }
}

static void RandomValues() {
    for (uint64_t seed = 0; seed < 20; ++seed) {
        TRand random;
        random.set_seed(seed);
        for (int index = 0; index < 1000; ++index) {
            double range = 0.25 + (index % 17) * 0.125;
            std::cout << "T " << seed << ' ' << index << ' ' << random.IntRand() << ' '
                      << std::setprecision(17) << random.SignedRand(range) << ' ' << random.UnsignedRand(range) << '\n';
        }
    }
}

static void SortCases() {
    const int inputs[][12] = {{4, 1, 4, 2, 1, 4, 3, 2, 3, 3, 0, 0},
                              {-3, -3, 2, 2, 2, 1, 1, 0, 0, 0, 0, 0},
                              {7, 7, 7, 6, 6, 5, 5, 5, 5, 4, 4, 3}};
    for (int c = 0; c < 3; ++c) {
        SortHelper<int> helper(12);
        std::vector<SortHelper<int>::SortPair<int>> pairs;
        for (int v : inputs[c]) {
            helper.Add(v, 1);
            auto found = std::find_if(pairs.begin(), pairs.end(), [v](const auto &pair) { return pair.value == v; });
            if (found == pairs.end()) pairs.push_back({v, 1});
            else ++found->count;
        }
        int max_value = 0;
        int max_count = helper.MaxCount(&max_value);
        std::cout << "S " << c << " M " << max_count << ' ' << max_value << '\n';
        // Tesseract 5.5.5 sorthelper.h calls vector::sort, which does not compile for
        // its std::vector member. Exercise its native qsort comparators directly here.
        auto by_count = pairs;
        std::qsort(by_count.data(), by_count.size(), sizeof(by_count[0]), &SortHelper<int>::SortPairsByCount);
        std::cout << "S " << c << " C " << by_count.size();
        for (const auto &p : by_count) std::cout << ' ' << p.value << ':' << p.count;
        std::cout << '\n';
        auto by_value = pairs;
        std::qsort(by_value.data(), by_value.size(), sizeof(by_value[0]), &SortHelper<int>::SortPairsByValue);
        std::cout << "S " << c << " V " << by_value.size();
        for (const auto &p : by_value) std::cout << ' ' << p.value << ':' << p.count;
        std::cout << '\n';
    }
}

int main(int argc, char **argv) {
    if (argc != 2) {
        std::cerr << "Usage: containers-harness output-file\n";
        return 2;
    }
    std::freopen(argv[1], "w", stdout);
    std::cout << std::setprecision(17);
    HeapScenarios<int>('I', 2048);
    HeapScenarios<double>('F', 2048);
    Helpers();
    RandomValues();
    SortCases();
    std::cout.flush();
    return std::cout ? 0 : 1;
}
