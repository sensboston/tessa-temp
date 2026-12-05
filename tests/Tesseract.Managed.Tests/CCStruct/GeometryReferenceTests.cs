using System;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCStruct;

namespace Tesseract.Tests.CCStruct;

public sealed class GeometryReferenceTests
{
    // geometry/harness.cpp: differential test of upstream geometry types.
    [Fact]
    public void NativeGeometry()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_GEOMETRY_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_GEOMETRY_EXPECTED must be set in CI.");
            return;
        }
        string[] lines = File.ReadAllLines(path);
        Assert.Equal(10000, lines.Length);
        uint state = 0x12345678;
        short Next()
        {
            state = unchecked(state * 1664525u + 1013904223u);
            return unchecked((short)(state >> 16));
        }
        for (int i = 0; i < lines.Length; ++i)
        {
            short x1 = Next();
            short y1 = Next();
            short x2 = Next();
            short y2 = Next();
            short x3 = Next();
            short y3 = Next();
            short x4 = Next();
            short y4 = Next();
            if (i % 97 == 0)
            {
                x1 = short.MinValue;
                y1 = short.MaxValue;
            }
            if (i % 101 == 0)
            {
                x2 = 0;
                y2 = 0;
            }
            ICOORD a = new(x1, y1);
            ICOORD b = new(x2, y2);
            FCOORD f = new(x3 / 16.0f, y3 / 16.0f);
            FCOORD g = new(x4 / 16.0f, y4 / 16.0f);
            if (i % 103 == 0)
            {
                f = new FCOORD(-1.0f, 0.0f);
            }
            if (i % 107 == 0)
            {
                f = new FCOORD(-1.0f, -0.0000001f);
            }
            if (i % 109 == 0)
            {
                f = new FCOORD(1.0f, 0.0000001f);
            }
            TBOX p = new(new ICOORD(x1, y1), new ICOORD(x2, y2));
            TBOX q = new(new ICOORD(x3, y3), new ICOORD(x4, y4));
            if (i % 31 == 0)
            {
                p = new TBOX(x1, y1, x1, y1);
            }
            if (i % 37 == 0)
            {
                q = new TBOX();
            }
            StringBuilder s = new();
            s.Append(i.ToString(CultureInfo.InvariantCulture));
            void Number(long value) => s.Append(' ').Append(value.ToString(CultureInfo.InvariantCulture));
            void Unsigned(ulong value) => s.Append(' ').Append(value.ToString(CultureInfo.InvariantCulture));
            void Float(float value) => Unsigned(unchecked((uint)BitConverter.SingleToInt32Bits(value)));
            void Double(double value) => Unsigned(unchecked((ulong)BitConverter.DoubleToInt64Bits(value)));
            void Bool(bool value) => Number(value ? 1 : 0);
            void IntCoord(ICOORD value)
            {
                Number(value.x());
                Number(value.y());
            }
            void FloatCoord(FCOORD value)
            {
                Float(value.x());
                Float(value.y());
            }
            void Box(TBOX value)
            {
                Number(value.left());
                Number(value.bottom());
                Number(value.right());
                Number(value.top());
            }
            IntCoord(a + b);
            IntCoord(a - b);
            IntCoord(!a);
            IntCoord(-a);
            Float(a.angle());
            Float(f.angle());
            Number(a % b);
            Number(a * b);
            Float(a.sqlength());
            Float(a.pt_to_pt_sqdist(b));
            a.setup_render(out ICOORD majorStep, out ICOORD minorStep, out int major, out int minor);
            IntCoord(majorStep);
            IntCoord(minorStep);
            Number(major);
            Number(minor);
            FloatCoord(f + g);
            FloatCoord(f - g);
            FloatCoord(!f);
            FloatCoord(-f);
            Float(f % g);
            Float(f * g);
            Float(f.sqlength());
            Float(f.length());
            FCOORD rotated = f;
            rotated.rotate(g);
            FloatCoord(rotated);
            rotated.unrotate(g);
            FloatCoord(rotated);
            FCOORD normalized = f;
            bool ok = normalized.normalise();
            Bool(ok);
            FloatCoord(normalized);
            DIR128 da = new(f);
            DIR128 db = new(g);
            Number(da.get_dir());
            Number(db.get_dir());
            Number(da - db);
            Number((da + db).get_dir());
            Bool(p.null_box());
            Number(p.width());
            Number(p.height());
            Number(p.area());
            Bool(p.overlap(q));
            Bool(p.contains(q));
            Bool(p.major_overlap(q));
            Bool(p.x_overlap(q));
            Bool(p.y_overlap(q));
            Bool(p.major_x_overlap(q));
            Bool(p.major_y_overlap(q));
            Number(p.x_gap(q));
            Number(p.y_gap(q));
            Double(p.overlap_fraction(q));
            Double(p.x_overlap_fraction(q));
            Double(p.y_overlap_fraction(q));
            Box(p.intersection(q));
            Box(p.bounding_union(q));
            TBOX u = p;
            u += q;
            Box(u);
            u = p;
            u &= q;
            Box(u);
            QUAD_COEFFS c = new(0.125, 0.25f, -3.0f);
            Float(c.y(f.x()));
            c.move(a);
            Float(c.b);
            Float(c.c);
            Number(f.to_direction());
            IntCoord(a * (short)3);
            IntCoord(a / (short)3);
            ICOORD ir = a;
            ir.rotate(new FCOORD(0.6f, 0.8f));
            IntCoord(ir);
            ICOORD shrink = default;
            shrink.set_with_shrink(x1 * 7, y1 * 7);
            IntCoord(shrink);
            FloatCoord(f * 0.5f);
            FloatCoord(f / 2.0f);
            Float(f.pt_to_pt_sqdist(g));
            Float(f.pt_to_pt_dist(g));
            Number(p.x_middle());
            Number(p.y_middle());
            Bool(p.contains(f));
            Bool(p.x_almost_equal(q, 100));
            Bool(p.almost_equal(q, 100));
            TBOX moved = p;
            moved.move(new ICOORD(3, -4));
            Box(moved);
            moved = p;
            moved.move(new FCOORD(0.25f, -0.25f));
            Box(moved);
            moved = p;
            moved.scale(0.5f);
            Box(moved);
            moved = p;
            moved.scale(new FCOORD(0.5f, 0.25f));
            Box(moved);
            moved = p;
            moved.pad(3, -2);
            Box(moved);
            moved = p;
            moved.rotate(new FCOORD(0.6f, 0.8f));
            Box(moved);
            moved = p;
            moved.rotate_large(new FCOORD(0.6f, 0.8f));
            Box(moved);
            moved = p;
            moved.move_bottom_edge(-1);
            moved.move_left_edge(2);
            moved.move_right_edge(3);
            moved.move_top_edge(-4);
            Box(moved);
            Bool(a == b);
            Bool(a != b);
            Float(a.length());
            Float(a.pt_to_pt_dist(b));
            Bool(f == g);
            Bool(f != g);
            Double(FCOORD.angle_from_direction(f.to_direction()));
            FloatCoord(f.nearest_pt_on_line(g, new FCOORD(0.6f, 0.8f)));
            Box(new TBOX(f));
            IntCoord(p.botleft());
            IntCoord(p.botright());
            IntCoord(p.topleft());
            IntCoord(p.topright());
            moved.set_to_given_coords(x1, y1, x2, y2);
            Box(moved);
            DIR128 direct = new(x1);
            DIR128 direct2 = new(x2);
            direct += direct2;
            Number(direct.get_dir());
            Assert.Equal(lines[i], s.ToString());
        }
    }
}
