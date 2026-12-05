// Differential test for the M3.5 fitting helpers against tests/native/fitting/harness.cpp.
// The C++ harness calls the real Tesseract 5.5.5 implementations; both sides use the same
// deterministic scenarios and serialize numeric outputs by IEEE bit pattern. Keep the random
// draw order, operation order, and line field order in sync with that harness.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.Textord;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCStruct;

public sealed class FittingDifferentialTests
{
    private const int kScenarios = 3000;

    private readonly ITestOutputHelper output;

    public FittingDifferentialTests(ITestOutputHelper output) => this.output = output;

    private struct Rng
    {
        internal ulong State;

        internal uint Next()
        {
            State = unchecked(State * 6364136223846793005UL + 1442695040888963407UL);
            return (uint)(State >> 33);
        }

        internal uint R(uint n) => Next() % n;
        internal int Ri(int n) => (int)(Next() % (uint)n);
    }

    private readonly record struct Sample(double X, double Y);

    private static Rng MakeRng(int scenario, int classId)
    {
        Rng rng = new Rng
        {
            State = unchecked((ulong)(scenario + 1) * 0x9E3779B97F4A7C15UL +
                              (ulong)(classId + 1) * 0xD1B54A32D192ED03UL + 0x1234567UL),
        };
        rng.Next();
        rng.Next();
        return rng;
    }

    private static List<Sample> MakeSamples(ref Rng rng, int scenario)
    {
        int kind = scenario % 8;
        int count = (int)rng.R(25);
        if (scenario % 17 == 0)
        {
            count = 0;
        }
        else if (scenario % 17 == 1)
        {
            count = 1;
        }
        else if (scenario % 17 == 2)
        {
            count = 2;
        }
        int baseX = rng.Ri(81) - 40;
        int baseY = rng.Ri(81) - 40;
        List<Sample> points = new List<Sample>(count);
        for (int index = 0; index < count; ++index)
        {
            int rawX = rng.Ri(801) - 400;
            int rawY = rng.Ri(801) - 400;
            int x = rawX;
            int y = rawY;
            switch (kind)
            {
                case 0:
                    y = baseY;
                    break;
                case 1:
                    x = baseX;
                    break;
                case 2:
                    y = 2 * rawX + baseY;
                    break;
                case 3:
                    y = baseY + (index == count / 2 ? 1000 : 0);
                    break;
                case 4:
                    x = baseX + index / 3;
                    y = baseY + 2 * (index / 3);
                    break;
                case 5:
                    x = baseX;
                    y = baseY;
                    break;
            }
            points.Add(new Sample(x / 8.0, y / 8.0));
        }
        return points;
    }

    private static void AppendDouble(StringBuilder line, double value)
    {
        line.Append(' ').Append(unchecked((ulong)BitConverter.DoubleToInt64Bits(value)).ToString("x16", CultureInfo.InvariantCulture));
    }

    private static void AppendFloat(StringBuilder line, float value)
    {
        line.Append(' ').Append(unchecked((uint)BitConverter.SingleToInt32Bits(value)).ToString("x8", CultureInfo.InvariantCulture));
    }

    private static void AppendInt(StringBuilder line, int value) => line.Append(' ').Append(value.ToString(CultureInfo.InvariantCulture));

    private static string RunLlsq(int scenario)
    {
        Rng rng = MakeRng(scenario, 0);
        List<Sample> points = MakeSamples(ref rng, scenario);
        double[] weights = { 0.25, 0.5, 1.5, 2.0 };
        LLSQ llsq = new LLSQ();
        List<Sample> removable = new List<Sample>();
        for (int index = 0; index < points.Count; ++index)
        {
            Sample point = points[index];
            if (scenario % 3 == 0 && index % 5 == 0)
            {
                llsq.add(point.X, point.Y, weights[rng.R(4)]);
            }
            else
            {
                llsq.add(point.X, point.Y);
                removable.Add(point);
            }
        }
        LLSQ other = new LLSQ();
        int extraCount = (int)rng.R(5);
        for (int index = 0; index < extraCount; ++index)
        {
            double x = (rng.Ri(401) - 200) / 8.0;
            double y = (rng.Ri(401) - 200) / 8.0;
            other.add(x, y);
        }
        llsq.add(other);
        int removeCount = (int)rng.R((uint)removable.Count + 1);
        for (int index = 0; index < removeCount; ++index)
        {
            int removeIndex = (int)rng.R((uint)removable.Count);
            Sample point = removable[removeIndex];
            llsq.remove(point.X, point.Y);
            removable.RemoveAt(removeIndex);
        }
        double gradient = llsq.m();
        double constant = llsq.c(gradient);
        FCOORD orthogonal = scenario % 3 == 0 ? new FCOORD(1.0f, 0.0f)
                              : scenario % 3 == 1 ? new FCOORD(0.0f, 1.0f)
                                                 : new FCOORD(1.0f, 2.0f);
        FCOORD mean = llsq.mean_point();
        _ = llsq.vector_fit(); // Called by the native harness; only this libm-dependent result is not bit-serialized.
        double rmsOrthogonal = llsq.rms_orth(orthogonal);
        StringBuilder line = new StringBuilder();
        line.Append("L ").Append(scenario.ToString(CultureInfo.InvariantCulture));
        AppendInt(line, llsq.count());
        AppendDouble(line, gradient);
        AppendDouble(line, constant);
        AppendDouble(line, llsq.rms(gradient, constant));
        AppendDouble(line, llsq.pearson());
        AppendDouble(line, llsq.covariance());
        AppendDouble(line, llsq.x_variance());
        AppendDouble(line, llsq.y_variance());
        AppendFloat(line, mean.x());
        AppendFloat(line, mean.y());
        AppendDouble(line, rmsOrthogonal);
        return line.ToString();
    }

    private static string RunQlsq(int scenario)
    {
        Rng rng = MakeRng(scenario, 1);
        List<Sample> points = MakeSamples(ref rng, scenario);
        QLSQ qlsq = new QLSQ();
        List<Sample> remaining = new List<Sample>(points);
        foreach (Sample point in points)
        {
            qlsq.add(point.X, point.Y);
        }
        int removeCount = (int)rng.R((uint)remaining.Count + 1);
        for (int index = 0; index < removeCount; ++index)
        {
            int removeIndex = (int)rng.R((uint)remaining.Count);
            Sample point = remaining[removeIndex];
            qlsq.remove(point.X, point.Y);
            remaining.RemoveAt(removeIndex);
        }
        StringBuilder line = new StringBuilder();
        line.Append("Q ").Append(scenario.ToString(CultureInfo.InvariantCulture));
        AppendInt(line, qlsq.count());
        for (int degree = 0; degree <= 3; ++degree)
        {
            qlsq.fit(degree);
            AppendDouble(line, qlsq.get_a());
            AppendDouble(line, qlsq.get_b());
            AppendDouble(line, qlsq.get_c());
        }
        if (scenario % 5 == 0)
        {
            qlsq.clear();
            for (int index = 0; index < remaining.Count; index += 2)
            {
                qlsq.add(remaining[index].X, remaining[index].Y);
            }
            qlsq.fit(2);
            AppendInt(line, qlsq.count());
            AppendDouble(line, qlsq.get_a());
            AppendDouble(line, qlsq.get_b());
            AppendDouble(line, qlsq.get_c());
        }
        else
        {
            line.Append(" -1");
        }
        return line.ToString();
    }

    private static string RunQspline(int scenario)
    {
        Rng rng = MakeRng(scenario, 2);
        int segmentCount = 1 + (int)rng.R(4);
        int[] xstarts = new int[segmentCount + 1];
        xstarts[0] = rng.Ri(101) - 50;
        for (int segment = 0; segment < segmentCount; ++segment)
        {
            xstarts[segment + 1] = xstarts[segment] + 8 + (int)rng.R(17);
        }
        int kind = scenario % 8;
        int baseY = rng.Ri(81) - 40;
        List<int> xpoints = new List<int>();
        List<int> ypoints = new List<int>();
        for (int segment = 0; segment < segmentCount; ++segment)
        {
            int interval = xstarts[segment + 1] - xstarts[segment];
            int pointCount = 2 + (int)rng.R(5);
            for (int index = 0; index < pointCount; ++index)
            {
                int x = xstarts[segment] + (index + 1) * interval / (pointCount + 1);
                int rawY = rng.Ri(201) - 100;
                int relativeX = x - xstarts[0];
                int y = rawY;
                if (kind == 0)
                {
                    y = baseY;
                }
                else if (kind == 1)
                {
                    y = baseY + 2 * relativeX;
                }
                else if (kind == 2)
                {
                    y = baseY + relativeX * relativeX / 16;
                }
                else if (kind == 3)
                {
                    y = baseY + rawY / 8 + (index == pointCount / 2 ? 250 : 0);
                }
                xpoints.Add(x);
                ypoints.Add(y);
            }
        }
        int degree = scenario % 3;
        QSPLINE spline = new QSPLINE(xstarts, segmentCount, xpoints.ToArray(), ypoints.ToArray(), xpoints.Count, degree);
        QSPLINE copied = new QSPLINE(spline);
        copied.move(new ICOORD((short)3, (short)-2));
        double[] coefficients = new double[segmentCount * 3];
        for (int segment = 0; segment < segmentCount; ++segment)
        {
            coefficients[segment * 3] = (rng.Ri(17) - 8) / 4096.0;
            coefficients[segment * 3 + 1] = (rng.Ri(33) - 16) / 16.0;
            coefficients[segment * 3 + 2] = (rng.Ri(65) - 32) / 8.0;
        }
        QSPLINE direct = new QSPLINE(segmentCount, xstarts, coefficients);
        int endX = xstarts[segmentCount];
        int[] otherXstarts = { xstarts[0], xstarts[0] + 1, endX, endX + 1 };
        double[] otherCoefficients = new double[9];
        QSPLINE other = new QSPLINE(3, otherXstarts, otherCoefficients);
        bool overlaps = spline.overlap(other, 0.25);
        double forwardStep = spline.step(xstarts[0], endX);
        double reverseStep = spline.step(endX, xstarts[0]);
        List<double> queries = new List<double> { xstarts[0] - 3.0, xstarts[0], xstarts[0] + 0.5 };
        foreach (int boundary in xstarts)
        {
            queries.Add(boundary);
        }
        queries.Add(endX + 3.0);
        List<double> fittedValues = new List<double>();
        List<double> copiedValues = new List<double>();
        List<double> directValues = new List<double>();
        foreach (double x in queries)
        {
            fittedValues.Add(spline.y(x));
            copiedValues.Add(copied.y(x + 3.0));
            directValues.Add(direct.y(x));
        }
        spline.extrapolate(0.25, xstarts[0] - 5, endX + 5);
        StringBuilder line = new StringBuilder();
        line.Append("S ").Append(scenario.ToString(CultureInfo.InvariantCulture));
        AppendInt(line, segmentCount);
        AppendInt(line, degree);
        AppendInt(line, overlaps ? 1 : 0);
        AppendDouble(line, forwardStep);
        AppendDouble(line, reverseStep);
        foreach (double value in fittedValues)
        {
            AppendDouble(line, value);
        }
        foreach (double value in copiedValues)
        {
            AppendDouble(line, value);
        }
        foreach (double value in directValues)
        {
            AppendDouble(line, value);
        }
        AppendDouble(line, spline.y(xstarts[0] - 5));
        AppendDouble(line, spline.y(endX + 5));
        return line.ToString();
    }

    private static string RunDetLineFit(int scenario)
    {
        Rng rng = MakeRng(scenario, 3);
        int count = (int)rng.R(25);
        if (scenario % 19 == 0)
        {
            count = 0;
        }
        else if (scenario % 19 == 1)
        {
            count = 1;
        }
        else if (scenario % 19 == 2)
        {
            count = 2;
        }
        int kind = scenario % 6;
        int baseX = rng.Ri(101) - 50;
        int baseY = rng.Ri(101) - 50;
        List<ICOORD> points = new List<ICOORD>(count);
        List<int> halfwidths = new List<int>(count);
        DetLineFit fitter = new DetLineFit();
        for (int index = 0; index < count; ++index)
        {
            int rawX = rng.Ri(2001) - 1000;
            int rawY = rng.Ri(2001) - 1000;
            int x = rawX;
            int y = rawY;
            if (kind == 0)
            {
                x = baseX + index * 13;
                y = baseY;
            }
            else if (kind == 1)
            {
                x = baseX;
                y = baseY + index * 13;
            }
            else if (kind == 2)
            {
                x = baseX + index * 13;
                y = baseY + index * 26;
            }
            else if (kind == 3)
            {
                x = baseX + index * 13;
                y = baseY + (index == count / 2 ? 500 : 0) + rawY % 5;
            }
            else if (kind == 4)
            {
                x = baseX + index / 2;
                y = baseY + 2 * (index / 2);
            }
            ICOORD point = new ICOORD(unchecked((short)x), unchecked((short)y));
            int halfwidth = index % 3 == 0 ? (int)rng.R(6) : 0;
            points.Add(point);
            halfwidths.Add(halfwidth);
            fitter.Add(point, halfwidth);
        }
        if (points.Count > 2 && points[0] == points[points.Count - 1])
        {
            ICOORD point = points[points.Count - 1];
            point.set_x(unchecked((short)(point.x() + 1)));
            points[points.Count - 1] = point;
            fitter.Clear();
            for (int index = 0; index < points.Count; ++index)
            {
                fitter.Add(points[index], halfwidths[index]);
            }
        }
        int skipFirst = (int)rng.R(3);
        int skipLast = (int)rng.R(3);
        double fitError = fitter.Fit(skipFirst, skipLast, out ICOORD fitStart, out ICOORD fitEnd);
        FCOORD direction = kind == 0 ? new FCOORD(1.0f, 0.0f)
                           : kind == 1 ? new FCOORD(0.0f, 1.0f)
                           : kind == 2 ? new FCOORD(1.0f, 2.0f)
                                       : new FCOORD(0.8f, 0.6f);
        double minDistance = scenario % 4 == 0 ? -20.0 : -1000000.0;
        double maxDistance = scenario % 4 == 0 ? 20.0 : 1000000.0;
        double constrainedError = fitter.ConstrainedFit(direction, minDistance, maxDistance, false,
                                                        out ICOORD constrainedPoint);
        bool enough = fitter.SufficientPointsForIndependentFit();
        double legacyError = fitter.Fit(out float gradient, out float constant);
        double legacyConstrainedError = fitter.ConstrainedFit(gradient, out float constrainedConstant);
        bool enoughAfter = fitter.SufficientPointsForIndependentFit();
        fitter.Clear();
        double emptyError = fitter.Fit(out ICOORD emptyStart, out ICOORD emptyEnd);
        StringBuilder line = new StringBuilder();
        line.Append("DET ").Append(scenario.ToString(CultureInfo.InvariantCulture));
        AppendInt(line, count);
        AppendInt(line, skipFirst);
        AppendInt(line, skipLast);
        AppendInt(line, fitStart.x());
        AppendInt(line, fitStart.y());
        AppendInt(line, fitEnd.x());
        AppendInt(line, fitEnd.y());
        AppendDouble(line, fitError);
        AppendInt(line, constrainedPoint.x());
        AppendInt(line, constrainedPoint.y());
        AppendDouble(line, constrainedError);
        AppendInt(line, enough ? 1 : 0);
        AppendFloat(line, gradient);
        AppendFloat(line, constant);
        AppendDouble(line, legacyError);
        AppendFloat(line, constrainedConstant);
        AppendDouble(line, legacyConstrainedError);
        AppendInt(line, enoughAfter ? 1 : 0);
        AppendInt(line, emptyStart.x());
        AppendInt(line, emptyStart.y());
        AppendInt(line, emptyEnd.x());
        AppendInt(line, emptyEnd.y());
        AppendDouble(line, emptyError);
        return line.ToString();
    }

    private static string RunDpPoint(int scenario)
    {
        Rng rng = MakeRng(scenario, 4);
        int size = (int)rng.R(41);
        if (scenario % 29 == 0)
        {
            size = 0;
        }
        else if (scenario % 29 == 1)
        {
            size = 1;
        }
        int minStep = 1 + (int)rng.R(7);
        int maxStep = minStep + (int)rng.R(9);
        if (scenario % 11 == 0)
        {
            minStep = size;
        }
        if (scenario % 13 == 0)
        {
            maxStep = minStep - 1;
        }
        DPPoint[] points = new DPPoint[size];
        for (int index = 0; index < size; ++index)
        {
            points[index] = new DPPoint();
            points[index].AddLocalCost((int)rng.R(301));
            if (index % 4 == 0)
            {
                points[index].AddLocalCost((int)rng.R(51));
            }
        }
        DPPoint? best = DPPoint.Solve(minStep, maxStep, false,
                                      static (point, previous) => point.CostWithVariance(previous),
                                      size, points);
        int bestIndex = best == null ? -1 : Array.IndexOf(points, best);
        StringBuilder line = new StringBuilder();
        line.Append("DP ").Append(scenario.ToString(CultureInfo.InvariantCulture));
        AppendInt(line, size);
        AppendInt(line, minStep);
        AppendInt(line, maxStep);
        AppendInt(line, bestIndex);
        foreach (DPPoint point in points)
        {
            DPPoint? previous = point.best_prev();
            int previousIndex = previous == null ? -1 : Array.IndexOf(points, previous);
            AppendInt(line, point.total_cost());
            AppendInt(line, point.Pathlength());
            AppendInt(line, previousIndex);
        }
        return line.ToString();
    }

    private static string RunMedian(int scenario)
    {
        Rng rng = MakeRng(scenario, 5);
        int doubleCount = 1 + (int)rng.R(40);
        List<double> doubles = new List<double>(doubleCount);
        for (int index = 0; index < doubleCount; ++index)
        {
            int raw = rng.Ri(2001) - 1000;
            double value = raw / 128.0;
            if (scenario % 4 == 0)
            {
                value = (index % 2 == 0 ? -3.1 : 3.1) + raw / 2048.0;
            }
            doubles.Add(value);
        }
        int floatCount = 1 + (int)rng.R(40);
        List<float> floats = new List<float>(floatCount);
        for (int index = 0; index < floatCount; ++index)
        {
            int raw = rng.Ri(2001) - 1000;
            float value = raw / 128.0f;
            if (scenario % 4 == 0)
            {
                value = (index % 2 == 0 ? -3.1f : 3.1f) + raw / 2048.0f;
            }
            floats.Add(value);
        }
        int intCount = 1 + (int)rng.R(40);
        List<int> integers = new List<int>(intCount);
        for (int index = 0; index < intCount; ++index)
        {
            int raw = rng.Ri(2001) - 1000;
            if (scenario % 4 == 0)
            {
                raw = index % 2 == 0 ? -179 + raw % 5 : 179 + raw % 5;
            }
            integers.Add(raw);
        }
        double doubleMedian = LinLsqFunctions.MedianOfCircularValues(6.283185307179586, doubles);
        float floatMedian = LinLsqFunctions.MedianOfCircularValues(6.2831855f, floats);
        int intMedian = LinLsqFunctions.MedianOfCircularValues(360, integers);
        StringBuilder line = new StringBuilder();
        line.Append("MED ").Append(scenario.ToString(CultureInfo.InvariantCulture));
        AppendInt(line, doubles.Count);
        AppendDouble(line, doubleMedian);
        foreach (double value in doubles)
        {
            AppendDouble(line, value);
        }
        AppendInt(line, floats.Count);
        AppendFloat(line, floatMedian);
        foreach (float value in floats)
        {
            AppendFloat(line, value);
        }
        AppendInt(line, integers.Count);
        AppendInt(line, intMedian);
        foreach (int value in integers)
        {
            AppendInt(line, value);
        }
        return line.ToString();
    }

    private static string RunSortedFloats(int scenario)
    {
        Rng rng = MakeRng(scenario, 6);
        SORTED_FLOATS values = new SORTED_FLOATS();
        List<int> keys = new List<int>();
        bool canRemove = false;
        void Add(float value, int key)
        {
            bool wasEmpty = keys.Count == 0;
            values.add(value, key);
            keys.Add(key);
            canRemove = !wasEmpty;
        }
        void Remove(int key)
        {
            if (keys.Count >= 2 && canRemove)
            {
                values.remove(key);
                int found = keys.IndexOf(key);
                if (found >= 0)
                {
                    keys.RemoveAt(found);
                    canRemove = false;
                }
            }
        }
        int count = (int)rng.R(51);
        for (int index = 0; index < count; ++index)
        {
            int raw = rng.Ri(201) - 100;
            if (index % 4 == 0)
            {
                raw = index % 5 - 2;
            }
            int key = rng.Ri(13) - 6;
            Add(raw / 8.0f, key);
        }
        int removeCount = (int)rng.R(31);
        for (int index = 0; index < removeCount; ++index)
        {
            Remove(rng.Ri(13) - 6);
        }
        int operations = (int)rng.R(21);
        for (int index = 0; index < operations; ++index)
        {
            if (rng.R(3) == 0)
            {
                Remove(rng.Ri(13) - 6);
            }
            else
            {
                int raw = rng.Ri(201) - 100;
                if (index % 4 == 0)
                {
                    raw = index % 5 - 2;
                }
                Add(raw / 8.0f, rng.Ri(13) - 6);
            }
        }
        StringBuilder line = new StringBuilder();
        line.Append("SORT ").Append(scenario.ToString(CultureInfo.InvariantCulture));
        AppendInt(line, keys.Count);
        for (int index = 0; index < keys.Count; ++index)
        {
            AppendFloat(line, values[index]);
        }
        return line.ToString();
    }

    [Fact]
    public void NativeScenariosMatch()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_FITTING_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_FITTING_EXPECTED is required in CI.");
            output.WriteLine("TESS_FITTING_EXPECTED is not set; native fitting comparison was not run.");
            return;
        }
        using StreamReader expected = new StreamReader(path);
        long lines = 0;
        for (int scenario = 0; scenario < kScenarios; ++scenario)
        {
            string[] actual =
            {
                RunLlsq(scenario),
                RunQlsq(scenario),
                RunQspline(scenario),
                RunDetLineFit(scenario),
                RunDpPoint(scenario),
                RunMedian(scenario),
                RunSortedFloats(scenario),
            };
            for (int family = 0; family < actual.Length; ++family)
            {
                string? native = expected.ReadLine();
                ++lines;
                Assert.True(native == actual[family],
                    $"Scenario {scenario}, family {family}, line {lines}: native '{native}', managed '{actual[family]}'.");
            }
        }
        Assert.Null(expected.ReadLine());
        Assert.Equal(kScenarios * 7L, lines);
        output.WriteLine($"{kScenarios} scenarios, {lines} lines compared across seven fitting families.");
    }
}
