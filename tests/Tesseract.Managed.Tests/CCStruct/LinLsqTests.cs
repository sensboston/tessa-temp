// Port of Tesseract 5.5.5 unittest/linlsq_test.cc.

using System;
using System.Collections.Generic;
using Tesseract.CCStruct;

namespace Tesseract.Tests.CCStruct;

public sealed class LinLsqTests
{
    // linlsq_test.cc: LLSQTest::ExpectCorrectLine.
    private static void ExpectCorrectLine(LLSQ llsq, double gradient, double constant, double rms,
                                          double pearson, double tolerance)
    {
        Assert.InRange(Math.Abs(gradient - llsq.m()), 0.0, tolerance);
        Assert.InRange(Math.Abs(constant - llsq.c(llsq.m())), 0.0, tolerance);
        Assert.InRange(Math.Abs(rms - llsq.rms(llsq.m(), llsq.c(llsq.m()))), 0.0, tolerance);
        Assert.InRange(Math.Abs(pearson - llsq.pearson()), 0.0, tolerance);
    }

    // linlsq_test.cc: LLSQTest::PtsMean.
    private static FCOORD PtsMean(IReadOnlyList<FCOORD> points)
    {
        FCOORD total = new FCOORD(0.0f, 0.0f);
        foreach (FCOORD point in points)
        {
            total += point;
        }
        if (points.Count > 0)
        {
            return total / points.Count;
        }
        return total;
    }

    // linlsq_test.cc: LLSQTest::VerifyRmsOrth.
    private static void VerifyRmsOrth(IReadOnlyList<FCOORD> points, FCOORD orthogonal)
    {
        LLSQ llsq = new LLSQ();
        FCOORD average = PtsMean(points);
        FCOORD normal = !orthogonal;
        normal.normalise();
        double expected = 0.0;
        foreach (FCOORD point in points)
        {
            llsq.add(point.x(), point.y());
            double dot = normal % (point - average);
            expected += dot * dot;
        }
        expected /= points.Count;
        expected = Math.Sqrt(expected);
        Assert.InRange(Math.Abs(expected - llsq.rms_orth(orthogonal)), 0.0, 0.0001);
    }

    // linlsq_test.cc: LLSQTest::ExpectCorrectVector.
    private static void ExpectCorrectVector(LLSQ llsq, FCOORD correct_mean_point,
                                            FCOORD correct_vector, float tolerance)
    {
        FCOORD mean_point = llsq.mean_point();
        FCOORD vector = llsq.vector_fit();
        Assert.InRange(MathF.Abs(correct_mean_point.x() - mean_point.x()), 0.0f, tolerance);
        Assert.InRange(MathF.Abs(correct_mean_point.y() - mean_point.y()), 0.0f, tolerance);
        Assert.InRange(MathF.Abs(correct_vector.x() - vector.x()), 0.0f, tolerance);
        Assert.InRange(MathF.Abs(correct_vector.y() - vector.y()), 0.0f, tolerance);
    }

    // linlsq_test.cc: TEST_F(LLSQTest, BasicLines).
    [Fact]
    public void BasicLines()
    {
        LLSQ llsq = new LLSQ();
        llsq.add(1.0, 1.0);
        llsq.add(2.0, 2.0);
        ExpectCorrectLine(llsq, 1.0, 0.0, 0.0, 1.0, 1e-6);
        float half_root_two = (float)(Math.Sqrt(2.0) / 2.0);
        ExpectCorrectVector(llsq, new FCOORD(1.5f, 1.5f), new FCOORD(half_root_two, half_root_two), 1e-6f);
        llsq.remove(2.0, 2.0);
        llsq.add(1.0, 2.0);
        llsq.add(10.0, 1.0);
        llsq.add(-8.0, 1.0);
        ExpectCorrectLine(llsq, 0.0, 1.25, 0.433, 0.0, 1e-2);
        ExpectCorrectVector(llsq, new FCOORD(1.0f, 1.25f), new FCOORD(1.0f, 0.0f), 1e-3f);
        llsq.add(1.0, 2.0, 10.0);
        ExpectCorrectLine(llsq, 0.0, 1.786, 0.41, 0.0, 1e-2);
        ExpectCorrectVector(llsq, new FCOORD(1.0f, 1.786f), new FCOORD(1.0f, 0.0f), 1e-3f);
    }

    // linlsq_test.cc: TEST_F(LLSQTest, Vectors).
    [Fact]
    public void Vectors()
    {
        LLSQ llsq = new LLSQ();
        llsq.add(1.0, 1.0);
        llsq.add(1.0, -1.0);
        ExpectCorrectVector(llsq, new FCOORD(1.0f, 0.0f), new FCOORD(0.0f, 1.0f), 1e-6f);
        llsq.add(0.9, -2.0);
        llsq.add(1.1, -3.0);
        llsq.add(0.9, 2.0);
        llsq.add(1.10001, 3.0);
        ExpectCorrectVector(llsq, new FCOORD(1.0f, 0.0f), new FCOORD(0.0f, 1.0f), 1e-3f);
    }

    // linlsq_test.cc: TEST_F(LLSQTest, RmsOrthWorksAsIntended).
    [Fact]
    public void RmsOrthWorksAsIntended()
    {
        List<FCOORD> points = new List<FCOORD>
        {
            new FCOORD(0.56f, 0.95f),
            new FCOORD(0.09f, 0.09f),
            new FCOORD(0.13f, 0.77f),
            new FCOORD(0.16f, 0.83f),
            new FCOORD(0.45f, 0.79f),
        };
        VerifyRmsOrth(points, new FCOORD(1.0f, 0.0f));
        VerifyRmsOrth(points, new FCOORD(1.0f, 1.0f));
        VerifyRmsOrth(points, new FCOORD(1.0f, 2.0f));
        VerifyRmsOrth(points, new FCOORD(2.0f, 1.0f));
    }
}
