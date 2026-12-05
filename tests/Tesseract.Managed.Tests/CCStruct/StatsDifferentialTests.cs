// Differential test for STATS against the real upstream statistc.cpp (tests/native/stats/harness.cpp).
//
// The harness writes a text line for every operation and query of 4000 random scenarios. This
// test replays the same scenarios (same LCG, same draw order, same guards) on the managed port
// and compares line by line; doubles and floats are compared by their bits. Keep this file in
// step with the harness: any change of the draw order must be made in both.
//
// TESS_STATS_EXPECTED names the harness output. In CI a missing reference is a failure; locally
// the test is skipped.

using System;
using System.Collections.Generic;
using System.IO;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCStruct;

public sealed class StatsDifferentialTests
{
    private static readonly int[] kMins = { 0, 0, -1, 1, -10, 7, -100, 100, -2000, 50000 };
    private static readonly int[] kWidths = { 0, 1, 2, 3, 5, 9, 16, 40, 100, 300 };
    private static readonly double[] kFracs = { 0.0, 0.25, 0.5, 0.75, 1.0, 0.125, 0.875, -0.5, 1.5, 1e-9 };
    private static readonly int[] kModeCounts = { -1, 0, 1, 2, 3, 5, 100 };
    private static readonly int[] kAddCounts = { 0, 1, 1, 1, 2, 2, 3, 5 };
    private static readonly int[] kSmoothFactors = { -1, 0, 1, 2, 3, 5, 7, 12 };
    private static readonly float[] kLowers = { 0.0f, 1.0f, 2.5f, 5.0f, 10.0f, 20.0f };
    private static readonly float[] kUppers = { 0.0f, 1.0f, 3.5f, 8.0f, 30.0f };
    private static readonly float[] kMultiples = { 1.0f, 1.5f, 2.0f, 0.5f, 3.25f, 0.9f };

    private const int kScenarios = 4000;

    private readonly ITestOutputHelper output;

    public StatsDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    private struct Rng
    {
        public ulong State;

        public uint Next()
        {
            State = unchecked(State * 6364136223846793005UL + 1442695040888963407UL);
            return (uint)(State >> 33);
        }

        public uint R(uint n) => Next() % n;

        public int Ri(int n) => (int)(Next() % (uint)n);
    }

    private static string D(double value) => " " + BitConverter.DoubleToInt64Bits(value).ToString("x16");

    private static string F(float value) => " " + BitConverter.SingleToInt32Bits(value).ToString("x8");

    // Mirror of run_scenario in tests/native/stats/harness.cpp.
    private static void RunScenario(int scenario, Action<string> emit)
    {
        Rng g = new Rng { State = unchecked((ulong)(scenario + 1) * 0x9E3779B97F4A7C15UL + 0x1234567UL) };
        g.Next();
        g.Next();

        int PickMin()
        {
            uint k = g.R(11);
            int small = g.Ri(41) - 20;
            return k < 10 ? kMins[k] : small;
        }

        int PickWidth() => kWidths[g.R(10)];

        emit("S " + scenario);
        int kind = g.Ri(5);
        int mn = PickMin();
        int w = PickWidth();
        int mx = mn + w;
        int extra = g.Ri(3);
        STATS st;
        int rmin = 0;
        int rmax = 0;
        bool has = false;
        switch (kind)
        {
            case 0:
                st = new STATS(mn, mx);
                rmin = mn;
                rmax = mx;
                has = true;
                break;
            case 1:
                st = new STATS();
                st.set_range(mn, mx);
                if (w != 0)
                {
                    has = true;
                }
                rmin = mn;
                rmax = mx;
                break;
            case 2:
                st = new STATS();
                break;
            case 3:
                mx = mn - 1 - extra;
                st = new STATS(mn, mx);
                rmin = 0;
                rmax = 1;
                has = true;
                break;
            default:
                st = new STATS();
                st.set_range(mn, mn);
                rmin = mn;
                rmax = mn;
                break;
        }
        emit($"I {kind} {mn} {mx}");

        int[] hotoff = new int[4];
        for (int i = 0; i < 4; ++i)
        {
            hotoff[i] = g.Ri(1000003);
        }

        void Query()
        {
            // The harness reads the private fields; here they are the shadow values, which the
            // harness cross-checks against the real ones through this line.
            emit($"H {(has ? 1 : 0)} {rmin} {rmax} {st.get_total()}");
            string q = $"Q {st.mode()}" + D(st.mean()) + D(st.sd()) + $" {st.min_bucket()} {st.max_bucket()}" +
                       D(st.median());
            emit(q);
            double random_frac = g.R(1001) / 1000.0;
            string l = "L";
            foreach (double frac in kFracs)
            {
                l += D(st.ile(frac));
            }
            l += D(st.ile(random_frac));
            emit(l);
            int mid = rmin + (rmax - rmin) / 2;
            int random_value = rmin - 3 + g.Ri(rmax - rmin + 7);
            int[] values = { rmin - 1, rmin, rmin + 1, mid, rmax - 1, rmax, rmax + 1, random_value };
            string p = "P";
            foreach (int value in values)
            {
                p += " " + st.pile_count(value);
            }
            uint pile_hash = 0;
            for (int v = rmin; v <= rmax; ++v)
            {
                pile_hash = unchecked(pile_hash * 31u + (uint)st.pile_count(v));
            }
            uint min_hash = 0;
            for (int x = rmin - 1; x <= rmax + 1; ++x)
            {
                min_hash = unchecked(min_hash * 3u + (st.local_min(x) ? 1u : 0u));
            }
            emit(p + $" {pile_hash} {min_hash}");
            if (has)
            {
                foreach (int k in kModeCounts)
                {
                    List<KDPairInc<float, int>> modes = new List<KDPairInc<float, int>>();
                    modes.Add(new KDPairInc<float, int>(1.0f, 7));
                    int n = st.top_n_modes(k, modes);
                    string t = $"T {k} {n} {modes.Count}";
                    foreach (KDPairInc<float, int> mode in modes)
                    {
                        t += F(mode.key()) + " " + mode.data();
                    }
                    emit(t);
                }
            }
            if (has && rmax > rmin)
            {
                float lower = kLowers[g.R(6)];
                float upper = kUppers[g.R(5)];
                float multiple = kMultiples[g.R(6)];
                int max_clusters = 1 + g.Ri(6);
                int iterations = 1 + g.Ri(4);
                STATS[] clusters = new STATS[max_clusters + 1];
                for (int i = 0; i <= max_clusters; ++i)
                {
                    clusters[i] = new STATS();
                }
                for (int it = 0; it < iterations; ++it)
                {
                    int ret = st.cluster(lower, upper, multiple, max_clusters, clusters);
                    emit("U " + ret);
                    for (int i = 0; i <= max_clusters; ++i)
                    {
                        uint h = 0;
                        for (int v = rmin; v <= rmax; ++v)
                        {
                            h = unchecked(h * 31u + (uint)clusters[i].pile_count(v));
                        }
                        emit($"V {i} {clusters[i].get_total()} {h} {clusters[i].mode()}" + D(clusters[i].ile(0.5)));
                    }
                    uint again = g.R(3);
                    int value = rmin + g.Ri(rmax - rmin + 1);
                    int count = 1 + g.Ri(3);
                    if (again == 0)
                    {
                        st.add(value, count);
                        emit($"A {value} {count}");
                    }
                }
            }
        }

        int nops = 1 + g.Ri(25);
        for (int op = 0; op < nops; ++op)
        {
            uint t = g.R(100);
            if (t < 55)
            {
                int width1 = rmax - rmin + 1;
                uint sel = g.R(10);
                int hot = hotoff[g.R(4)] % width1;
                int uniform = rmin - 2 + g.Ri(width1 + 4);
                int below = rmin - g.Ri(5);
                int above = rmax + g.Ri(5);
                int value;
                if (sel < 6)
                {
                    value = rmin + hot;
                }
                else if (sel < 8)
                {
                    value = uniform;
                }
                else if (sel == 8)
                {
                    value = below;
                }
                else
                {
                    value = above;
                }
                int count = kAddCounts[g.R(8)];
                uint big = g.R(30);
                int big_count = 1 + g.Ri(20000);
                uint remove = g.R(6);
                int pile = st.pile_count(value);
                int remove_count = -g.Ri(pile + 1);
                if (big == 0)
                {
                    count = big_count;
                }
                if (remove == 0)
                {
                    count = remove_count;
                }
                st.add(value, count);
                emit($"A {value} {count}");
            }
            else if (t < 60)
            {
                st.clear();
                emit("C");
            }
            else if (t < 67)
            {
                uint k = g.R(4);
                int nmn = PickMin();
                int nw = PickWidth();
                int ex = g.Ri(3);
                int nmx = nmn + nw;
                if (k == 0)
                {
                    nmx = nmn + (rmax - rmin);
                }
                else if (k == 2)
                {
                    nmx = nmn - 1 - ex;
                }
                else if (k == 3)
                {
                    nmn = rmin;
                    nmx = rmax;
                }
                bool ok = st.set_range(nmn, nmx);
                if (ok)
                {
                    if (rmax - rmin != nmx - nmn)
                    {
                        has = true;
                    }
                    rmin = nmn;
                    rmax = nmx;
                }
                emit($"R {(ok ? 1 : 0)} {nmn} {nmx}");
            }
            else if (t < 72)
            {
                uint k = g.R(10);
                int entry_count = rmax - rmin + 1;
                int factor = k < 8 ? kSmoothFactors[k] : (k == 8 ? entry_count : 3 * entry_count);
                bool run = factor <= 0 || (long)factor * st.get_total() < (1L << 28);
                if (run)
                {
                    st.smooth(factor);
                }
                emit($"M {factor} {(run ? 1 : 0)}");
            }
            else
            {
                Query();
            }
        }
        Query();
    }

    [Fact]
    public void NativeScenariosMatch()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_STATS_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_STATS_EXPECTED is required in CI.");
            output.WriteLine("TESS_STATS_EXPECTED is not set; native STATS comparison was not run.");
            return;
        }
        using StreamReader expected = new StreamReader(path);
        long lines = 0;
        for (int scenario = 0; scenario < kScenarios; scenario++)
        {
            int current = scenario;
            RunScenario(scenario, line =>
            {
                string? native = expected.ReadLine();
                lines++;
                Assert.True(native == line,
                    $"Scenario {current}, line {lines}: native '{native}', managed '{line}'.");
            });
        }
        Assert.Equal("E " + kScenarios, expected.ReadLine());
        Assert.Null(expected.ReadLine());
        output.WriteLine($"{kScenarios} scenarios, {lines} lines compared.");
    }

    // The generator itself must exercise the interesting paths, so that a harness change cannot
    // silently shrink the coverage of the comparison.
    [Fact]
    public void ScenariosCoverTheInterestingPaths()
    {
        int unallocated = 0;
        int clusterIterations = 0;
        int manyClusters = 0;
        int failedSetRange = 0;
        int smooths = 0;
        int modes = 0;
        for (int scenario = 0; scenario < kScenarios; scenario++)
        {
            RunScenario(scenario, line =>
            {
                if (line.StartsWith("H 0 ", StringComparison.Ordinal))
                {
                    unallocated++;
                }
                else if (line.StartsWith("U ", StringComparison.Ordinal))
                {
                    clusterIterations++;
                    if (int.Parse(line.Substring(2)) >= 3)
                    {
                        manyClusters++;
                    }
                }
                else if (line.StartsWith("R 0 ", StringComparison.Ordinal))
                {
                    failedSetRange++;
                }
                else if (line.StartsWith("M ", StringComparison.Ordinal) && line.EndsWith(" 1", StringComparison.Ordinal))
                {
                    smooths++;
                }
                else if (line.StartsWith("T 3 3 ", StringComparison.Ordinal))
                {
                    modes++;
                }
            });
        }
        Assert.True(unallocated > 1000, $"unallocated {unallocated}");
        Assert.True(clusterIterations > 10000, $"cluster iterations {clusterIterations}");
        Assert.True(manyClusters > 500, $"clusterings with 3 or more clusters {manyClusters}");
        Assert.True(failedSetRange > 500, $"failed set_range {failedSetRange}");
        Assert.True(smooths > 1000, $"smooth runs {smooths}");
        Assert.True(modes > 500, $"top_n_modes with 3 modes {modes}");
    }
}
