// Port of Tesseract 5.5.5 unittest/stats_test.cc, plus checks of the documented behavior of the
// functions that test does not cover. No native reference and no corpus are needed.

using System;
using System.Collections.Generic;
using Tesseract.CCStruct;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCStruct;

public sealed class StatsTests
{
    private static readonly int[] kTestData = { 2, 0, 12, 1, 1, 2, 10, 1, 0, 0, 0, 2, 0, 4, 1, 1 };

    // stats_test.cc: STATSTest::SetUp.
    private static STATS MakeStats()
    {
        STATS stats = new STATS();
        stats.set_range(0, 15);
        for (int i = 0; i < kTestData.Length; ++i)
        {
            stats.add(i, kTestData[i]);
        }
        return stats;
    }

    // gtest EXPECT_FLOAT_EQ: equal within 4 units in the last place.
    private static void ExpectFloatEq(float expected, float actual)
    {
        int a = BitConverter.SingleToInt32Bits(expected);
        int b = BitConverter.SingleToInt32Bits(actual);
        if (a < 0)
        {
            a = int.MinValue - a;
        }
        if (b < 0)
        {
            b = int.MinValue - b;
        }
        Assert.True(Math.Abs((long)a - b) <= 4, $"expected {expected}, actual {actual}");
    }

    // stats_test.cc: TEST_F(STATSTest, BasicStats).
    [Fact]
    public void BasicStats()
    {
        STATS stats = MakeStats();
        Assert.Equal(37, stats.get_total());
        Assert.Equal(2, stats.mode());
        Assert.Equal(12, stats.pile_count(2));
    }

    // stats_test.cc: TEST_F(STATSTest, InitStats).
    [Fact]
    public void InitStats()
    {
        STATS stats = new STATS();
        Assert.Equal(0, stats.get_total());
        Assert.Equal(0, stats.mode());
        Assert.Equal(0, stats.pile_count(2));
    }

    // stats_test.cc: TEST_F(STATSTest, TopNModes).
    [Fact]
    public void TopNModes()
    {
        STATS stats = MakeStats();
        List<KDPairInc<float, int>> modes = new List<KDPairInc<float, int>>();
        int num_modes = stats.top_n_modes(3, modes);
        Assert.Equal(3, num_modes);
        // Mode0 is 12 1 1 = 14 total count with a mean of 2 3/14.
        ExpectFloatEq(2.0f + 3.0f / 14, modes[0].key());
        Assert.Equal(14, modes[0].data());
        // Mode 1 is 2 10 1 = 13 total count with a mean of 5 12/13.
        ExpectFloatEq(5.0f + 12.0f / 13, modes[1].key());
        Assert.Equal(13, modes[1].data());
        // Mode 2 is 4 1 1 = 6 total count with a mean of 13.5.
        ExpectFloatEq(13.5f, modes[2].key());
        Assert.Equal(6, modes[2].data());
    }

    // stats_test.cc: TEST_F(STATSTest, Smooth).
    [Fact]
    public void Smooth()
    {
        int kNumBuckets = kTestData.Length;
        foreach (int factor in new[] { 2, 3, 7, kNumBuckets, 3 * kNumBuckets })
        {
            STATS stats = new STATS(0, kNumBuckets - 1);
            for (int i = 0; i < kNumBuckets; ++i)
            {
                stats.add(i, kTestData[i]);
            }
            stats.smooth(factor);
            int total = 0;
            for (int i = 0; i < kNumBuckets; ++i)
            {
                int expected = 0;
                for (int k = 0; k < kNumBuckets; ++k)
                {
                    expected += kTestData[k] * Math.Max(factor - Math.Abs(i - k), 0);
                }
                Assert.True(expected == stats.pile_count(i), $"factor {factor}, bucket {i}");
                total += expected;
            }
            Assert.True(total == stats.get_total(), $"factor {factor}");
        }
    }

    // stats_test.cc: TEST_F(STATSTest, TopNModesManyPeaks).
    [Fact]
    public void TopNModesManyPeaks()
    {
        const int kNumPeaks = 30000;
        const int kPeakSpacing = 8;
        STATS stats = new STATS(0, kNumPeaks * kPeakSpacing);
        for (int i = 0; i < kNumPeaks; ++i)
        {
            stats.add(i * kPeakSpacing, 1);
        }
        // Widen one peak, so it has the biggest total, but not the biggest pile.
        stats.add(100 * kPeakSpacing + 1, 1);
        List<KDPairInc<float, int>> modes = new List<KDPairInc<float, int>>();
        int num_modes = stats.top_n_modes(3, modes);
        Assert.Equal(3, num_modes);
        ExpectFloatEq(100 * kPeakSpacing + 0.5f, modes[0].key());
        Assert.Equal(2, modes[0].data());
        // Of the equal peaks, the first ones are kept.
        ExpectFloatEq(0.0f, modes[1].key());
        Assert.Equal(1, modes[1].data());
        ExpectFloatEq(1.0f * kPeakSpacing, modes[2].key());
        Assert.Equal(1, modes[2].data());
    }

    // statistc.cpp: STATS::median comment, samples 6,6,13,14: ile(0.5) is 7.0 and the median 9.5.
    [Fact]
    public void MedianIsMidwayBetweenPiles()
    {
        STATS stats = new STATS(0, 20);
        stats.add(6, 2);
        stats.add(13, 1);
        stats.add(14, 1);
        Assert.Equal(7.0, stats.ile(0.5));
        Assert.Equal(9.5, stats.median());
    }

    // statistc.cpp: STATS::STATS(min, max) with max < min uses [0, 1]; set_range refuses it.
    [Fact]
    public void RangeHandling()
    {
        STATS swapped = new STATS(5, 2);
        swapped.add(-4, 3);
        swapped.add(100, 4);
        Assert.Equal(3, swapped.pile_count(0));
        Assert.Equal(4, swapped.pile_count(1));
        Assert.Equal(7, swapped.get_total());
        Assert.False(swapped.set_range(3, 2));
        Assert.Equal(7, swapped.get_total());
        Assert.True(swapped.set_range(10, 12));
        Assert.Equal(0, swapped.get_total());
        swapped.add(11, 2);
        Assert.Equal(2, swapped.pile_count(11));
        Assert.Equal(0, swapped.pile_count(5));
        Assert.Equal(11, swapped.mode());
    }

    // Upstream allocates in set_range only when the width changes, so a default STATS stays
    // without buckets for a single-bucket range and silently drops the samples.
    [Fact]
    public void SetRangeOfSameWidthDoesNotAllocate()
    {
        STATS stats = new STATS();
        Assert.True(stats.set_range(5, 5));
        stats.add(5, 3);
        Assert.Equal(0, stats.get_total());
        Assert.Equal(5.0, stats.mean());
        Assert.Equal(5, stats.mode());
    }

    // statistc.cpp: mean, sd, ile, min_bucket, max_bucket on a small data set.
    [Fact]
    public void MomentsAndFractiles()
    {
        STATS stats = new STATS(10, 20);
        stats.add(10, 1);
        stats.add(12, 2);
        stats.add(16, 1);
        Assert.Equal(12.5, stats.mean());
        Assert.Equal(Math.Sqrt(4.75), stats.sd());
        Assert.Equal(10, stats.min_bucket());
        Assert.Equal(16, stats.max_bucket());
        Assert.Equal(11.0, stats.ile(0.0));
        Assert.Equal(12.5, stats.ile(0.5));
    }

    // statistc.cpp: local_min.
    [Fact]
    public void LocalMin()
    {
        STATS stats = new STATS(0, 6);
        int[] data = { 3, 1, 1, 2, 5, 0, 4 };
        for (int i = 0; i < data.Length; ++i)
        {
            stats.add(i, data[i]);
        }
        Assert.False(stats.local_min(0));
        Assert.True(stats.local_min(1));
        Assert.True(stats.local_min(2));
        Assert.False(stats.local_min(3));
        Assert.False(stats.local_min(4));
        Assert.True(stats.local_min(5));
        Assert.False(stats.local_min(6));
        Assert.False(new STATS().local_min(0));
    }

    // statistc.cpp: cluster separates two well separated groups of samples.
    [Fact]
    public void ClusterSeparatesGroups()
    {
        STATS stats = new STATS(0, 100);
        stats.add(10, 5);
        stats.add(11, 3);
        stats.add(80, 6);
        stats.add(81, 2);
        STATS[] clusters = new STATS[4];
        for (int i = 0; i < clusters.Length; ++i)
        {
            clusters[i] = new STATS();
        }
        int count = 0;
        for (int iteration = 0; iteration < 4; ++iteration)
        {
            count = stats.cluster(2.0f, 5.0f, 1.5f, 3, clusters);
        }
        Assert.Equal(2, count);
        Assert.Equal(8, clusters[1].get_total());
        Assert.Equal(8, clusters[2].get_total());
        Assert.Equal(16, clusters[0].get_total());
        Assert.Equal(0, new STATS().cluster(1.0f, 1.0f, 1.0f, 3, clusters));
        Assert.Equal(0, stats.cluster(1.0f, 1.0f, 1.0f, 0, clusters));
    }

    // statistc.cpp: top_n_modes leaves the result vector alone for max_modes <= 0.
    [Fact]
    public void TopNModesWithNoRoom()
    {
        STATS stats = MakeStats();
        List<KDPairInc<float, int>> modes = new List<KDPairInc<float, int>>();
        modes.Add(new KDPairInc<float, int>(1.0f, 7));
        Assert.Equal(0, stats.top_n_modes(0, modes));
        Assert.Single(modes);
        Assert.Equal(1, stats.top_n_modes(1, modes));
        Assert.Single(modes);
        Assert.Equal(14, modes[0].data());
    }
}
