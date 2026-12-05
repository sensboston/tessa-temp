// Differential test for ratings (BLOB_CHOICE, BLOB_CHOICE_LIST, WERD_CHOICE, MATRIX, MATRIX_COORD)
// against the real upstream ratngs.cpp and matrix.cpp (tests/native/ratngs/harness.cpp).
//
// The harness runs random scenarios on the LSTM unicharset of real models (eng, hin, ara in fast
// and best, chi_sim fast) and on a small synthetic unicharset with Han, Hiragana and Katakana. A
// scenario applies random operations with an LCG to two words and a ratings matrix and, after each
// operation, prints "H scenario op code hash" with the hash of a text that holds the result of the
// operation and the complete state (floats by their bits). This test repeats every scenario on the
// port and must write the identical lines. The scenario code is mirrored from the harness: keep
// both files in step.
//
// TESS_RATNGS_EXPECTED names the harness output, TESS_CORPUS_DIR the corpus with the models. In CI a
// missing reference is a failure; locally the test is skipped. TESS_RATNGS_FULL=1 (together with the
// harness variable RATNGS_FULL) writes the text of every operation, for debugging a mismatch.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Xunit.Abstractions;
using BLOB_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>.Iterator;
using BLOB_CHOICE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>;

namespace Tesseract.Tests.CCStruct;

public sealed class RatngsDifferentialTests
{
    private const int kFullScenarios = 8;
    private const int kNumOps = 31;

    private readonly ITestOutputHelper output;

    public RatngsDifferentialTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    // ---- helpers mirrored from the harness ------------------------------------------------------

    private struct Rng
    {
        private ulong s;

        internal Rng(ulong seed)
        {
            s = seed;
        }

        internal uint Next()
        {
            unchecked
            {
                s = s * 6364136223846793005UL + 1442695040888963407UL;
            }
            return (uint)(s >> 33);
        }

        internal uint Below(uint n)
        {
            return Next() % n;
        }

        internal uint Below(int n)
        {
            return Next() % (uint)n;
        }
    }

    private static string I(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string U(uint value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Bits(float f)
    {
        return BitConverter.SingleToInt32Bits(f).ToString("x8", CultureInfo.InvariantCulture);
    }

    private static string Hex(byte[] bytes)
    {
        var sb = new StringBuilder();
        foreach (var b in bytes)
        {
            sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }

    private static string Flag(bool value)
    {
        return value ? "1" : "0";
    }

    private static float Div(uint n, float d)
    {
        return (float)n / d;
    }

    private static string DumpWord(string tag, WERD_CHOICE w)
    {
        var t = new StringBuilder();
        t.Append("W ").Append(tag).Append(" len=").Append(U(w.length())).Append(" ids=");
        for (uint i = 0; i < w.length(); ++i)
        {
            t.Append(I(w.unichar_id(i))).Append(',');
        }
        t.Append(" st=");
        for (uint i = 0; i < w.length(); ++i)
        {
            t.Append(U(w.state(i))).Append(',');
        }
        t.Append(" ce=");
        for (uint i = 0; i < w.length(); ++i)
        {
            t.Append(Bits(w.certainty(i))).Append(',');
        }
        t.Append(" sp=");
        for (uint i = 0; i < w.length(); ++i)
        {
            t.Append(I((int)w.BlobPosition(i))).Append(',');
        }
        t.Append(" r=").Append(Bits(w.rating()));
        t.Append(" c=").Append(Bits(w.certainty()));
        t.Append(" f=").Append(Bits(w.adjust_factor()));
        t.Append(" x=").Append(Bits(w.min_x_height())).Append(',').Append(Bits(w.max_x_height()));
        t.Append(" p=").Append(I(w.permuter()));
        t.Append(" a=").Append(Flag(w.dangerous_ambig_found()));
        t.Append(" o=").Append(Flag(w.unichars_in_script_order()));
        t.Append(" s=").Append(Hex(w.unichar_string()));
        t.Append(" l=").Append(Hex(w.unichar_lengths()));
        t.Append('\n');
        return t.ToString();
    }

    private static string DumpChoice(BLOB_CHOICE c)
    {
        MATRIX_COORD cell = c.matrix_cell();
        return "C u=" + I(c.unichar_id()) + " r=" + Bits(c.rating()) + " c=" + Bits(c.certainty()) +
               " f=" + I(c.fontinfo_id()) + "," + I(c.fontinfo_id2()) + " s=" + I(c.script_id()) +
               " m=" + I(cell.col) + "," + I(cell.row) + " x=" + Bits(c.min_xheight()) + "," +
               Bits(c.max_xheight()) + " y=" + Bits(c.yshift()) + " k=" + I((int)c.classifier()) + "\n";
    }

    private static string DumpList(string tag, BLOB_CHOICE_LIST? list)
    {
        if (list == null)
        {
            return "L " + tag + " null\n";
        }
        var t = new StringBuilder();
        t.Append("L ").Append(tag).Append(" n=").Append(I(list.Length())).Append('\n');
        var it = new BLOB_CHOICE_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            t.Append(DumpChoice(it.Data()));
        }
        return t.ToString();
    }

    private static string DumpMatrix(string tag, MATRIX m)
    {
        var t = new StringBuilder();
        t.Append("M ").Append(tag).Append(" dim=").Append(I(m.dimension())).Append(" band=")
            .Append(I(m.bandwidth())).Append(" d1=").Append(I(m.Dim1)).Append(" d2=").Append(I(m.Dim2))
            .Append('\n');
        for (int col = 0; col < m.dimension(); ++col)
        {
            for (int j = 0; j < m.bandwidth(); ++j)
            {
                BLOB_CHOICE_LIST? cell = m.get(col, col + j);
                if (cell != null)
                {
                    t.Append(DumpList(I(col) + "," + I(col + j), cell));
                }
            }
        }
        return t.ToString();
    }

    private static BLOB_CHOICE MakeChoice(ref Rng r, int unichar_count)
    {
        int id = (int)r.Below(unichar_count);
        float rating = Div(r.Below(2000), 10.0f);
        float cert = -Div(r.Below(250), 10.0f);
        int script = (int)r.Below(6) - 1;
        float minx = Div(r.Below(100), 4.0f);
        float maxx = minx + Div(r.Below(100), 4.0f);
        float yshift = (float)((int)r.Below(41) - 20) / 4.0f;
        var classifier = (BlobChoiceClassifier)r.Below(5);
        return new BLOB_CHOICE(id, rating, cert, script, minx, maxx, yshift, classifier);
    }

    private static BLOB_CHOICE_LIST MakeList(ref Rng r, int unichar_count, int col, int row)
    {
        var list = new BLOB_CHOICE_LIST();
        var it = new BLOB_CHOICE_IT(list);
        uint n = r.Below(5);
        for (uint i = 0; i < n; ++i)
        {
            BLOB_CHOICE choice = MakeChoice(ref r, unichar_count);
            choice.set_matrix_cell(col, row);
            it.AddToEnd(choice);
        }
        return list;
    }

    // Picks a valid cell of the matrix: col in [0, dim), row in [col, min(dim - 1, col + band - 1)].
    private static void PickCell(ref Rng r, MATRIX m, out int col, out int row)
    {
        int dim = m.dimension();
        int band = m.bandwidth();
        col = (int)r.Below(dim);
        int maxrow = col + band - 1;
        if (maxrow > dim - 1)
        {
            maxrow = dim - 1;
        }
        row = col + (int)r.Below(maxrow - col + 1);
    }

    private static void FillCell(ref Rng r, MATRIX m, int unichar_count)
    {
        PickCell(ref r, m, out int col, out int row);
        m.put(col, row, MakeList(ref r, unichar_count, col, row));
    }

    // The blobs of a TWERD as rectangles (the harness builds real TBLOBs with one rectangular
    // outline each).
    private sealed class TestTwerd : ITwerdBlobBoxes
    {
        internal readonly List<TBOX> Blobs = new List<TBOX>();

        public int NumBlobs()
        {
            return Blobs.Count;
        }

        public TBOX BlobBoundingBox(int index)
        {
            return Blobs[index];
        }
    }

    private static TestTwerd MakeTwerd(ref Rng r, uint count)
    {
        var word = new TestTwerd();
        for (uint i = 0; i < count; ++i)
        {
            int left = (int)r.Below(200) - 100;
            int width = 1 + (int)r.Below(50);
            int bottom = (int)r.Below(460) - 300;
            int height = 1 + (int)r.Below(100);
            int right = left + width;
            int top = bottom + height;
            word.Blobs.Add(new TBOX((short)left, (short)bottom, (short)right, (short)top));
        }
        return word;
    }

    private static int CStrLen(byte[] text)
    {
        int index = Array.IndexOf(text, (byte)0);
        return index < 0 ? text.Length : index;
    }

    // A string of up to 6 unichars of the set. With lengths the special unichars are replaced by
    // the first normal one and the byte length of each unichar is recorded.
    private static List<byte> RandomString(ref Rng r, UNICHARSET u, List<byte>? lengths)
    {
        var s = new List<byte>();
        uint n = r.Below(7);
        for (uint i = 0; i < n; ++i)
        {
            int id = (int)r.Below(u.size());
            if (lengths != null && id < (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT)
            {
                id = (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT;
            }
            byte[] text = u.id_to_unichar(id);
            int text_length = CStrLen(text);
            lengths?.Add((byte)text_length);
            for (int k = 0; k < text_length; ++k)
            {
                s.Add(text[k]);
            }
        }
        if (lengths == null && r.Below(5) == 0)
        {
            s.Add((byte)'~');
        }
        return s;
    }

    private static string RunOp(ref Rng r, UNICHARSET u, uint code, ref WERD_CHOICE A, ref WERD_CHOICE B,
                                ref MATRIX M)
    {
        int unichar_count = (int)u.size();
        bool pick_a = r.Below(2) == 0;
        ref WERD_CHOICE T = ref (pick_a ? ref A : ref B);
        ref WERD_CHOICE O = ref (pick_a ? ref B : ref A);
        var res = new StringBuilder();
        switch (code)
        {
            case 0:
            case 1:
            case 2:
            case 3:
            {
                int id = (int)r.Below(unichar_count);
                int blob = 1 + (int)r.Below(4);
                float rating = Div(r.Below(2000), 10.0f);
                float cert = -Div(r.Below(250), 10.0f);
                T.append_unichar_id(id, blob, rating, cert);
                break;
            }
            case 4:
            {
                if (T.length() > 0)
                {
                    uint start = r.Below(T.length());
                    int num = (int)r.Below(T.length() - start + 1);
                    T.remove_unichar_ids(start, num);
                }
                break;
            }
            case 5:
            {
                if (T.length() > 0)
                {
                    T.remove_last_unichar_id();
                }
                break;
            }
            case 6:
            {
                if (T.length() > 0)
                {
                    T.remove_unichar_id(r.Below(T.length()));
                }
                break;
            }
            case 7:
                T.reverse_and_mirror_unichar_ids();
                break;
            case 8:
                T.operator_plus_assign(O);
                break;
            case 9:
                T.operator_assign(O);
                break;
            case 10:
                T = new WERD_CHOICE(O);
                break;
            case 11:
            {
                bool small_caps = r.Below(2) == 0;
                uint count;
                if (r.Below(3) != 0)
                {
                    count = T.TotalOfStates();
                    if (count > 60)
                    {
                        count = 60;
                    }
                }
                else
                {
                    count = r.Below(6);
                }
                TestTwerd word = MakeTwerd(ref r, count);
                T.SetScriptPositions(small_caps, word, 0);
                break;
            }
            case 12:
                T.SetAllScriptPositions((ScriptPos)r.Below(4));
                break;
            case 13:
            {
                int id = (int)r.Below(unichar_count);
                res.Append("R top=").Append(I(T.GetTopScriptID()));
                res.Append(" total=").Append(U(T.TotalOfStates()));
                res.Append(" contains=").Append(Flag(T.contains_unichar_id(id)));
                res.Append(" rtl=").Append(Flag(T.has_rtl_unichar_id()));
                res.Append(" spaces=").Append(Flag(T.IsAllSpaces()));
                res.Append(" nonspace=").Append(Flag(T.ContainsAnyNonSpaceDelimited()));
                res.Append(" eq=").Append(Flag(Ratngs.EqualIgnoringCaseAndTerminalPunct(T, O))).Append('\n');
                T.punct_stripped(out uint start, out uint end);
                T.GetNonSuperscriptSpan(out int sstart, out int send);
                res.Append("R stripped=").Append(U(start)).Append(',').Append(U(end));
                res.Append(" superspan=").Append(I(sstart)).Append(',').Append(I(send));
                res.Append(" name=").Append(T.permuter_name());
                res.Append(" name2=").Append(WERD_CHOICE.permuter_name((byte)r.Below(13))).Append('\n');
                if (T.length() > 0)
                {
                    uint index = r.Below(T.length());
                    MATRIX_COORD coord = T.MatrixCoord(index);
                    res.Append("R index=").Append(U(index)).Append(" pos=").Append(I((int)T.BlobPosition(index)));
                    res.Append(" coord=").Append(I(coord.col)).Append(',').Append(I(coord.row));
                    res.Append(" dbg=").Append(T.debug_string()).Append('\n');
                }
                int bottom = (int)r.Below(460) - 300;
                int left = (int)r.Below(200) - 100;
                int width = 1 + (int)r.Below(50);
                int height = 1 + (int)r.Below(100);
                var box = new TBOX((short)left, (short)bottom, (short)(left + width), (short)(bottom + height));
                int posof_id = (int)r.Below(unichar_count);
                res.Append("R posof=").Append(I((int)WERD_CHOICE.ScriptPositionOf(false, u, box, posof_id)))
                    .Append('\n');
                break;
            }
            case 14:
            {
                uint start = r.Below(T.length() + 1);
                uint end = r.Below(T.length() + 1);
                WERD_CHOICE copy = T.shallow_copy(start, end);
                res.Append(DumpWord("SC", copy));
                break;
            }
            case 15:
            {
                uint sub = r.Below(9);
                int id = (int)r.Below(unichar_count);
                int blob = 1 + (int)r.Below(4);
                float rating = Div(r.Below(2000), 10.0f);
                float cert = -Div(r.Below(250), 10.0f);
                float value = Div(r.Below(5000), 8.0f);
                if (sub == 0 && T.length() > 0)
                {
                    T.set_unichar_id(id, r.Below(T.length()));
                }
                else if (sub == 1 && T.length() > 0)
                {
                    T.set_unichar_id(id, blob, rating, cert, r.Below(T.length()));
                }
                else if (sub == 2 && T.length() > 0)
                {
                    BLOB_CHOICE choice = MakeChoice(ref r, unichar_count);
                    T.set_blob_choice(r.Below(T.length()), blob, choice);
                }
                else if (sub == 3)
                {
                    T.set_rating(rating);
                    T.set_certainty(cert);
                }
                else if (sub == 4)
                {
                    T.set_permuter((byte)r.Below(13));
                }
                else if (sub == 5)
                {
                    T.set_adjust_factor(value);
                }
                else if (sub == 6)
                {
                    T.set_x_heights(value, value + rating);
                }
                else if (sub == 7)
                {
                    T.set_dangerous_ambig_found_(r.Below(2) == 0);
                }
                else if (sub == 8)
                {
                    T.set_unichars_in_script_order(r.Below(2) == 0);
                }
                break;
            }
            case 16:
                T.UpdateStateForSplit((int)r.Below(T.TotalOfStates() + 2));
                break;
            case 17:
                T.make_bad();
                break;
            case 18:
            {
                uint n = r.Below(10);
                T.init(n);
                uint k = r.Below(n + 1);
                for (uint i = 0; i < k; ++i)
                {
                    int id = (int)r.Below(unichar_count);
                    int blob = 1 + (int)r.Below(4);
                    float rating = Div(r.Below(2000), 10.0f);
                    float cert = -Div(r.Below(250), 10.0f);
                    T.append_unichar_id_space_allocated(id, blob, rating, cert);
                }
                break;
            }
            case 19:
            {
                List<byte> s = RandomString(ref r, u, null);
                T = new WERD_CHOICE(s.ToArray(), u);
                break;
            }
            case 20:
            {
                var lengths = new List<byte>();
                List<byte> s = RandomString(ref r, u, lengths);
                lengths.Add(0);
                bool use_lengths = r.Below(4) != 0;
                float rating = Div(r.Below(2000), 10.0f);
                float cert = -Div(r.Below(250), 10.0f);
                byte perm = (byte)r.Below(13);
                if (use_lengths)
                {
                    T = new WERD_CHOICE(s.ToArray(), lengths.ToArray(), rating, cert, perm, u);
                }
                else
                {
                    // All unichars of length 1: only a string of single-byte characters is meaningful.
                    var ascii = new List<byte>();
                    foreach (byte c in s)
                    {
                        if (c < 0x80)
                        {
                            ascii.Add(c);
                        }
                    }
                    T = new WERD_CHOICE(ascii.ToArray(), null, rating, cert, perm, u);
                }
                break;
            }
            case 21:
            {
                uint sub = r.Below(7);
                BLOB_CHOICE c1 = MakeChoice(ref r, unichar_count);
                BLOB_CHOICE c2 = MakeChoice(ref r, unichar_count);
                if (sub == 0)
                {
                    res.Append(DumpChoice(c1));
                }
                else if (sub == 1)
                {
                    var copy = new BLOB_CHOICE(c1);
                    copy.set_rating(Div(r.Below(100), 3.0f));
                    res.Append(DumpChoice(c1)).Append(DumpChoice(copy));
                }
                else if (sub == 2)
                {
                    int mc = (int)r.Below(9);
                    int mr = (int)r.Below(9);
                    c1.set_matrix_cell(mc, mr);
                    BLOB_CHOICE deep = BLOB_CHOICE.deep_copy(c1);
                    res.Append(DumpChoice(deep));
                }
                else if (sub == 3)
                {
                    float x_height = Div(r.Below(100), 2.0f);
                    res.Append("A agree=").Append(Flag(c1.PosAndSizeAgree(c2, x_height, false)));
                    res.Append(" agree2=").Append(Flag(c2.PosAndSizeAgree(c1, x_height, false))).Append('\n');
                    res.Append(DumpChoice(c1)).Append(DumpChoice(c2));
                }
                else if (sub == 4)
                {
                    c1.set_unichar_id((int)r.Below(unichar_count));
                    c1.set_rating(Div(r.Below(100), 7.0f));
                    c1.set_certainty(-Div(r.Below(100), 7.0f));
                    c1.set_script((int)r.Below(6));
                    int mc = (int)r.Below(9);
                    int mr = (int)r.Below(9);
                    c1.set_matrix_cell(mc, mr);
                    c1.set_classifier((BlobChoiceClassifier)r.Below(5));
                    res.Append(DumpChoice(c1));
                }
                else if (sub == 5)
                {
                    res.Append("A adapted=").Append(Flag(c1.IsAdapted())).Append(',').Append(Flag(c2.IsAdapted()));
                    res.Append(" classified=").Append(Flag(c1.IsClassified())).Append(',').Append(Flag(c2.IsClassified()));
                    res.Append(" sort=").Append(I(BLOB_CHOICE.SortByRating(c1, c2))).Append(',')
                        .Append(I(BLOB_CHOICE.SortByRating(c2, c1))).Append('\n');
                }
                else
                {
                    BLOB_CHOICE_LIST list = MakeList(ref r, unichar_count, 0, 0);
                    int id = (int)r.Below(unichar_count);
                    if (r.Below(2) == 0 && !list.Empty())
                    {
                        var it = new BLOB_CHOICE_IT(list);
                        int steps = (int)r.Below(list.Length());
                        for (int i = 0; i < steps; ++i)
                        {
                            it.Forward();
                        }
                        id = it.Data().unichar_id();
                    }
                    BLOB_CHOICE? found = Ratngs.FindMatchingChoice(id, list);
                    res.Append(DumpList("list", list));
                    res.Append("A find=").Append(I(id)).Append('\n');
                    res.Append(found == null ? "null\n" : DumpChoice(found));
                }
                break;
            }
            case 22:
                FillCell(ref r, M, unichar_count);
                break;
            case 23:
            {
                PickCell(ref r, M, out int col, out int row);
                res.Append("Q classified=").Append(Flag(M.Classified(col, row))).Append(" at ").Append(I(col))
                    .Append(',').Append(I(row)).Append('\n');
                break;
            }
            case 24:
                M.IncreaseBandSize(1 + (int)r.Below(M.dimension() + 2));
                break;
            case 25:
                M = M.ConsumeAndMakeBigger((int)r.Below(M.dimension()));
                break;
            case 26:
            {
                MATRIX copy = M.DeepCopy();
                res.Append(DumpMatrix("copy", copy));
                if (r.Below(2) == 0)
                {
                    M = copy;
                }
                break;
            }
            case 27:
            {
                int c = (int)r.Below(M.dimension() + 2);
                int rr = c + (int)r.Below(M.bandwidth() + 2);
                var coord = new MATRIX_COORD(c, rr);
                res.Append("K valid=").Append(Flag(coord.Valid(M))).Append(" at ").Append(I(c)).Append(',')
                    .Append(I(rr)).Append('\n');
                coord.MapForSplit((int)r.Below(M.dimension() + 1));
                res.Append("K mapped=").Append(I(coord.col)).Append(',').Append(I(coord.row)).Append('\n');
                break;
            }
            case 28:
            {
                if (T.length() > 0)
                {
                    uint index = r.Below(T.length());
                    MATRIX_COORD coord = T.MatrixCoord(index);
                    if (coord.Valid(M))
                    {
                        BLOB_CHOICE_LIST list = T.blob_choices(index, M);
                        res.Append("B index=").Append(U(index)).Append(" at ").Append(I(coord.col)).Append(',')
                            .Append(I(coord.row)).Append('\n');
                        res.Append(DumpList("blob_choices", list));
                    }
                }
                break;
            }
            case 29:
            {
                int dimension = 1 + (int)r.Below(5);
                int bandwidth = 1 + (int)r.Below(4);
                var other = new MATRIX(dimension, bandwidth);
                uint fills = r.Below(4);
                for (uint i = 0; i < fills; ++i)
                {
                    FillCell(ref r, other, unichar_count);
                }
                M.AttachOnCorner(other);
                res.Append(DumpMatrix("other", other));
                break;
            }
            case 30:
            {
                // qsort of the choices of a cell by rating, as the legacy code does with
                // SortByRating. The ratings are made distinct first, so that the order does not
                // depend on the algorithm.
                PickCell(ref r, M, out int col, out int row);
                BLOB_CHOICE_LIST? cell = M.get(col, row);
                if (cell != null && cell.Length() > 1)
                {
                    var items = new List<BLOB_CHOICE>();
                    var it = new BLOB_CHOICE_IT(cell);
                    for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
                    {
                        items.Add(it.Data());
                    }
                    for (int i = 0; i < items.Count; ++i)
                    {
                        items[i].set_rating((float)(r.Below(1000) * 8 + (uint)i));
                    }
                    var array = items.ToArray();
                    StdAlgorithms.QSort<BLOB_CHOICE>(array, 8, BLOB_CHOICE.SortByRating);
                    res.Append("O at ").Append(I(col)).Append(',').Append(I(row)).Append('\n');
                    foreach (BLOB_CHOICE item in array)
                    {
                        res.Append(DumpChoice(item));
                    }
                }
                break;
            }
            default:
                break;
        }
        return res.ToString();
    }

    private static void RunScenarios(UNICHARSET u, ulong seed, int scenarios, bool full, List<string> lines)
    {
        // The tops and bottoms of the unichars decide the script position of a blob.
        var tb = new Rng(seed ^ 0x1234567UL);
        for (int id = 0; id < (int)u.size(); ++id)
        {
            int min_bottom = (int)tb.Below(60);
            int max_bottom = min_bottom + (int)tb.Below(60);
            int min_top = 60 + (int)tb.Below(120);
            int max_top = min_top + (int)tb.Below(60);
            u.set_top_bottom(id, min_bottom, max_bottom, min_top, max_top);
        }
        for (int sc = 0; sc < scenarios; ++sc)
        {
            var r = new Rng(unchecked(seed + (ulong)sc * 1000003UL));
            var A = new WERD_CHOICE(u);
            var Bw = new WERD_CHOICE(u);
            int dimension = 3 + (int)r.Below(5);
            int bandwidth = 1 + (int)r.Below(4);
            var M = new MATRIX(dimension, bandwidth);
            int ops = 12 + (int)r.Below(20);
            lines.Add("S " + I(sc) + " ops=" + I(ops));
            for (int op = 0; op < ops; ++op)
            {
                uint code = r.Below(kNumOps);
                string text = RunOp(ref r, u, code, ref A, ref Bw, ref M);
                text += DumpWord("A", A);
                text += DumpWord("B", Bw);
                text += DumpMatrix("M", M);
                ulong h = 14695981039346656037UL;
                foreach (byte c in Encoding.UTF8.GetBytes(text))
                {
                    h ^= c;
                    unchecked
                    {
                        h *= 1099511628211UL;
                    }
                }
                lines.Add("H " + I(sc) + " " + I(op) + " " + U(code) + " " + h.ToString("x16", CultureInfo.InvariantCulture));
                if (full || sc < kFullScenarios)
                {
                    foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                    {
                        lines.Add(line);
                    }
                }
            }
        }
    }

    private static UNICHARSET BuildSynthetic()
    {
        var u = new UNICHARSET();
        string[] chars =
        {
            "a", "A", "1", "-", ".", "(", ")", "あ", "い", "ア", "イ", "漢", "字", "ב"
        };
        foreach (string c in chars)
        {
            u.unichar_insert(c);
        }
        int first = (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT;
        string[] scripts =
        {
            "Latin", "Latin", "Common", "Common", "Common", "Common", "Common", "Hiragana", "Hiragana",
            "Katakana", "Katakana", "Han", "Han", "Hebrew"
        };
        for (int i = 0; i < 14; ++i)
        {
            u.set_script(first + i, scripts[i]);
        }
        foreach (int i in new[] { 0, 1, 7, 8, 9, 10, 11, 12, 13 })
        {
            u.set_isalpha(first + i, true);
        }
        u.set_islower(first + 0, true);
        u.set_isupper(first + 1, true);
        u.set_other_case(first + 0, first + 1);
        u.set_other_case(first + 1, first + 0);
        u.set_isdigit(first + 2, true);
        foreach (int i in new[] { 3, 4, 5, 6 })
        {
            u.set_ispunctuation(first + i, true);
        }
        u.set_mirror(first + 5, first + 6);
        u.set_mirror(first + 6, first + 5);
        u.set_direction(first + 13, UNICHARSET.Direction.U_RIGHT_TO_LEFT);
        u.post_load_setup();
        return u;
    }

    private static UNICHARSET LoadLstmUnicharset(string path)
    {
        var manager = new TessdataManager();
        Assert.True(File.Exists(path), "Missing corpus model: " + path);
        Assert.True(manager.Init(path), "Could not initialize " + path);
        var file = new TFile();
        Assert.True(manager.GetComponent(TessdataType.TESSDATA_LSTM_UNICHARSET, file), "No lstm-unicharset in " + path);
        var bytes = new byte[file.RemainingBytes];
        Assert.Equal(bytes.Length, file.Read(bytes));
        var u = new UNICHARSET();
        Assert.True(u.load_from_inmemory_file(bytes), "Could not load the unicharset of " + path);
        return u;
    }

    // ---- the test ---------------------------------------------------------------------------------

    [Fact]
    public void RatingsMatchTheNativeReference()
    {
        string expectedPath = Environment.GetEnvironmentVariable("TESS_RATNGS_EXPECTED") ?? string.Empty;
        string corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(expectedPath) || string.IsNullOrWhiteSpace(corpus))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Fail("TESS_RATNGS_EXPECTED and TESS_CORPUS_DIR are required in CI.");
            }
            output.WriteLine("The ratings reference is not available; the differential test is skipped locally.");
            return;
        }
        Assert.True(File.Exists(expectedPath), "Missing reference file: " + expectedPath);
        bool full = Environment.GetEnvironmentVariable("TESS_RATNGS_FULL") == "1";
        string[] expected = File.ReadAllLines(expectedPath, new UTF8Encoding(false));
        int line = 0;
        int sections = 0;
        int scenariosTotal = 0;
        while (line < expected.Length && expected[line] != "END")
        {
            string[] header = expected[line].Split(' ');
            UNICHARSET u;
            ulong seed;
            int scenarios;
            string name;
            if (header[0] == "MODEL")
            {
                name = header[1];
                seed = ulong.Parse(header[2], CultureInfo.InvariantCulture);
                scenarios = int.Parse(header[3], CultureInfo.InvariantCulture);
                u = LoadLstmUnicharset(Path.Combine(corpus, name));
            }
            else
            {
                Assert.Equal("SYNTHETIC", header[0]);
                name = "synthetic";
                seed = ulong.Parse(header[1], CultureInfo.InvariantCulture);
                scenarios = int.Parse(header[2], CultureInfo.InvariantCulture);
                u = BuildSynthetic();
            }
            line++;
            var actual = new List<string> { "U " + I((int)u.size()) };
            RunScenarios(u, seed, scenarios, full, actual);
            for (int i = 0; i < actual.Count; ++i)
            {
                Assert.True(line + i < expected.Length, name + ": the reference ends early at line " + (i + 1));
                if (actual[i] != expected[line + i])
                {
                    Assert.Fail(name + ": first difference at output line " + (i + 1) + "\nexpected: " +
                                expected[line + i] + "\nactual:   " + actual[i]);
                }
            }
            line += actual.Count;
            sections++;
            scenariosTotal += scenarios;
        }
        Assert.Equal("END", expected[line]);
        Assert.True(sections >= 7);
        Assert.True(scenariosTotal >= 3000, "Fewer than 3000 scenarios in the reference: " + scenariosTotal);
        output.WriteLine(sections + " unicharsets, " + scenariosTotal + " scenarios compared.");
    }
}
