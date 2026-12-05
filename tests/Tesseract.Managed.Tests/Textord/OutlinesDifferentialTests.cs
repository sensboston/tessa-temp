// Differential test for outline extraction (block_edges, complete_edge, C_OUTLINE) against the real
// upstream coutln.cpp, scanedg.cpp and edgloop.cpp (tests/native/outlines/harness.cpp).
//
// The harness writes, for every synthetic image and every binarized corpus image, one or more PDBLK
// variants ("V" lines carry the block: a rectangle, a polygon or side lists) and for each the list
// of outlines in list order with their steps, boxes, areas, transitions, edge offsets, renderings,
// rotations, DIR128 construction and reversal, the nesting by operator<, the forest copy,
// RemoveSmallRecursive and move (lines "L", "O", "P", "T", "F", "S", "M"; a digest "D" replaces
// them for the variants marked digest), and the FakeOutline and DIR128 walk blocks. This test
// parses every V line, builds the same PDBLK on the same image file, repeats all operations on the
// managed port and must write the identical lines. The derived operations are mirrored from the
// harness: keep both files in step.
//
// TESS_OUTLINES_EXPECTED names the harness output, TESS_OUTLINES_REFERENCE the directory with the
// synthetic and grey images it wrote, TESS_BINARIZE_REFERENCE the binarized corpus pages. In CI a
// missing reference is a failure; locally the test is skipped.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using C_OUTLINE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>;
using ICOORDELT_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>.Iterator;
using ICOORDELT_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.ICOORDELT>;

namespace Tesseract.Tests.Textord;

public sealed class OutlinesDifferentialTests
{
    private const ulong kBasis = 14695981039346656037UL;
    private const int kMaxFullSteps = 64;
    private const int kMaxTransformSteps = 4000;
    private const int kMaxRenderArea = 40000;
    private const int kMaxNestingOutlines = 20000;

    private readonly ITestOutputHelper output;

    public OutlinesDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // ---- helpers mirrored from the harness ------------------------------------------------------

    private static string F(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static void Mix(ref ulong h, long v)
    {
        unchecked
        {
            h ^= (ulong)v;
            h *= 1099511628211UL;
        }
    }

    private static string Hex64(ulong v) => v.ToString("x16", CultureInfo.InvariantCulture);

    private struct Rng
    {
        public ulong state;

        public uint Next()
        {
            unchecked
            {
                state = state * 6364136223846793005UL + 1442695040888963407UL;
            }
            return (uint)(state >> 33);
        }

        public int Ri(int n) => (int)(Next() % (uint)n);

        public int Range(int lo, int hi) => lo + Ri(hi - lo + 1);
    }

    private sealed class Variant
    {
        public string Kind = "";
        public int X0;
        public int Y0;
        public int X1;
        public int Y1;
        public bool Full;
        public List<(int, int)> A = new List<(int, int)>();
        public List<(int, int)> B = new List<(int, int)>();
    }

    private static ICOORDELT_LIST MakeList(List<(int, int)> points)
    {
        ICOORDELT_LIST list = new ICOORDELT_LIST();
        ICOORDELT_IT it = new ICOORDELT_IT(list);
        foreach ((int x, int y) in points)
        {
            it.AddToEnd(new ICOORDELT((short)x, (short)y));
        }
        return list;
    }

    private static List<(int, int)> ParsePoints(string[] t, ref int pos)
    {
        int n = int.Parse(t[pos++], CultureInfo.InvariantCulture);
        List<(int, int)> points = new List<(int, int)>();
        for (int i = 0; i < n; i++)
        {
            int x = int.Parse(t[pos++], CultureInfo.InvariantCulture);
            int y = int.Parse(t[pos++], CultureInfo.InvariantCulture);
            points.Add((x, y));
        }
        return points;
    }

    private static Variant ParseVariant(string line)
    {
        string[] t = line.Split(' ');
        Variant v = new Variant();
        int pos = 1;
        v.Kind = t[pos++];
        v.X0 = int.Parse(t[pos++], CultureInfo.InvariantCulture);
        v.Y0 = int.Parse(t[pos++], CultureInfo.InvariantCulture);
        v.X1 = int.Parse(t[pos++], CultureInfo.InvariantCulture);
        v.Y1 = int.Parse(t[pos++], CultureInfo.InvariantCulture);
        v.Full = t[pos++] == "full";
        v.A = ParsePoints(t, ref pos);
        v.B = ParsePoints(t, ref pos);
        return v;
    }

    // ---- hashes of outlines -----------------------------------------------------------------------

    private static string StepsText(C_OUTLINE o)
    {
        int n = o.pathlength();
        if (n == 0)
        {
            return "-";
        }
        if (n <= kMaxFullSteps)
        {
            StringBuilder s = new StringBuilder();
            for (int i = 0; i < n; ++i)
            {
                s.Append((char)('0' + o.chain_code(i)));
            }
            return s.ToString();
        }
        ulong h = kBasis;
        for (int i = 0; i < n; ++i)
        {
            Mix(ref h, o.chain_code(i));
        }
        return "h" + Hex64(h);
    }

    private static ulong OutlineHash(C_OUTLINE o)
    {
        ulong h = kBasis;
        Mix(ref h, o.pathlength());
        Mix(ref h, o.start_pos().x());
        Mix(ref h, o.start_pos().y());
        TBOX b = o.bounding_box();
        Mix(ref h, b.left());
        Mix(ref h, b.bottom());
        Mix(ref h, b.right());
        Mix(ref h, b.top());
        for (int i = 0; i < o.pathlength(); ++i)
        {
            Mix(ref h, o.chain_code(i));
        }
        return h;
    }

    private static ulong StepHash(C_OUTLINE o)
    {
        ulong h = kBasis;
        int n = o.pathlength();
        for (int i = 0; i < n; ++i)
        {
            Mix(ref h, o.step_dir(i).get_dir());
            Mix(ref h, C_OUTLINE.chain_step(o.chain_code(i)).x());
            Mix(ref h, C_OUTLINE.chain_step(o.chain_code(i)).y());
        }
        int[] samples = { 0, n / 3, n / 2, n - 1 };
        foreach (int s in samples)
        {
            if (s >= 0 && s < n)
            {
                ICOORD p = o.position_at_index(s);
                Mix(ref h, p.x());
                Mix(ref h, p.y());
            }
        }
        return h;
    }

    private static ulong OffsetsHash(C_OUTLINE o)
    {
        ulong h = kBasis;
        ICOORD pos = o.start_pos();
        for (int s = 0; s < o.pathlength(); ++s)
        {
            Mix(ref h, o.edge_strength_at_index(s));
            Mix(ref h, o.direction_at_index(s));
            FCOORD f = o.sub_pixel_pos_at_index(pos, s);
            Mix(ref h, BitConverter.SingleToUInt32Bits(f.x()));
            Mix(ref h, BitConverter.SingleToUInt32Bits(f.y()));
            pos += o.step(s);
        }
        return h;
    }

    private static ulong PixHash(Pix pix)
    {
        ulong h = kBasis;
        for (int y = 0; y < pix.Height; ++y)
        {
            for (int x = 0; x < pix.Width; ++x)
            {
                pix.GetPixel(x, y, out uint v);
                Mix(ref h, v);
            }
        }
        return h;
    }

    // ---- one outline line -------------------------------------------------------------------------

    private static string OutlineLine(int i, C_OUTLINE o, Pix? grey)
    {
        StringBuilder s = new StringBuilder();
        TBOX b = o.bounding_box();
        int len = o.pathlength();
        s.Append("O ").Append(F(i)).Append(' ').Append(F(o.start_pos().x())).Append(' ')
            .Append(F(o.start_pos().y())).Append(' ').Append(F(len)).Append(' ')
            .Append(StepsText(o)).Append(' ').Append(F(b.left())).Append(' ').Append(F(b.bottom()))
            .Append(' ').Append(F(b.right())).Append(' ').Append(F(b.top())).Append(' ')
            .Append(F(o.area())).Append(' ').Append(F(o.perimeter())).Append(' ')
            .Append(F(o.outer_area())).Append(' ').Append(F(o.count_transitions(1))).Append(' ')
            .Append(F(o.count_transitions(3))).Append(' ').Append(F(o.turn_direction()));
        s.Append(" sd:").Append(Hex64(StepHash(o)));
        bool inverse = o.outer_area() < 0;
        if (grey != null)
        {
            C_OUTLINE c = C_OUTLINE.deep_copy(o);
            c.set_flag(C_OUTLINE_FLAGS.COUT_INVERSE, inverse);
            c.ComputeEdgeOffsets(96 + 32 * (i % 3), new Image(grey));
            s.Append(" eg:").Append(Hex64(OffsetsHash(c)));
        }
        else
        {
            s.Append(" eg:-");
        }
        {
            C_OUTLINE c = C_OUTLINE.deep_copy(o);
            c.ComputeBinaryOffsets();
            s.Append(" eb:").Append(Hex64(OffsetsHash(c)));
        }
        int rw = b.width() + 2;
        int rh = b.height() + 2;
        if (rw * rh <= kMaxRenderArea)
        {
            Pix p1 = Pix.Create(rw, rh, 1);
            o.render(b.left() - 1, b.top() + 1, new Image(p1));
            s.Append(" rn:").Append(Hex64(PixHash(p1)));
            Pix p2 = Pix.Create(rw, rh, 1);
            o.render_outline(b.left() - 1, b.top() + 1, new Image(p2));
            s.Append(" ro:").Append(Hex64(PixHash(p2)));
        }
        else
        {
            s.Append(" rn:- ro:-");
        }
        if (len <= kMaxTransformSteps)
        {
            ulong h = kBasis;
            FCOORD[] rots =
            {
                new FCOORD(0.0f, 1.0f), new FCOORD(-1.0f, 0.0f), new FCOORD(0.0f, -1.0f),
                new FCOORD(1.0f, 0.0f),
            };
            foreach (FCOORD r in rots)
            {
                C_OUTLINE rotated = new C_OUTLINE(o, r);
                Mix(ref h, (long)OutlineHash(rotated));
            }
            s.Append(" rot:").Append(Hex64(h));
            DIR128[] dirs = new DIR128[len];
            for (int k = 0; k < len; ++k)
            {
                dirs[k] = new DIR128((short)(o.chain_code(k) << 5));
            }
            C_OUTLINE built = new C_OUTLINE(o.start_pos(), dirs, (short)len);
            s.Append(" dir:").Append(Hex64(OutlineHash(built)));
            C_OUTLINE c = C_OUTLINE.deep_copy(o);
            c.reverse();
            ulong hr = OutlineHash(c);
            Mix(ref hr, c.area());
            Mix(ref hr, c.outer_area());
            s.Append(" rev:").Append(Hex64(hr));
        }
        else
        {
            s.Append(" rot:- dir:- rev:-");
        }
        return s.ToString();
    }

    // ---- nesting and forest -------------------------------------------------------------------------

    private static void TreeHash(C_OUTLINE o, ref ulong h, int depth, ref int nodes, ref int maxdepth)
    {
        ++nodes;
        maxdepth = Math.Max(maxdepth, depth);
        Mix(ref h, (long)OutlineHash(o));
        Mix(ref h, o.area());
        C_OUTLINE_IT it = new C_OUTLINE_IT(o.child());
        int children = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            ++children;
        }
        Mix(ref h, children);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            TreeHash(it.Data(), ref h, depth + 1, ref nodes, ref maxdepth);
        }
    }

    private static void ForestHash(C_OUTLINE_LIST roots, ref ulong h, ref int nodes)
    {
        C_OUTLINE_IT it = new C_OUTLINE_IT(roots);
        int maxdepth = 0;
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            TreeHash(it.Data(), ref h, 0, ref nodes, ref maxdepth);
        }
    }

    // ---- one PDBLK variant --------------------------------------------------------------------------

    private static List<string> RunVariant(Pix bin, Pix? grey, Variant v)
    {
        PDBLK blk = new PDBLK((short)v.X0, (short)v.Y0, (short)v.X1, (short)v.Y1);
        if (v.Kind == "poly")
        {
            blk.set_poly_block(new POLY_BLOCK(MakeList(v.A), PolyBlockType.PT_FLOWING_TEXT));
        }
        else if (v.Kind == "sides")
        {
            blk.set_sides(MakeList(v.A), MakeList(v.B));
        }
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        ScanEdg.block_edges(new Image(bin), blk, it);

        List<C_OUTLINE> outs = new List<C_OUTLINE>();
        it.MoveToFirst();
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            outs.Add(it.Data());
        }
        int n = outs.Count;

        List<string> lines = new List<string>();
        lines.Add("L " + F(n));
        for (int i = 0; i < n; ++i)
        {
            if (v.Full)
            {
                lines.Add(OutlineLine(i, outs[i], grey));
            }
            else
            {
                StringBuilder s = new StringBuilder();
                TBOX b = outs[i].bounding_box();
                s.Append("O ").Append(F(i)).Append(' ').Append(F(outs[i].start_pos().x())).Append(' ')
                    .Append(F(outs[i].start_pos().y())).Append(' ').Append(F(outs[i].pathlength()))
                    .Append(' ').Append(StepsText(outs[i])).Append(' ').Append(F(b.left())).Append(' ')
                    .Append(F(b.bottom())).Append(' ').Append(F(b.right())).Append(' ')
                    .Append(F(b.top())).Append(' ').Append(F(outs[i].area())).Append(' ')
                    .Append(F(outs[i].perimeter())).Append(' ').Append(F(outs[i].outer_area()));
                lines.Add(s.ToString());
            }
        }

        if (v.Full)
        {
            if (n > kMaxNestingOutlines)
            {
                lines.Add("N skipped");
            }
            else
            {
                int[] parent = new int[n];
                for (int i = 0; i < n; ++i)
                {
                    parent[i] = -1;
                }
                for (int i = 0; i < n; ++i)
                {
                    TBOX bi = outs[i].bounding_box();
                    int best_area = 0;
                    for (int j = 0; j < n; ++j)
                    {
                        if (j == i)
                        {
                            continue;
                        }
                        TBOX bj = outs[j].bounding_box();
                        if (bj.contains(bi) && outs[i] < outs[j])
                        {
                            int a = bj.area();
                            if (parent[i] < 0 || a < best_area)
                            {
                                parent[i] = j;
                                best_area = a;
                            }
                        }
                    }
                    StringBuilder lt = new StringBuilder();
                    for (int k = 1; k <= 8; ++k)
                    {
                        int j = i + k;
                        if (j < n)
                        {
                            lt.Append(outs[i] < outs[j] ? '1' : '0');
                            lt.Append(outs[i] > outs[j] ? '1' : '0');
                        }
                    }
                    int wn = n > 1 ? outs[i].winding_number(outs[(i + 1) % n].start_pos()) : 0;
                    lines.Add("P " + F(i) + " " + F(parent[i]) + " " +
                              (lt.Length == 0 ? "-" : lt.ToString()) + " " + F(wn));
                }
                C_OUTLINE[] copies = new C_OUTLINE[n];
                for (int i = 0; i < n; ++i)
                {
                    copies[i] = C_OUTLINE.deep_copy(outs[i]);
                }
                C_OUTLINE_LIST roots = new C_OUTLINE_LIST();
                C_OUTLINE_IT root_it = new C_OUTLINE_IT(roots);
                for (int i = 0; i < n; ++i)
                {
                    if (parent[i] >= 0)
                    {
                        C_OUTLINE_IT child_it = new C_OUTLINE_IT(copies[parent[i]].child());
                        child_it.AddToEnd(copies[i]);
                    }
                    else
                    {
                        root_it.AddToEnd(copies[i]);
                    }
                }
                int ri = 0;
                C_OUTLINE_IT t_it = new C_OUTLINE_IT(roots);
                for (t_it.MarkCyclePt(); !t_it.CycledList(); t_it.Forward())
                {
                    C_OUTLINE r = t_it.Data();
                    ulong h = kBasis;
                    int nodes = 0;
                    int maxdepth = 0;
                    TreeHash(r, ref h, 0, ref nodes, ref maxdepth);
                    lines.Add("T " + F(ri++) + " " + F(r.area()) + " " + F(r.perimeter()) + " " +
                              F(r.outer_area()) + " " + (r.IsLegallyNested() ? "1" : "0") + " " +
                              F(nodes) + " " + F(maxdepth) + " " + Hex64(h));
                }
                // Deep copy of the forest (operator=), then RemoveSmallRecursive, then move.
                C_OUTLINE_LIST roots2 = new C_OUTLINE_LIST();
                C_OUTLINE_IT r2_it = new C_OUTLINE_IT(roots2);
                for (t_it.MarkCyclePt(); !t_it.CycledList(); t_it.Forward())
                {
                    r2_it.AddToEnd(C_OUTLINE.deep_copy(t_it.Data()));
                }
                {
                    ulong h = kBasis;
                    int nodes = 0;
                    ForestHash(roots2, ref h, ref nodes);
                    lines.Add("F " + F(nodes) + " " + Hex64(h));
                }
                C_OUTLINE_IT small_it = new C_OUTLINE_IT(roots2);
                for (small_it.MarkCyclePt(); !small_it.CycledList(); small_it.Forward())
                {
                    small_it.Data().RemoveSmallRecursive(3, small_it);
                }
                {
                    ulong h = kBasis;
                    int nodes = 0;
                    ForestHash(roots2, ref h, ref nodes);
                    int nroots = roots2.Length();
                    lines.Add("S " + F(nroots) + " " + F(nodes) + " " + Hex64(h));
                }
                for (small_it.MarkCyclePt(); !small_it.CycledList(); small_it.Forward())
                {
                    small_it.Data().move(new ICOORD(7, -3));
                }
                {
                    ulong h = kBasis;
                    int nodes = 0;
                    ForestHash(roots2, ref h, ref nodes);
                    lines.Add("M " + F(nodes) + " " + Hex64(h));
                }
            }
        }

        if (v.Full)
        {
            return lines;
        }
        ulong d = kBasis;
        foreach (string l in lines)
        {
            foreach (char c in l)
            {
                Mix(ref d, c);
            }
            Mix(ref d, '\n');
        }
        return new List<string> { "D " + F(lines.Count) + " " + Hex64(d) };
    }

    // ---- FakeOutline and the DIR128 constructor ---------------------------------------------------------

    private static List<string> RunFake()
    {
        List<string> result = new List<string>();
        TBOX[] boxes =
        {
            new TBOX(0, 0, 10, 10), new TBOX(2, 2, 6, 6), new TBOX(5, 5, 20, 8),
            new TBOX(30, 30, 31, 31), new TBOX(1, 1, 9, 9),
        };
        C_OUTLINE_LIST list = new C_OUTLINE_LIST();
        foreach (TBOX b in boxes)
        {
            C_OUTLINE.FakeOutline(b, list);
        }
        List<C_OUTLINE> outs = new List<C_OUTLINE>();
        C_OUTLINE_IT it = new C_OUTLINE_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            outs.Add(it.Data());
        }
        for (int i = 0; i < outs.Count; ++i)
        {
            C_OUTLINE o = outs[i];
            TBOX b = o.bounding_box();
            StringBuilder s = new StringBuilder();
            s.Append("K ").Append(F(i)).Append(' ').Append(F(b.left())).Append(' ').Append(F(b.bottom()))
                .Append(' ').Append(F(b.right())).Append(' ').Append(F(b.top())).Append(' ')
                .Append(F(o.pathlength())).Append(' ').Append(F(o.area())).Append(' ')
                .Append(F(o.perimeter())).Append(' ').Append(F(o.outer_area())).Append(' ')
                .Append(F(o.count_transitions(1))).Append(' ').Append(F(o.turn_direction())).Append(' ')
                .Append(o.IsLegallyNested() ? "1" : "0").Append(' ').Append(F(o.start_pos().x()))
                .Append(' ').Append(F(o.start_pos().y()));
            for (int j = 0; j < outs.Count; ++j)
            {
                s.Append(o < outs[j] ? '1' : '0');
            }
            result.Add(s.ToString());
        }
        return result;
    }

    private static List<string> RunWalks()
    {
        List<string> result = new List<string>();
        for (int k = 0; k < 300; ++k)
        {
            Rng g = new Rng { state = unchecked((ulong)(k + 1) * 0x9E3779B97F4A7C15UL + 0x5555UL) };
            g.Next();
            g.Next();
            int w = g.Range(1, 6);
            int h = g.Range(1, 6);
            List<int> dirs = new List<int>();
            for (int i = 0; i < h; ++i)
            {
                dirs.Add(3);
            }
            for (int i = 0; i < w; ++i)
            {
                dirs.Add(0);
            }
            for (int i = 0; i < h; ++i)
            {
                dirs.Add(1);
            }
            for (int i = 0; i < w; ++i)
            {
                dirs.Add(2);
            }
            int spikes = g.Range(0, 4);
            for (int i = 0; i < spikes; ++i)
            {
                int at = g.Range(0, dirs.Count);
                int d = g.Range(0, 3);
                dirs.Insert(at, (d + 2) % 4);
                dirs.Insert(at, d);
            }
            int shift = g.Range(0, dirs.Count - 1);
            List<int> rotated = new List<int>(dirs.Count);
            for (int i = 0; i < dirs.Count; ++i)
            {
                rotated.Add(dirs[(i + shift) % dirs.Count]);
            }
            dirs = rotated;
            int start_x = g.Range(10, 100);
            int start_y = g.Range(10, 100);
            ICOORD start = new ICOORD((short)start_x, (short)start_y);
            DIR128[] steps = new DIR128[dirs.Count];
            int dx = 0;
            int dy = 0;
            for (int i = 0; i < dirs.Count; ++i)
            {
                steps[i] = new DIR128((short)(dirs[i] << 5));
                ICOORD st = C_OUTLINE.chain_step(dirs[i]);
                dx += st.x();
                dy += st.y();
            }
            if (dx != 0 || dy != 0)
            {
                result.Add("X " + F(k));
                continue;
            }
            C_OUTLINE o = new C_OUTLINE(start, steps, (short)steps.Length);
            result.Add("W " + F(k) + " " + F(steps.Length) + " " + Hex64(OutlineHash(o)) + " " +
                       F(o.area()) + " " + F(o.turn_direction()));
        }
        return result;
    }

    // ---- driver -------------------------------------------------------------------------------------------

    private static bool IsMarker(string line)
    {
        return line.StartsWith("V ", StringComparison.Ordinal) ||
               line.StartsWith("I ", StringComparison.Ordinal) ||
               line.StartsWith("FAKE", StringComparison.Ordinal) ||
               line.StartsWith("WALK", StringComparison.Ordinal) ||
               line.StartsWith("END ", StringComparison.Ordinal);
    }

    private static string? Env(string name)
    {
        string? value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static bool IsCi()
    {
        return string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static void Compare(List<string> actual, string[] expected, ref int pos, string what)
    {
        int count = 0;
        int start = pos;
        while (pos < expected.Length && !IsMarker(expected[pos]))
        {
            pos++;
            count++;
        }
        for (int i = 0; i < Math.Min(count, actual.Count); i++)
        {
            if (expected[start + i] != actual[i])
            {
                Assert.Fail($"{what}: line {i} (file line {start + i + 1}) differs.\nexpected: {expected[start + i]}\nactual:   {actual[i]}");
            }
        }
        Assert.True(actual.Count == count,
            $"{what}: expected {count} lines, actual {actual.Count}.");
    }

    [Fact]
    public void BlockEdgesMatchNativeOutlines()
    {
        string? expectedPath = Env("TESS_OUTLINES_EXPECTED");
        string? reference = Env("TESS_OUTLINES_REFERENCE");
        string? binarize = Env("TESS_BINARIZE_REFERENCE");
        if (expectedPath == null || reference == null || binarize == null)
        {
            Assert.False(IsCi(),
                "TESS_OUTLINES_EXPECTED, TESS_OUTLINES_REFERENCE and TESS_BINARIZE_REFERENCE must be set in CI.");
            return;
        }
        Assert.True(File.Exists(expectedPath), $"Missing outlines reference: {expectedPath}");

        string[] expected = File.ReadAllLines(expectedPath);
        int pos = 0;
        int images = 0;
        int corpusImages = 0;
        int variants = 0;
        long outlines = 0;
        string key = "";
        Pix? bin = null;
        Pix? grey = null;
        bool ended = false;
        while (pos < expected.Length && !ended)
        {
            string line = expected[pos];
            if (line.StartsWith("I ", StringComparison.Ordinal))
            {
                string[] t = line.Split(' ');
                key = t[1];
                bool hasGrey = t[4] == "1";
                string binPath;
                string greyPath;
                if (key.StartsWith("binarize/", StringComparison.Ordinal))
                {
                    string name = key.Substring("binarize/".Length);
                    binPath = Path.Combine(binarize, name);
                    string stem = name.Substring(0, name.Length - 4);
                    int last = stem.LastIndexOf("__", StringComparison.Ordinal);
                    greyPath = Path.Combine(reference, "grey", stem.Substring(0, last) + ".pgm");
                    corpusImages++;
                }
                else
                {
                    binPath = Path.Combine(reference, key);
                    greyPath = Path.Combine(reference, key.Substring(0, key.Length - 4) + ".pgm");
                }
                Assert.True(File.Exists(binPath), $"Missing image {binPath}");
                bin = Pix.Read(binPath);
                Assert.Equal(1, bin.Depth);
                Assert.Equal(int.Parse(t[2], CultureInfo.InvariantCulture), bin.Width);
                Assert.Equal(int.Parse(t[3], CultureInfo.InvariantCulture), bin.Height);
                grey = null;
                if (hasGrey)
                {
                    Assert.True(File.Exists(greyPath), $"Missing grey image {greyPath}");
                    grey = Pix.Read(greyPath);
                    Assert.Equal(8, grey.Depth);
                    Assert.Equal(bin.Width, grey.Width);
                    Assert.Equal(bin.Height, grey.Height);
                }
                images++;
                pos++;
            }
            else if (line.StartsWith("V ", StringComparison.Ordinal))
            {
                Variant v = ParseVariant(line);
                pos++;
                List<string> actual = RunVariant(bin!, grey, v);
                variants++;
                outlines += actual.Count;
                Compare(actual, expected, ref pos, $"{key} [{line}]");
            }
            else if (line.StartsWith("FAKE", StringComparison.Ordinal))
            {
                pos++;
                Compare(RunFake(), expected, ref pos, "FakeOutline");
            }
            else if (line.StartsWith("WALK", StringComparison.Ordinal))
            {
                pos++;
                Compare(RunWalks(), expected, ref pos, "DIR128 walks");
            }
            else if (line.StartsWith("END ", StringComparison.Ordinal))
            {
                Assert.Equal(images, int.Parse(line.Substring(4), CultureInfo.InvariantCulture));
                ended = true;
            }
            else
            {
                Assert.Fail($"Unexpected line {pos + 1} in the reference: {line}");
            }
        }
        Assert.True(ended, "The reference has no END line.");
        Assert.True(images >= 100, $"Only {images} images in the reference.");
        Assert.Equal(45, corpusImages);
        output.WriteLine($"images {images}, variants {variants}, result lines {outlines}");
    }
}
