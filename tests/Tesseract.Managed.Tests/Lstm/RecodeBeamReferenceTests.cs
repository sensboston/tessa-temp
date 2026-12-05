// M2.6: the managed RecodeBeamSearch against the real upstream 5.5.5 one (tests/native/recodebeam/harness.cpp,
// built and run by tools/reference/250-recodebeam-reference.sh, dotproduct=generic).
//
// The cases are the line images of the recognize reference (fast and best models of eng, deu, ara and hin,
// plus the edge-case images), every case in two variants (B: the Tesseract default, invert_threshold 0.7;
// E: the image upside down, so the outputs are noise and the beam is stressed) and two modes: "nodict" (the
// recognizer is loaded without the dictionary, dict_ is null) and "dict" (loaded with the language, as
// Tesseract does with --oem 1). For each of them the managed side runs its own full pipeline from the line
// image (image preparation, network, beam search, as LSTMRecognizer.RecognizeLineToBeam does) and compares
// with the native dump, bit for bit:
//  - every step of the lattice (beam_): for each of the 60 heaps the order of the slots, the key, all fields of
//    every node, the position of its prev node and the content of its DawgPositionVector (one hash per step);
//  - the best path as labels (ExtractBestPathAsLabels), as unichar ids with certainties, ratings (by bits) and
//    xcoords (ExtractBestPathAsUnicharIds), the character boundaries, and the decoded text;
//  - the choice mode of RecognizeLine: the timesteps (SaveMostCertainChoices), the secondary beams
//    (DecodeSecondaryBeams, every iteration), the symbol choices (extractSymbolChoices: ctc_choices and
//    excludedUnichars), segmentTimestepsByCharacters and combineSegmentedTimesteps.
// The script also runs the native tesseract CLI (--oem 1 --psm 13, -c dotproduct=generic) on every image; the
// text of the managed pipeline (variant B, with the dictionary) is compared with the text of the CLI.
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

namespace Tesseract.Tests.Lstm;

public sealed class RecodeBeamReferenceTests
{
    private readonly ITestOutputHelper output;

    public RecodeBeamReferenceTests(ITestOutputHelper output) => this.output = output;

    // The variants of the harness: name, invert_threshold, upside_down.
    private static readonly (char Name, float Threshold, bool UpsideDown)[] Variants =
    {
        ('B', 0.7f, false),
        ('E', 0.0f, true),
    };

    private const int kChoiceIterations = 5;

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    // The rows of one (case, variant, mode): tag -> rows (fields after the prefix).
    private sealed class Rows
    {
        internal readonly Dictionary<string, List<string[]>> ByTag = new Dictionary<string, List<string[]>>();
        internal bool Ended;
    }

    private sealed class Expected
    {
        internal readonly Dictionary<string, Rows> Runs = new Dictionary<string, Rows>();
        internal readonly Dictionary<string, string[]> Dicts = new Dictionary<string, string[]>();
        internal readonly Dictionary<string, (int Rc, string Hex)> Cli = new Dictionary<string, (int, string)>();
        internal int Done;
        internal int DoneBeams;
    }

    private static Expected ParseExpected(string path)
    {
        var expected = new Expected();
        string[] lines = File.ReadAllLines(path, new UTF8Encoding(false));
        Assert.True(lines.Length > 2 && lines[0] == "HARNESS\trecodebeam\t1", "Bad header of " + path);
        for (int i = 1; i < lines.Length; ++i)
        {
            string[] f = lines[i].Split('\t');
            switch (f[0])
            {
                case "DICT":
                    expected.Dicts[f[1] + "/" + f[2]] = f;
                    break;
                case "CLI":
                    expected.Cli[f[1]] = (int.Parse(f[2], CultureInfo.InvariantCulture), f[3]);
                    break;
                case "DONE":
                    expected.Done = int.Parse(f[1], CultureInfo.InvariantCulture);
                    expected.DoneBeams = int.Parse(f[2], CultureInfo.InvariantCulture);
                    break;
                default:
                    string key = f[1] + "\t" + f[2] + "\t" + f[3];
                    if (!expected.Runs.TryGetValue(key, out Rows? rows))
                    {
                        rows = new Rows();
                        expected.Runs[key] = rows;
                    }
                    if (f[0] == "END")
                    {
                        rows.Ended = true;
                        break;
                    }
                    if (!rows.ByTag.TryGetValue(f[0], out List<string[]>? list))
                    {
                        list = new List<string[]>();
                        rows.ByTag[f[0]] = list;
                    }
                    list.Add(f.Skip(4).ToArray());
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

    // ---- the dumps, mirrored from the harness ----------------------------------------------------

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

        internal void U64(ulong v)
        {
            for (int i = 0; i < 8; ++i)
            {
                Byte((byte)(v >> (8 * i)));
            }
        }

        internal void I32(int v) => U32(unchecked((uint)v));

        internal void F32(float v) => U32(unchecked((uint)BitConverter.SingleToInt32Bits(v)));

        internal void F64(double v) => U64(BitConverter.DoubleToUInt64Bits(v));

        internal void Str(byte[] bytes)
        {
            foreach (byte b in bytes)
            {
                Byte(b);
            }
            Byte(0);
        }

        internal string Hash16() => Hash.ToString("x16", CultureInfo.InvariantCulture);

        internal string Hash8() =>
            ((uint)((Hash >> 32) ^ (Hash & 0xffffffffUL))).ToString("x8", CultureInfo.InvariantCulture);
    }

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

    private static string Bits(float value) =>
        BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

    private static string IntList(IReadOnlyList<int> values) =>
        values.Count == 0 ? "-" : string.Join(",", values.Select(v => v.ToString(CultureInfo.InvariantCulture)));

    private static string FloatList(IReadOnlyList<float> values) =>
        values.Count == 0 ? "-" : string.Join(",", values.Select(Bits));

    private static void HashChoices(Fnv f, List<List<RecodeBeamSearch.Choice>> choices)
    {
        f.I32(choices.Count);
        foreach (List<RecodeBeamSearch.Choice> step in choices)
        {
            f.I32(step.Count);
            foreach (RecodeBeamSearch.Choice c in step)
            {
                f.Str(c.Character);
                f.F32(c.Value);
            }
        }
    }

    // harness.cpp: StepHash.
    private static string StepHash(RecodeBeamSearch search, bool secondary, int t)
    {
        var prevPositions = new Dictionary<RecodeNode, (int, int)>(ReferenceEqualityComparer.Instance);
        if (t > 0)
        {
            for (int index = 0; index < RecodeBeamSearch.kNumBeams; ++index)
            {
                List<KDPairInc<double, RecodeNode>> heap = search.BeamHeap(secondary, t - 1, index);
                for (int i = 0; i < heap.Count; ++i)
                {
                    prevPositions[heap[i].Data] = (index, i);
                }
            }
        }
        var f = new Fnv();
        for (int index = 0; index < RecodeBeamSearch.kNumBeams; ++index)
        {
            List<KDPairInc<double, RecodeNode>> heap = search.BeamHeap(secondary, t, index);
            f.I32(index);
            f.I32(heap.Count);
            for (int i = 0; i < heap.Count; ++i)
            {
                KDPairInc<double, RecodeNode> pair = heap[i];
                RecodeNode node = pair.Data;
                f.F64(pair.Key);
                f.I32(node.code);
                f.I32(node.unichar_id);
                f.I32((int)node.permuter);
                f.Byte(node.start_of_dawg ? (byte)1 : (byte)0);
                f.Byte(node.start_of_word ? (byte)1 : (byte)0);
                f.Byte(node.end_of_word ? (byte)1 : (byte)0);
                f.Byte(node.duplicate ? (byte)1 : (byte)0);
                f.F32(node.certainty);
                f.F32(node.score);
                f.U64(node.code_hash);
                if (node.prev == null)
                {
                    f.I32(-1);
                    f.I32(-1);
                }
                else
                {
                    Assert.True(prevPositions.TryGetValue(node.prev, out (int, int) position),
                                "A prev node is not in the previous step (step " + t + ")");
                    f.I32(position.Item1);
                    f.I32(position.Item2);
                }
                if (node.dawgs == null)
                {
                    f.I32(-1);
                }
                else
                {
                    f.I32(node.dawgs.Count);
                    foreach (DawgPosition p in node.dawgs)
                    {
                        f.U64(unchecked((ulong)p.dawg_ref));
                        f.U64(unchecked((ulong)p.punc_ref));
                        f.I32(p.dawg_index);
                        f.I32(p.punc_index);
                        f.Byte(p.back_to_punc ? (byte)1 : (byte)0);
                    }
                }
            }
        }
        return f.Hash8();
    }

    private static string AllSteps(RecodeBeamSearch search, bool secondary, int count, out string combined)
    {
        var steps = new List<string>();
        var all = new Fnv();
        for (int t = 0; t < count; ++t)
        {
            string h = StepHash(search, secondary, t);
            steps.Add(h);
            foreach (char c in h)
            {
                all.Byte((byte)c);
            }
        }
        combined = all.Hash16();
        return steps.Count == 0 ? "-" : string.Join(",", steps);
    }

    private static byte[] Text(UNICHARSET unicharset, IReadOnlyList<int> ids)
    {
        var text = new List<byte>();
        foreach (int id in ids)
        {
            text.AddRange(unicharset.id_to_unichar_ext(id));
        }
        return text.ToArray();
    }

    // ---- the run ---------------------------------------------------------------------------------

    private sealed class Totals
    {
        internal int Cases;
        internal int Beams;
        internal int Steps;
        internal int Skipped;
        internal int CliCompared;
        internal int CliSkippedRtl;
        internal int CliExact;
        internal int CliNormalized;
        internal readonly List<string> Failures = new List<string>();
        internal readonly List<string> CliDifferences = new List<string>();
        internal readonly List<string> CliWhitespace = new List<string>();

        internal void Check(string label, string expected, string actual)
        {
            if (expected != actual)
            {
                Failures.Add(label + ": expected " + Shorten(expected) + " but got " + Shorten(actual));
            }
        }

        private static string Shorten(string s) => s.Length > 300 ? s.Substring(0, 300) + "..." : s;
    }

    private sealed class Models
    {
        internal LSTMRecognizer Plain = new LSTMRecognizer();
        internal LSTMRecognizer WithDict = new LSTMRecognizer();

        // The recognizer set up as the engine does it for the tesseract CLI: the parameters of the config
        // of the model (TESSDATA_LANG_CONFIG) are read, the dictionary gets them, and the black and white
        // lists of Tesseract::SetBlackAndWhitelist are applied to the unicharset of the recognizer (the config
        // of hin has "tessedit_char_blacklist 1"). Made on first use.
        internal LSTMRecognizer? Cli;
    }

    // Tesseract::init_tesseract_lang_data + Tesseract::SetBlackAndWhitelist for the LSTM recognizer.
    private static LSTMRecognizer LoadLikeCli(string corpus, string quality, string lang)
    {
        string dataDir = Path.Combine(corpus, "models", "tessdata_" + quality);
        var manager = new TessdataManager();
        Assert.True(manager.Init(Path.Combine(dataDir, lang + ".traineddata")), "Could not initialize " + lang);
        var parameters = new LstmParams();
        Assert.True(parameters.InitLangConfig(dataDir, lang, null, null, null, false, manager));
        var recognizer = new LSTMRecognizer();
        Assert.True(recognizer.Load(parameters.MemberParams, lang, manager), "Could not load " + lang);
        recognizer.GetUnicharset().set_black_and_whitelist(parameters.GetStringVariable("tessedit_char_blacklist"),
                                                            parameters.GetStringVariable("tessedit_char_whitelist"),
                                                            parameters.GetStringVariable("tessedit_char_unblacklist"));
        return recognizer;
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

    private void Run(Func<CaseRow, bool> filter)
    {
        string? reference = Environment.GetEnvironmentVariable("TESS_RECODEBEAM_REFERENCE");
        string? expectedPath = Environment.GetEnvironmentVariable("TESS_RECODEBEAM_EXPECTED");
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(expectedPath) ||
            string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_RECODEBEAM_REFERENCE, TESS_RECODEBEAM_EXPECTED and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The recodebeam reference or the corpus is not available; the check is skipped locally.");
            return;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        Expected expected = ParseExpected(expectedPath);
        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        Assert.Equal(expected.Done, cases.Count);
        var totals = new Totals();
        var models = new Dictionary<string, Models>();
        foreach (CaseRow c in cases)
        {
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
                Assert.True(expected.Dicts.TryGetValue(modelKey, out string[]? d), "No DICT row for " + modelKey);
                totals.Check(modelKey + " DICT", d![3] + "\t" + d[4],
                             (m.WithDict.GetDict() != null ? "1" : "0") + "\t" +
                             (m.WithDict.GetDict() != null && m.WithDict.GetDict()!.IsSpaceDelimitedLang() ? "1" : "0"));
                Assert.Null(m.Plain.GetDict());
            }
            RunCase(totals, expected, c, m, corpus, Path.Combine(reference, "images", c.Image));
        }
        output.WriteLine(totals.Cases + " cases, " + totals.Beams + " beam searches (" + totals.Steps +
                         " lattice steps) compared bit for bit, " + totals.Skipped + " runs where the network did not run. " +
                         "The text of the managed pipeline (variant B, with the dictionary, the config of the model) " +
                         "against the native CLI (--oem 1 --psm 13): " + totals.CliCompared + " compared, " +
                         totals.CliExact + " identical, " + totals.CliNormalized +
                         " identical after collapsing white space, " + totals.CliSkippedRtl +
                         " right-to-left lines not compared (the CLI reorders them into logical order).");
        foreach (string failure in totals.Failures.Take(30))
        {
            output.WriteLine(failure);
        }
        foreach (string difference in totals.CliDifferences.Take(40).Concat(totals.CliWhitespace.Take(10)))
        {
            output.WriteLine(difference);
        }
        Assert.True(totals.Failures.Count == 0, totals.Failures.Count + " differences, the first: " +
                                               (totals.Failures.Count > 0 ? totals.Failures[0] : string.Empty));
        Assert.True(totals.CliDifferences.Count == 0, totals.CliDifferences.Count + " lines have other text than the CLI," +
                                                      " the first: " +
                                                      (totals.CliDifferences.Count > 0 ? totals.CliDifferences[0] : string.Empty));
        Assert.True(totals.Cases > 0 && totals.Beams > 0);
    }

    private static string Normalize(string text)
    {
        return string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private void RunCase(Totals totals, Expected expected, CaseRow c, Models models, string corpus, string imagePath)
    {
        Assert.True(File.Exists(imagePath), "Missing image " + imagePath);
        Pix pix = Pix.Read(imagePath);
        var data = new ImageData(false, pix);
        ++totals.Cases;
        // kWorstDictCertainty / kCertaintyScale of linerec.cpp: float constants, float division.
        float worstConstant = -25.0f;
        float scaleConstant = 7.0f;
        double worstDictCert = worstConstant / scaleConstant;
        byte[]? cliText = null;
        foreach ((char name, float threshold, bool upsideDown) in Variants)
        {
            for (int mode = 0; mode < 2; ++mode)
            {
                string label = c.Id + " " + c.Quality + "/" + c.Lang + " " + c.Image + " variant " + name +
                               (mode == 0 ? " nodict" : " dict");
                string key = c.Id + "\t" + name + "\t" + (mode == 0 ? "nodict" : "dict");
                Assert.True(expected.Runs.TryGetValue(key, out Rows? rows), label + ": no rows in the reference");
                string[] v = rows!.ByTag["V"][0];
                LSTMRecognizer rec = mode == 0 ? models.Plain : models.WithDict;
                NetworkIO outputs;
                bool ok;
                if (name == 'B')
                {
                    // The managed first RecognizeLine overload up to the point where it needs WERD_RES.
                    ok = rec.RecognizeLineToBeam(data, threshold, false, worstDictCert, 0, out outputs, out _);
                }
                else
                {
                    outputs = new NetworkIO();
                    ok = rec.RecognizeLine(data, threshold, false, false, upsideDown, out _, new NetworkIO(), outputs);
                    if (ok && outputs.Width() > 0)
                    {
                        rec.DecodeOutputs(outputs, worstDictCert, 0);
                    }
                }
                totals.Check(label + " ok", v[0], ok ? "1" : "0");
                if (v[0] == "0")
                {
                    ++totals.Skipped;
                    continue;
                }
                totals.Check(label + " width", v[1], ok ? outputs.Width().ToString(CultureInfo.InvariantCulture) : "0");
                if (!ok || outputs.Width() == 0)
                {
                    continue;
                }
                Assert.True(rows.Ended, label + ": the reference has no END row");
                CompareBeam(totals, rows, label, rec, outputs, worstDictCert, name == 'B' && mode == 1, out _);
                ++totals.Beams;
            }
        }
        // The text of the tesseract CLI (--oem 1 --psm 13): the recognizer set up as the engine does it,
        // variant B (invert_threshold 0.7), the best path of the beam search with the dictionary.
        if (expected.Cli.TryGetValue(c.Id, out (int Rc, string Hex) cli) && cli.Rc == 0)
        {
            models.Cli ??= LoadLikeCli(corpus, c.Quality, c.Lang);
            // Tesseract::GetRectImage converts sub-8-bit images to 8 bit before the ImageData is made.
            var cliData = pix.Depth < 8 ? new ImageData(false, pix.ConvertTo8(false)) : data;
            if (models.Cli.RecognizeLineToBeam(cliData, 0.7f, false, worstDictCert, 0, out _, out _))
            {
                var ids = new List<int>();
                models.Cli.GetSearch()!.ExtractBestPathAsUnicharIds(false, models.Cli.GetUnicharset(), ids,
                                                                     new List<float>(), new List<float>(), new List<int>());
                cliText = Text(models.Cli.GetUnicharset(), ids);
            }
        }
        if (cliText != null && expected.Cli.TryGetValue(c.Id, out cli) && cli.Rc == 0)
        {
            if (models.Cli!.GetUnicharset().major_right_to_left())
            {
                // The CLI gives the text of a right-to-left line in logical order (ResultIterator, bidi), the beam
                // search gives it in visual order. The reordering is not part of the beam search.
                ++totals.CliSkippedRtl;
                return;
            }
            byte[] nativeBytes = cli.Hex == "-" ? Array.Empty<byte>()
                : Enumerable.Range(0, cli.Hex.Length / 2)
                    .Select(i => byte.Parse(cli.Hex.Substring(2 * i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture))
                    .ToArray();
            string native = new UTF8Encoding(false).GetString(nativeBytes).TrimEnd('\n', '\r', '\f', ' ');
            string managed = new UTF8Encoding(false).GetString(cliText).TrimEnd('\n', '\r', '\f', ' ');
            ++totals.CliCompared;
            if (native == managed)
            {
                ++totals.CliExact;
                ++totals.CliNormalized;
            }
            else if (Normalize(native) == Normalize(managed))
            {
                ++totals.CliNormalized;
                totals.CliWhitespace.Add("CLI white space only " + c.Id + " " + c.Quality + "/" + c.Lang + " " + c.Image +
                                         ": native '" + native + "' managed '" + managed + "'");
            }
            else
            {
                totals.CliDifferences.Add("CLI " + c.Id + " " + c.Quality + "/" + c.Lang + " " + c.Image + ": native '" +
                                          native + "' managed '" + managed + "'");
            }
        }
    }

    // Compares everything of one beam search; text is the text of the best path (the ids of the character
    // boundaries run).
    private static void CompareBeam(Totals totals, Rows rows, string label, LSTMRecognizer rec, NetworkIO outputs,
                                    double worstDictCert, bool wantText, out byte[] text)
    {
        RecodeBeamSearch search = rec.GetSearch()!;
        UNICHARSET unicharset = rec.GetUnicharset();
        // The lattice, step by step.
        string[] steps = rows.ByTag["STEPS"][0];
        string actualSteps = AllSteps(search, false, search.BeamSize, out _);
        totals.Check(label + " step count", steps[0], search.BeamSize.ToString(CultureInfo.InvariantCulture));
        if (steps[1] != actualSteps)
        {
            string[] a = steps[1].Split(',');
            string[] b = actualSteps.Split(',');
            int first = 0;
            while (first < a.Length && first < b.Length && a[first] == b[first])
            {
                ++first;
            }
            totals.Failures.Add(label + ": the lattice differs, first at step " + first);
        }
        totals.Steps += search.BeamSize;
        var labels = new List<int>();
        var labelX = new List<int>();
        search.ExtractBestPathAsLabels(labels, labelX);
        string[] lab = rows.ByTag["LAB"][0];
        totals.Check(label + " ExtractBestPathAsLabels", lab[0] + "\t" + lab[1], IntList(labels) + "\t" + IntList(labelX));
        var ids = new List<int>();
        var certs = new List<float>();
        var ratings = new List<float>();
        var xcoords = new List<int>();
        search.ExtractBestPathAsUnicharIds(false, unicharset, ids, certs, ratings, xcoords);
        totals.Check(label + " ExtractBestPathAsUnicharIds", string.Join("\t", rows.ByTag["UID"][0]),
                     IntList(ids) + "\t" + FloatList(certs) + "\t" + FloatList(ratings) + "\t" + IntList(xcoords));
        // The start of ExtractBestPathAsWords.
        var bestNodes = new List<RecodeNode>();
        search.ExtractBestPathAsWordsFront(ids, certs, ratings, xcoords, bestNodes);
        totals.Check(label + " character boundaries", string.Join("\t", rows.ByTag["CB"][0]),
                     IntList(ids) + "\t" + FloatList(certs) + "\t" + FloatList(ratings) + "\t" + IntList(xcoords) + "\t" +
                     IntList(search.character_boundaries_));
        text = Text(unicharset, ids);
        totals.Check(label + " text", rows.ByTag["TXT"][0][0], Hex(text));

        // The choice mode of RecognizeLine.
        search = rec.DecodeOutputs(outputs, worstDictCert, 2);
        var f = new Fnv();
        HashChoices(f, search.timesteps);
        totals.Check(label + " timesteps", string.Join("\t", rows.ByTag["TS"][0]),
                     search.timesteps.Count.ToString(CultureInfo.InvariantCulture) + "\t" + f.Hash16());
        search.ExtractBestPathAsWordsFront(ids, certs, ratings, xcoords, bestNodes);
        search.extractSymbolChoices(unicharset);
        for (int i = 0; i < kChoiceIterations; ++i)
        {
            search.DecodeSecondaryBeams(outputs, LSTMRecognizer.kDictRatio, LSTMRecognizer.kCertOffset, worstDictCert,
                                        unicharset);
            AllSteps(search, true, search.SecondaryBeamSize, out string combined);
            string[] sec = rows.ByTag["SEC"][i];
            totals.Check(label + " secondary beams " + i, string.Join("\t", sec),
                         i.ToString(CultureInfo.InvariantCulture) + "\t" +
                         search.SecondaryBeamSize.ToString(CultureInfo.InvariantCulture) + "\t" + combined);
            search.extractSymbolChoices(unicharset);
        }
        // The sec rows of the reference start with the iteration, the count and the hash.
        search.segmentTimestepsByCharacters();
        var g = new Fnv();
        HashChoices(g, search.ctc_choices);
        totals.Check(label + " ctc_choices", string.Join("\t", rows.ByTag["CTC"][0]),
                     search.ctc_choices.Count.ToString(CultureInfo.InvariantCulture) + "\t" + g.Hash16());
        var sets = new List<string>();
        foreach (HashSet<int> set in search.excludedUnichars)
        {
            sets.Add(IntList(set.OrderBy(x => x).ToList()));
        }
        totals.Check(label + " excludedUnichars", string.Join("\t", rows.ByTag["EXC"][0]),
                     search.excludedUnichars.Count.ToString(CultureInfo.InvariantCulture) + "\t" +
                     (sets.Count == 0 ? "-" : string.Join(";", sets)));
        var h = new Fnv();
        h.I32(search.segmentedTimesteps.Count);
        foreach (List<List<RecodeBeamSearch.Choice>> segment in search.segmentedTimesteps)
        {
            HashChoices(h, segment);
        }
        totals.Check(label + " segmentedTimesteps", string.Join("\t", rows.ByTag["SEG"][0]),
                     search.segmentedTimesteps.Count.ToString(CultureInfo.InvariantCulture) + "\t" + h.Hash16());
        List<List<RecodeBeamSearch.Choice>> combinedTimesteps =
            RecodeBeamSearch.combineSegmentedTimesteps(search.segmentedTimesteps);
        var k = new Fnv();
        HashChoices(k, combinedTimesteps);
        totals.Check(label + " combineSegmentedTimesteps", string.Join("\t", rows.ByTag["COMB"][0]),
                     combinedTimesteps.Count.ToString(CultureInfo.InvariantCulture) + "\t" + k.Hash16());
        totals.Check(label + " character_boundaries_ after the choices", rows.ByTag["BND"][0][0],
                     IntList(search.character_boundaries_));
        search.segmentedTimesteps.Clear();
        search.ctc_choices.Clear();
        search.excludedUnichars.Clear();
    }

    [Fact]
    public void LineImagesMatchNativeBeamSearch()
    {
        Run(c => !c.Image.StartsWith("edge_", StringComparison.Ordinal));
    }

    [Fact]
    public void EdgeCasesMatchNativeBeamSearch()
    {
        Run(c => c.Image.StartsWith("edge_", StringComparison.Ordinal));
    }
}
