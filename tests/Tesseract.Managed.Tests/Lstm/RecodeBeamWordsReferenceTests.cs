// The words of the beam search: the managed LSTMRecognizer.RecognizeLine (the overload that fills a
// PointerVector of WERD_RES; RecodeBeamSearch.ExtractBestPathAsWords and InitializeWord) against the real
// upstream 5.5.5 one (tests/native/recodebeam/harness.cpp, written to recodebeam-words-expected.txt by
// tools/reference/250-recodebeam-reference.sh, dotproduct=generic).
//
// The cases are the line images of the recognize reference (fast and best models of eng, deu, ara and hin, plus
// the edge-case images). Every case runs in two variants (B: the Tesseract default, invert_threshold 0.7; R: the
// image rotated by 180 degrees, invert_threshold 0.0, so the outputs are noise and the words are cut at every
// kind of boundary), with and without the dictionary, and with lstm_choice_mode 0, 1 and 2 (lstm_choice_amount
// 5, 3 and 5). The line box is made from the index of the case (it moves with the index, also below zero).
// The managed side runs its own full pipeline from the line image (image preparation, network, beam search,
// words) and compares, bit for bit and word by word:
//  - the word: box, blanks, flags, script id, correct text, the fake blobs (boxes and outlines);
//  - best_choice and raw_choice: unichar ids, ratings and certainties (by bits), states, permuter, script
//    positions, the list of cooked choices;
//  - the ratings matrix: every cell with its BLOB_CHOICE list (all fields);
//  - the reject map, the flags and the numbers of the WERD_RES (space certainty, end, ...);
//  - the timesteps, the segmented timesteps and the symbol choices (counts and hashes).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Dict;
using Tesseract.Lstm;
using Xunit.Abstractions;
using BLOB_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>.Iterator;
using BLOB_CHOICE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>;
using C_BLOB_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>.Iterator;
using C_BLOB_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_BLOB>;
using C_OUTLINE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.C_OUTLINE>.Iterator;
using WERD_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.WERD_CHOICE>.Iterator;
using Pair =(byte[] first, float second);

namespace Tesseract.Tests.Lstm;

public sealed class RecodeBeamWordsReferenceTests
{
    private readonly ITestOutputHelper output;

    public RecodeBeamWordsReferenceTests(ITestOutputHelper output) => this.output = output;

    // The variants of the harness (kWordsVariants): name, invert_threshold, rotate the image by 180 degrees.
    private static readonly (char Name, float Threshold, bool Rotate)[] Variants =
    {
        ('B', 0.7f, false),
        ('R', 0.0f, true),
    };

    // lstm_choice_mode and lstm_choice_amount of the calls (kChoiceModes).
    private static readonly int[][] ChoiceModes = { new[] { 0, 5 }, new[] { 1, 3 }, new[] { 2, 5 } };

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    private sealed class Expected
    {
        // (case, variant, mode) -> ok and width of the network run.
        internal readonly Dictionary<string, (string Ok, string Width)> Network = new Dictionary<string, (string, string)>();

        // (case, variant, mode, choice mode) -> the lines of the run, WS to WE.
        internal readonly Dictionary<string, List<string>> Runs = new Dictionary<string, List<string>>();
        internal int Done;
        internal int DoneRuns;
    }

    private static Expected ParseExpected(string path)
    {
        var expected = new Expected();
        string[] lines = File.ReadAllLines(path, new UTF8Encoding(false));
        Assert.True(lines.Length > 2 && lines[0] == "HARNESS\twords\t1", "Bad header of " + path);
        for (int i = 1; i < lines.Length; ++i)
        {
            string[] f = lines[i].Split('\t');
            switch (f[0])
            {
                case "WV":
                    expected.Network[f[1] + "\t" + f[2] + "\t" + f[3]] = (f[4], f[5]);
                    break;
                case "DONE":
                    expected.Done = int.Parse(f[1], CultureInfo.InvariantCulture);
                    expected.DoneRuns = int.Parse(f[2], CultureInfo.InvariantCulture);
                    break;
                default:
                    string key = f[1] + "\t" + f[2] + "\t" + f[3] + "\t" + f[4];
                    if (!expected.Runs.TryGetValue(key, out List<string>? run))
                    {
                        run = new List<string>();
                        expected.Runs[key] = run;
                    }
                    run.Add(lines[i]);
                    break;
            }
        }
        Assert.True(expected.Done > 0, "The reference has no DONE row: the harness did not finish.");
        return expected;
    }

    private static List<CaseRow> ReadCases(string path)
    {
        var cases = new List<CaseRow>();
        foreach (string line in File.ReadAllLines(path))
        {
            string[] f = line.Split('\t');
            if (f.Length < 4 || f[0] == "id")
            {
                continue;
            }
            cases.Add(new CaseRow { Id = f[0], Quality = f[1], Lang = f[2], Image = f[3] });
        }
        return cases;
    }

    // ---- the dumps, mirrored from the harness (DumpWord and what it calls) ---------------------------

    private sealed class Fnv
    {
        internal ulong Hash = 14695981039346656037UL;

        internal void Byte(byte b)
        {
            Hash ^= b;
            Hash *= 1099511628211UL;
        }

        internal void U32(uint v)
        {
            for (int i = 0; i < 4; ++i)
            {
                Byte((byte)(v >> (8 * i)));
            }
        }

        internal void I32(int v) => U32(unchecked((uint)v));

        internal void F32(float v) => U32(unchecked((uint)BitConverter.SingleToInt32Bits(v)));

        internal void Str(byte[] bytes)
        {
            foreach (byte b in bytes)
            {
                Byte(b);
            }
            Byte(0);
        }

        internal string Hash16() => Hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static string N(long v) => v.ToString(CultureInfo.InvariantCulture);

    private static string Bits(float value) =>
        BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

    private static string Hex(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return "-";
        }
        var text = new StringBuilder();
        foreach (byte b in bytes)
        {
            text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private static string IntList(IReadOnlyList<int> values) =>
        values.Count == 0 ? "-" : string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    private static void HashChoices(Fnv f, List<List<Pair>> choices)
    {
        f.I32(choices.Count);
        foreach (List<Pair> step in choices)
        {
            f.I32(step.Count);
            foreach (Pair c in step)
            {
                f.Str(c.first);
                f.F32(c.second);
            }
        }
    }

    private static string BoxText(TBOX b) =>
        N(b.left()) + "," + N(b.bottom()) + "," + N(b.right()) + "," + N(b.top());

    private static string RejText(REJ r)
    {
        var s = new StringBuilder();
        for (int f = (int)REJ_FLAGS.R_TESS_FAILURE; f <= (int)REJ_FLAGS.R_MINIMAL_REJ_ACCEPT; ++f)
        {
            s.Append(r.flag((REJ_FLAGS)f) ? '1' : '0');
        }
        s.Append(r.display_char());
        s.Append(r.perm_rejected() ? 'p' : '-');
        s.Append(r.rejected() ? 'r' : '-');
        s.Append(r.accept_if_good_quality() ? 'g' : '-');
        s.Append(r.recoverable() ? 'v' : '-');
        return s.ToString();
    }

    private static string RejmapText(REJMAP m)
    {
        string s = N(m.length()) + "/" + N(m.accept_count()) + "/" + N(m.reject_count()) + "/" +
                   (m.recoverable_rejects() ? "1" : "0") + (m.quality_recoverable_rejects() ? "1" : "0");
        for (uint i = 0; i < m.length(); ++i)
        {
            s += " " + RejText(m[i]);
        }
        return s;
    }

    private static string ChoiceText(WERD_CHOICE? c)
    {
        if (c == null)
        {
            return "null";
        }
        var s = new StringBuilder();
        s.Append("len=").Append(N(c.length())).Append(" r=").Append(Bits(c.rating())).Append(" c=")
            .Append(Bits(c.certainty())).Append(" p=").Append(N(c.permuter())).Append(" af=")
            .Append(Bits(c.adjust_factor())).Append(" da=").Append(c.dangerous_ambig_found() ? "1" : "0")
            .Append(" so=").Append(c.unichars_in_script_order() ? "1" : "0").Append(" xh=")
            .Append(Bits(c.min_x_height())).Append(',').Append(Bits(c.max_x_height())).Append(" ids=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(N(c.unichar_id(i)));
        }
        s.Append(" st=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(N(c.state(i)));
        }
        s.Append(" ce=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(Bits(c.certainty(i)));
        }
        s.Append(" sp=");
        for (uint i = 0; i < c.length(); ++i)
        {
            s.Append(i != 0 ? "," : "").Append(N((int)c.BlobPosition(i)));
        }
        s.Append(" u=").Append(Hex(c.unichar_string()));
        return s.ToString();
    }

    private static string BlobChoiceText(BLOB_CHOICE b)
    {
        return N(b.unichar_id()) + ":" + Bits(b.rating()) + ":" + Bits(b.certainty()) + ":" + N(b.fontinfo_id()) +
               ":" + N(b.fontinfo_id2()) + ":" + N(b.script_id()) + ":" + N(b.matrix_cell().col) + "/" +
               N(b.matrix_cell().row) + ":" + Bits(b.min_xheight()) + ":" + Bits(b.max_xheight()) + ":" +
               Bits(b.yshift()) + ":" + N((int)b.classifier());
    }

    private static string BoxWordText(BoxWord? b)
    {
        if (b == null)
        {
            return "null";
        }
        string s = N(b.length()) + ":" + BoxText(b.bounding_box());
        for (uint i = 0; i < b.length(); ++i)
        {
            s += ";" + BoxText(b.BlobBox(i));
        }
        return s;
    }

    private static string BlobsText(C_BLOB_LIST list)
    {
        var s = new StringBuilder();
        C_BLOB_IT it = new C_BLOB_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            C_BLOB blob = it.Data();
            s.Append(';').Append(BoxText(blob.bounding_box())).Append('/').Append(N(blob.out_list().Length()));
            C_OUTLINE_IT oit = new C_OUTLINE_IT(blob.out_list());
            for (oit.MarkCyclePt(); !oit.CycledList(); oit.Forward())
            {
                C_OUTLINE o = oit.Data();
                var f = new Fnv();
                for (int i = 0; i < o.pathlength(); ++i)
                {
                    f.I32(o.step_dir(i).get_dir());
                }
                s.Append('{').Append(BoxText(o.bounding_box())).Append(',').Append(N(o.start_pos().x())).Append(',')
                    .Append(N(o.start_pos().y())).Append(',').Append(N(o.pathlength())).Append(',')
                    .Append(N(o.area())).Append(',').Append(N(o.child().Length())).Append(',').Append(f.Hash16())
                    .Append('}');
            }
        }
        return s.Length == 0 ? "-" : s.ToString(1, s.Length - 1);
    }

    private static string WordText(WERD? w)
    {
        if (w == null)
        {
            return "null";
        }
        int flags = 0;
        for (int f = (int)WERD_FLAGS.W_SEGMENTED; f <= (int)WERD_FLAGS.W_INVERSE; ++f)
        {
            if (w.flag((WERD_FLAGS)f))
            {
                flags |= 1 << f;
            }
        }
        return N(w.space()) + " " + N(flags) + " " + N(w.script_id()) + " " + BoxText(w.bounding_box()) + " " +
               N(w.cblob_list().Length()) + " " + N(w.rej_cblob_list().Length()) + " " +
               Hex(Encoding.Latin1.GetBytes(w.text())) + " " + BlobsText(w.cblob_list()) + " " +
               BlobsText(w.rej_cblob_list());
    }

    // harness.cpp: DumpWord. The lines WD, WM and WT of one WERD_RES.
    private static void DumpWord(List<string> lines, string prefix, int k, WERD_RES r)
    {
        var s = new StringBuilder();
        s.Append("word=").Append(WordText(r.word));
        s.Append(" bln=").Append(BoxWordText(r.bln_boxes));
        s.Append(" row=").Append(N(r.blob_row != null ? 1 : 0));
        s.Append(" uch=").Append(N(r.uch_set != null ? r.uch_set.size() : -1));
        s.Append(" chop=").Append(N(r.chopped_word != null ? 1 : 0));
        s.Append(" seams=").Append(N(r.seam_array.Count));
        s.Append(" bw=").Append(IntList(r.blob_widths)).Append(" bg=").Append(IntList(r.blob_gaps));
        s.Append(" lead=").Append(N(r.leading_space ? 1 : 0)).Append(" end=").Append(N(r.end));
        int best_index = -1;
        {
            int i = 0;
            WERD_CHOICE_IT it = new WERD_CHOICE_IT(r.best_choices);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward(), ++i)
            {
                if (ReferenceEquals(it.Data(), r.best_choice))
                {
                    best_index = i;
                }
            }
        }
        s.Append(" best=").Append(N(best_index)).Append('/').Append(ChoiceText(r.best_choice));
        s.Append(" raw=").Append(ChoiceText(r.raw_choice));
        s.Append(" ep=").Append(ChoiceText(r.ep_choice));
        s.Append(" cooked=").Append(N(r.best_choices.Length()));
        {
            WERD_CHOICE_IT it = new WERD_CHOICE_IT(r.best_choices);
            for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
            {
                s.Append(';').Append(ChoiceText(it.Data()));
            }
        }
        s.Append(" bb=").Append(N(r.blamer_bundle != null ? 1 : 0));
        s.Append(" rb=").Append(N(r.rebuild_word != null ? 1 : 0));
        s.Append(" box=").Append(BoxWordText(r.box_word));
        s.Append(" bs=").Append(IntList(r.best_state));
        s.Append(" ct=").Append(N(r.correct_text.Count));
        s.Append(" rej=").Append(RejmapText(r.reject_map));
        s.Append(" fl=").Append(B(r.tess_failed)).Append(B(r.tess_accepted)).Append(B(r.tess_would_adapt))
            .Append(B(r.done)).Append(B(r.small_caps)).Append(B(r.underlined)).Append(B(r.odd_size))
            .Append(B(r.budget_skipped)).Append(B(r.guessed_x_ht)).Append(B(r.guessed_caps_ht))
            .Append(B(r.combination)).Append(B(r.part_of_combo)).Append(B(r.reject_spaces))
            .Append(B(r.fontinfo != null)).Append(B(r.fontinfo2 != null));
        s.Append(" fc=").Append(N(r.fontinfo_id_count)).Append(',').Append(N(r.fontinfo_id2_count)).Append(" cr=")
            .Append(N((int)r.unlv_crunch_mode));
        s.Append(" h=").Append(Bits(r.x_height)).Append(',').Append(Bits(r.caps_height)).Append(',')
            .Append(Bits(r.baseline_shift)).Append(',').Append(Bits(r.space_certainty));
        lines.Add("WD\t" + prefix + "\t" + N(k) + "\t" + s);
        // The ratings matrix.
        MATRIX? m = r.ratings;
        if (m == null)
        {
            lines.Add("WM\t" + prefix + "\t" + N(k) + "\tnull");
        }
        else
        {
            var cells = new StringBuilder();
            for (int col = 0; col < m.dimension(); ++col)
            {
                for (int row = col; row < m.dimension() && row < col + m.bandwidth(); ++row)
                {
                    BLOB_CHOICE_LIST? list = m.get(col, row);
                    cells.Append(' ').Append(N(col)).Append(',').Append(N(row)).Append(':');
                    if (list == null)
                    {
                        cells.Append("null");
                    }
                    else
                    {
                        cells.Append(N(list.Length()));
                        BLOB_CHOICE_IT it = new BLOB_CHOICE_IT(list);
                        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
                        {
                            cells.Append('|').Append(BlobChoiceText(it.Data()));
                        }
                    }
                }
            }
            lines.Add("WM\t" + prefix + "\t" + N(k) + "\t" + N(m.dimension()) + "\t" + N(m.bandwidth()) + "\t" +
                      (cells.Length == 0 ? "-" : cells.ToString(1, cells.Length - 1)));
        }
        // The timesteps and the symbol choices: counts and hashes of every entry.
        var t = new Fnv();
        HashChoices(t, r.timesteps);
        var g = new Fnv();
        g.I32(r.segmented_timesteps.Count);
        long inner = 0;
        foreach (List<List<Pair>> segment in r.segmented_timesteps)
        {
            HashChoices(g, segment);
            inner += segment.Count;
        }
        var c = new Fnv();
        HashChoices(c, r.CTC_symbol_choices);
        lines.Add("WT\t" + prefix + "\t" + N(k) + "\t" + N(r.timesteps.Count) + "\t" + t.Hash16() + "\t" +
                  N(r.segmented_timesteps.Count) + "/" + N(inner) + "\t" + g.Hash16() + "\t" +
                  N(r.CTC_symbol_choices.Count) + "\t" + c.Hash16());
    }

    private static string B(bool v) => v ? "1" : "0";

    // harness.cpp: LineBox.
    private static TBOX LineBox(int index, int width, int height)
    {
        int left = (index * 37) % 211 - 40;
        int bottom = (index * 11) % 97 - 5;
        return new TBOX(unchecked((short)left), unchecked((short)bottom), unchecked((short)(left + width)),
                        unchecked((short)(bottom + height)));
    }

    // ---- the run -----------------------------------------------------------------------------------

    private sealed class Models
    {
        internal LSTMRecognizer Plain = new LSTMRecognizer();
        internal LSTMRecognizer WithDict = new LSTMRecognizer();
    }

    private static LSTMRecognizer Load(string corpus, string quality, string lang, bool withDictionary)
    {
        string modelPath = Path.Combine(corpus, "models", "tessdata_" + quality, lang + ".traineddata");
        Assert.True(File.Exists(modelPath), "Missing corpus model " + modelPath);
        var manager = new TessdataManager();
        Assert.True(manager.Init(modelPath), "Could not initialize " + modelPath);
        var recognizer = new LSTMRecognizer();
        Assert.True(recognizer.Load(new ParamsVectors(), withDictionary ? lang : string.Empty, manager),
                    "Could not load " + modelPath);
        return recognizer;
    }

    private sealed class Totals
    {
        internal int Cases;
        internal int Runs;
        internal int Words;
        internal int Lines;
        internal int Skipped;
        internal readonly List<string> Failures = new List<string>();
    }

    private static string Shorten(string s) => s.Length > 400 ? s.Substring(0, 400) + "..." : s;

    private void Run(Func<CaseRow, bool> filter)
    {
        string? reference = Environment.GetEnvironmentVariable("TESS_RECODEBEAM_REFERENCE");
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_RECODEBEAM_REFERENCE and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The recodebeam reference or the corpus is not available; the check is skipped locally.");
            return;
        }
        string expectedPath = Path.Combine(reference, "recodebeam-words-expected.txt");
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        Expected expected = ParseExpected(expectedPath);
        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        Assert.Equal(expected.Done, cases.Count);
        var totals = new Totals();
        var models = new Dictionary<string, Models>();
        // kWorstDictCertainty / kCertaintyScale of linerec.cpp: float constants, float division.
        float worstConstant = -25.0f;
        float scaleConstant = 7.0f;
        double worstDictCert = worstConstant / scaleConstant;
        for (int index = 0; index < cases.Count; ++index)
        {
            CaseRow c = cases[index];
            if (!filter(c))
            {
                continue;
            }
            string modelKey = c.Quality + "/" + c.Lang;
            if (!models.TryGetValue(modelKey, out Models? m))
            {
                m = new Models
                {
                    Plain = Load(corpus, c.Quality, c.Lang, false),
                    WithDict = Load(corpus, c.Quality, c.Lang, true),
                };
                models[modelKey] = m;
            }
            string imagePath = Path.Combine(reference, "images", c.Image);
            Assert.True(File.Exists(imagePath), "Missing image " + imagePath);
            ++totals.Cases;
            foreach ((char name, float threshold, bool rotate) in Variants)
            {
                Pix pix = Pix.Read(imagePath);
                int width = pix.Width;
                int height = pix.Height;
                if (rotate)
                {
                    Pix.Rotate180(pix, pix);
                }
                var data = new ImageData(false, pix);
                var outputs = new NetworkIO();
                bool ok = m.Plain.RecognizeLine(data, threshold, false, false, false, out _, new NetworkIO(), outputs);
                for (int mode = 0; mode < 2; ++mode)
                {
                    string label = c.Id + " " + c.Quality + "/" + c.Lang + " " + c.Image + " variant " + name +
                                   (mode == 0 ? " nodict" : " dict");
                    string network = c.Id + "\t" + name + "\t" + (mode == 0 ? "nodict" : "dict");
                    Assert.True(expected.Network.TryGetValue(network, out (string Ok, string Width) v),
                                label + ": no network row in the reference");
                    string actualNetwork = (ok ? "1" : "0") + "\t" + (ok ? N(outputs.Width()) : "0");
                    if (v.Ok + "\t" + v.Width != actualNetwork)
                    {
                        totals.Failures.Add(label + " network: expected " + v.Ok + "/" + v.Width + " but got " + actualNetwork);
                        continue;
                    }
                    if (!ok || outputs.Width() == 0)
                    {
                        ++totals.Skipped;
                        continue;
                    }
                    LSTMRecognizer rec = mode == 0 ? m.Plain : m.WithDict;
                    foreach (int[] choice in ChoiceModes)
                    {
                        string prefix = network + "\t" + N(choice[0]);
                        string runLabel = label + " lstm_choice_mode " + choice[0];
                        Assert.True(expected.Runs.TryGetValue(prefix, out List<string>? expectedLines),
                                    runLabel + ": no rows in the reference");
                        TBOX lineBox = LineBox(index, width, height);
                        var words = new PointerVector<WERD_RES>();
                        rec.RecognizeLine(data, threshold, false, worstDictCert, lineBox, words, choice[0], choice[1]);
                        var actualLines = new List<string>
                        {
                            "WS\t" + prefix + "\t" + BoxText(lineBox) + "\t" + N(words.size()),
                        };
                        for (int k = 0; k < words.size(); ++k)
                        {
                            DumpWord(actualLines, prefix, k, words[k]!);
                        }
                        actualLines.Add("WE\t" + prefix);
                        ++totals.Runs;
                        totals.Words += words.size();
                        totals.Lines += actualLines.Count;
                        Compare(totals, runLabel, expectedLines!, actualLines);
                    }
                }
            }
        }
        output.WriteLine(totals.Cases + " cases, " + totals.Runs + " RecognizeLine runs with " + totals.Words +
                         " words (" + totals.Lines + " dumped lines) compared bit for bit, " + totals.Skipped +
                         " runs where the network did not run.");
        foreach (string failure in totals.Failures.Take(30))
        {
            output.WriteLine(failure);
        }
        Assert.True(totals.Failures.Count == 0, totals.Failures.Count + " differences, the first: " +
                                               (totals.Failures.Count > 0 ? totals.Failures[0] : string.Empty));
        Assert.True(totals.Cases > 0 && totals.Runs > 0);
    }

    private static void Compare(Totals totals, string label, List<string> expected, List<string> actual)
    {
        int n = Math.Min(expected.Count, actual.Count);
        for (int i = 0; i < n; ++i)
        {
            if (expected[i] != actual[i])
            {
                string[] e = expected[i].Split('\t');
                string[] a = actual[i].Split('\t');
                // The first field that differs, to find the cause in the log.
                string detail = string.Empty;
                string[] ef = (e.Length > 0 ? e[^1] : string.Empty).Split(' ');
                string[] af = (a.Length > 0 ? a[^1] : string.Empty).Split(' ');
                for (int j = 0; j < Math.Min(ef.Length, af.Length); ++j)
                {
                    if (ef[j] != af[j])
                    {
                        detail = " (field " + j + ": expected " + Shorten(ef[j]) + " but got " + Shorten(af[j]) + ")";
                        break;
                    }
                }
                totals.Failures.Add(label + ": line " + i + " (" + e[0] + ") differs" + detail + ": expected " +
                                    Shorten(expected[i]) + " but got " + Shorten(actual[i]));
                return;
            }
        }
        if (expected.Count != actual.Count)
        {
            totals.Failures.Add(label + ": " + expected.Count + " lines expected but " + actual.Count + " produced");
        }
    }

    [Fact]
    public void LineImagesMatchNativeWords()
    {
        Run(c => !c.Image.StartsWith("edge_", StringComparison.Ordinal));
    }

    [Fact]
    public void EdgeCasesMatchNativeWords()
    {
        Run(c => c.Image.StartsWith("edge_", StringComparison.Ordinal));
    }
}
