// Native reference for StdAlgorithms. All sorting is done by the system libraries.
#include <algorithm>
#include <cstdint>
#include <cstdlib>
#include <fstream>
#include <gnu/libc-version.h>
#include <iostream>
#include <numeric>
#include <vector>

struct Item {
    int key;
    int id;
};
struct Item16 {
    int key;
    int id;
    std::uint64_t extra;
};
struct Item24 {
    int key;
    int id;
    std::uint64_t extra[2];
};
struct Item40 {
    int key;
    int id;
    std::uint64_t extra[4];
};

static_assert(sizeof(Item) == 8 && sizeof(Item16) == 16 && sizeof(Item24) == 24 && sizeof(Item40) == 40);

static std::uint32_t next(std::uint64_t &state) {
    state = state * UINT64_C(6364136223846793005) + UINT64_C(1442695040888963407);
    return static_cast<std::uint32_t>(state >> 33);
}

static std::vector<Item> make_input(int n, int range, int shape, std::uint64_t seed) {
    std::vector<int> keys(n);
    for (int i = 0; i < n; ++i) {
        switch (shape) {
        case 0: keys[i] = static_cast<int>(next(seed) % range); break;
        case 1: keys[i] = static_cast<int>((static_cast<std::int64_t>(i) * range) / n); break;
        case 2: keys[i] = static_cast<int>((static_cast<std::int64_t>(n - 1 - i) * range) / n); break;
        case 3: keys[i] = i % range; break;
        case 4: keys[i] = std::min(i, n - 1 - i) % range; break;
        default: {
            // Musser's median-of-three killer, extended to odd and non-multiple-of-four sizes.
            int half = (n + 1) / 2;
            int odd_count = (half + 1) / 2;
            int value;
            if (i < 2 * odd_count && i < n)
                value = (i % 2 == 0) ? 2 * (i / 2) : half + 2 * (i / 2);
            else
                value = 2 * (i - 2 * odd_count) + 1;
            keys[i] = value % range;
            break;
        }
        }
    }
    std::vector<Item> result;
    result.reserve(n);
    for (int i = 0; i < n; ++i) result.push_back({keys[i], i});
    return result;
}

static int cmp_item(const void *a, const void *b) {
    int x = static_cast<const Item *>(a)->key;
    int y = static_cast<const Item *>(b)->key;
    return (x > y) - (x < y);
}
static int cmp_4(const void *a, const void *b) {
    auto x = *static_cast<const std::uint32_t *>(a) >> 16;
    auto y = *static_cast<const std::uint32_t *>(b) >> 16;
    return (x > y) - (x < y);
}
template<class T> static int cmp_sized(const void *a, const void *b) {
    int x = static_cast<const T *>(a)->key;
    int y = static_cast<const T *>(b)->key;
    return (x > y) - (x < y);
}

template<class T> static void qsort_sized(const std::vector<Item> &input, std::vector<int> &ids) {
    std::vector<T> values(input.size());
    for (std::size_t i = 0; i < input.size(); ++i) {
        values[i].key = input[i].key;
        values[i].id = input[i].id;
    }
    std::qsort(values.data(), values.size(), sizeof(T), cmp_sized<T>);
    for (const auto &x : values) ids.push_back(x.id);
}

// McIlroy's antiqsort assigns ranks while the real library compares indices.
// The remaining gas values stay equal; a second run sorts the resulting fixed keys.
struct Adversary {
    std::vector<int> keys;
    int gas;
    int next_rank = 0;
    int candidate = 0;

    explicit Adversary(int n) : keys(n, n - 1), gas(n - 1) {}
    bool less(int x, int y) {
        if (keys[x] == gas && keys[y] == gas) {
            if (x == candidate) keys[x] = next_rank++;
            else keys[y] = next_rank++;
        }
        if (keys[x] == gas) candidate = x;
        else if (keys[y] == gas) candidate = y;
        return keys[x] < keys[y];
    }
};

static void adversary_case(std::ostream &out, int n, int nth) {
    if (n == 0) return;
    Adversary adversary(n);
    std::vector<int> indices(n);
    std::iota(indices.begin(), indices.end(), 0);
    auto compare = [&adversary](int a, int b) { return adversary.less(a, b); };
    if (nth < 0) std::sort(indices.begin(), indices.end(), compare);
    else std::nth_element(indices.begin(), indices.begin() + nth, indices.end(), compare);

    std::vector<Item> values;
    values.reserve(n);
    for (int i = 0; i < n; ++i) values.push_back({adversary.keys[i], i});
    auto less = [](const Item &a, const Item &b) { return a.key < b.key; };
    out << "K " << n << ' ' << nth;
    for (const auto &value : values) out << ' ' << value.key;
    out << '\n';
    if (nth < 0) std::sort(values.begin(), values.end(), less);
    else std::nth_element(values.begin(), values.begin() + nth, values.end(), less);
    out << "R " << n << ' ' << nth;
    for (const auto &value : values) out << ' ' << value.id;
    out << '\n';
}

static void emit(std::ostream &out, char algorithm, int n, int range, int shape,
                 int seed, int nth, int size, const std::vector<int> &ids) {
    out << algorithm << ' ' << n << ' ' << range << ' ' << shape << ' ' << seed << ' '
        << nth << ' ' << size;
    for (int id : ids) out << ' ' << id;
    out << '\n';
}

int main(int argc, char **argv) {
    if (argc != 2) {
        std::cerr << "Usage: harness OUTPUT\n";
        return 1;
    }
    std::ofstream out(argv[1]);
    if (!out) return 1;
    out << "V " << __VERSION__ << " | " << gnu_get_libc_version() << '\n';
    const int sizes[] = {0, 1, 2, 3, 4, 5, 15, 16, 17, 18, 31, 32, 33, 64, 100, 257, 1000, 5000};
    auto less = [](const Item &a, const Item &b) { return a.key < b.key; };
    for (int n : sizes) {
        const int ranges[] = {1, 2, 3, 10, std::max(1, n / 4), std::max(1, n)};
        for (int range : ranges) for (int shape = 0; shape < 6; ++shape) for (int seed = 1; seed <= 5; ++seed) {
            auto input = make_input(n, range, shape, seed);
            for (char algo : {'S', 'N', 'T', 'Q'}) {
                if (shape == 5 && (algo == 'T' || algo == 'Q')) continue;
                if (algo == 'N') {
                    if (!n) {
                        emit(out, algo, n, range, shape, seed, 0, 8, {});
                        continue;
                    }
                    std::uint64_t state = seed;
                    const int nths[] = {0, n / 2, n - 1, static_cast<int>(next(state) % n)};
                    for (int nth : nths) {
                        auto values = input;
                        std::nth_element(values.begin(), values.begin() + nth, values.end(), less);
                        std::vector<int> ids;
                        for (const auto &x : values) ids.push_back(x.id);
                        emit(out, algo, n, range, shape, seed, nth, 8, ids);
                    }
                } else if (algo == 'Q') {
                    for (int size : {4, 8, 16, 24, 40}) {
                        std::vector<int> ids;
                        if (size == 4) {
                            std::vector<std::uint32_t> values;
                            for (const auto &x : input) values.push_back((static_cast<std::uint32_t>(x.key) << 16) | x.id);
                            std::qsort(values.data(), values.size(), sizeof(values[0]), cmp_4);
                            for (auto x : values) ids.push_back(static_cast<int>(x & 0xffff));
                        } else if (size == 8) {
                            auto values = input;
                            std::qsort(values.data(), values.size(), sizeof(Item), cmp_item);
                            for (const auto &x : values) ids.push_back(x.id);
                        } else if (size == 16) qsort_sized<Item16>(input, ids);
                        else if (size == 24) qsort_sized<Item24>(input, ids);
                        else qsort_sized<Item40>(input, ids);
                        emit(out, algo, n, range, shape, seed, -1, size, ids);
                    }
                } else {
                    auto values = input;
                    if (algo == 'S') std::sort(values.begin(), values.end(), less);
                    else std::stable_sort(values.begin(), values.end(), less);
                    std::vector<int> ids;
                    for (const auto &x : values) ids.push_back(x.id);
                    emit(out, algo, n, range, shape, seed, -1, 8, ids);
                }
            }
        }
    }
    for (int n : sizes) {
        adversary_case(out, n, -1);
        if (n) for (int nth : {0, n / 2, n - 1}) adversary_case(out, n, nth);
    }
    if (!out) {
        std::cerr << "Could not write output\n";
        return 1;
    }
}
