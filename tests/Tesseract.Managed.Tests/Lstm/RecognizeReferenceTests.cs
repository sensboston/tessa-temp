// M1.8: from a line image to the network outputs and the decoded text, against the real
// upstream 5.5.5 code (tests/native/recognize/harness.cpp, built by
// tools/reference/220-recognize-reference.sh, dotproduct=generic).
//
// The cases are the line images of tools/corpus/make_recognize_cases.py (cases.tsv and
// images/ of the reference directory) run with the models of tessdata_fast and tessdata_best
// (eng, deu, ara, hin), plus edge-case images: light-on-dark and colour and 1-bit lines, lines
// narrower than the minimum width of the network, flat images. Every case runs five variants
// of LSTMRecognizer::RecognizeLine (the harness header lists them): the invert logic, the
// re-invert pass and the upside-down rotation are all compared.
//
// For every variant that recognizes, the managed side compares with the native one, bit for
// bit (the tensors by an FNV-1a hash of the values plus the dimensions and the first values):
// the prepared input tensor (Input::PrepareLSTMInputs, PreparePixInput, NetworkIO::FromPix),
// the final outputs, OutputStats, the scale factor, the greedy labels of LabelsViaSimpleText
// and the text built from them (DecodeLabels, DecodeLabel, DecodeSingleLabel for every label
// of every model). The labels of LabelsFromOutputs of a CTC model need the beam search
// (M2.6): the managed method throws NotImplementedException there, and the test decodes the
// labels recorded from the native beam search with DecodeLabels instead, so the text
// building is compared on real beam search labels too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;
using static Tesseract.Lstm.FlexDimensions;

namespace Tesseract.Tests.Lstm;

public sealed class RecognizeReferenceTests
{
    private readonly ITestOutputHelper output;

    public RecognizeReferenceTests(ITestOutputHelper output) => this.output = output;

    // The variants of the harness: name, invert_threshold, re_invert, upside_down.
    private static readonly (char Name, float Threshold, bool ReInvert, bool UpsideDown)[] Variants =
    {
        ('A', 0.0f, false, false),
        ('B', 0.7f, false, false),
        ('C', 1.0f, false, false),
        ('D', 1.0f, true, false),
        ('E', 0.0f, false, true),
    };

    private sealed class CaseRow
    {
        internal string Id = string.Empty;
        internal string Quality = string.Empty;
        internal string Lang = string.Empty;
        internal string Image = string.Empty;
    }

    private sealed class Expected
    {
        // MODEL row fields, keyed by "quality/lang".
        internal readonly Dictionary<string, string[]> Models = new Dictionary<string, string[]>();
        // SLB rows: quality/lang -> label -> hex.
        internal readonly Dictionary<string, Dictionary<int, string>> SingleLabels =
            new Dictionary<string, Dictionary<int, string>>();
        // Rows of a variant: (case, variant) -> tag -> list of the fields after the variant.
        internal readonly Dictionary<(string, char), Dictionary<string, List<string[]>>> Variants =
            new Dictionary<(string, char), Dictionary<string, List<string[]>>>();
        internal readonly HashSet<string> EndedCases = new HashSet<string>();
        internal int Done;
        internal int DoneForwards;
    }

    private static Expected ParseExpected(string path)
    {
        var expected = new Expected();
        string[] lines = File.ReadAllLines(path, new UTF8Encoding(false));
        Assert.True(lines.Length > 2 && lines[0] == "HARNESS\trecognize\t1", "Bad header of " + path);
        for (int i = 1; i < lines.Length; ++i)
        {
            string[] f = lines[i].Split('\t');
            switch (f[0])
            {
                case "MODEL":
                    expected.Models[f[1] + "/" + f[2]] = f;
                    expected.SingleLabels[f[1] + "/" + f[2]] = new Dictionary<int, string>();
                    break;
                case "SLB":
                    expected.SingleLabels[f[1] + "/" + f[2]][int.Parse(f[3], CultureInfo.InvariantCulture)] = f[4];
                    break;
                case "END":
                    expected.EndedCases.Add(f[1]);
                    break;
                case "DONE":
                    expected.Done = int.Parse(f[1], CultureInfo.InvariantCulture);
                    expected.DoneForwards = int.Parse(f[2], CultureInfo.InvariantCulture);
                    break;
                default:
                    var key = (f[1], f[2][0]);
                    if (!expected.Variants.TryGetValue(key, out Dictionary<string, List<string[]>>? rows))
                    {
                        rows = new Dictionary<string, List<string[]>>();
                        expected.Variants[key] = rows;
                    }
                    if (!rows.TryGetValue(f[0], out List<string[]>? list))
                    {
                        list = new List<string[]>();
                        rows[f[0]] = list;
                    }
                    list.Add(f.Skip(3).ToArray());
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

    // harness.cpp: Tensor. The mode, the dimensions, the FNV-1a hash of the values and the first values.
    private static string Tensor(NetworkIO io)
    {
        ulong hash = 14695981039346656037UL;
        var first = new StringBuilder();
        int count = 0;
        int width = io.Width();
        int features = io.NumFeatures();
        for (int t = 0; t < width; ++t)
        {
            for (int j = 0; j < features; ++j)
            {
                if (io.int_mode)
                {
                    sbyte v = io.i(t)[j];
                    hash ^= (byte)v;
                    hash *= 1099511628211UL;
                    if (count < 16)
                    {
                        first.Append(count > 0 ? "," : string.Empty);
                        first.Append(((byte)v).ToString("x2", CultureInfo.InvariantCulture));
                    }
                }
                else
                {
                    uint bits = unchecked((uint)BitConverter.SingleToInt32Bits(io.f(t)[j]));
                    for (int b = 0; b < 4; ++b)
                    {
                        hash ^= (byte)(bits >> (8 * b));
                        hash *= 1099511628211UL;
                    }
                    if (count < 16)
                    {
                        first.Append(count > 0 ? "," : string.Empty);
                        first.Append(bits.ToString("x8", CultureInfo.InvariantCulture));
                    }
                }
                ++count;
            }
        }
        StrideMap map = io.stride_map;
        return (io.int_mode ? "int8" : "float32") + "\t" + width + "\t" + features + "\t" + map.Size(FD_BATCH) + "\t" +
               map.Size(FD_HEIGHT) + "\t" + map.Size(FD_WIDTH) + "\t" +
               hash.ToString("x16", CultureInfo.InvariantCulture) + "\t" + (first.Length == 0 ? "-" : first.ToString());
    }

    private static LSTMRecognizer LoadRecognizer(string corpus, string quality, string lang)
    {
        string modelPath = Path.Combine(corpus, "models", "tessdata_" + quality, lang + ".traineddata");
        Assert.True(File.Exists(modelPath), "Missing corpus model " + modelPath);
        var manager = new TessdataManager();
        Assert.True(manager.Init(modelPath), "Could not initialize " + modelPath);
        var recognizer = new LSTMRecognizer();
        Assert.True(recognizer.Load(null, string.Empty, manager), "Could not load " + modelPath);
        return recognizer;
    }

    private sealed class Totals
    {
        internal int Cases;
        internal int Recognitions;
        internal int Failed;
        internal int Inverted;
        internal int Labels;
        internal int SimpleDecodes;
        internal int Tensors;
        internal long Values;
        internal readonly List<string> Failures = new List<string>();

        internal void Check(string label, string expected, string actual)
        {
            if (expected != actual)
            {
                Failures.Add(label + ": expected " + expected + " but got " + actual);
            }
        }
    }

    private void Run(Func<CaseRow, bool> filter)
    {
        string? reference = Environment.GetEnvironmentVariable("TESS_RECOGNIZE_REFERENCE");
        string? expectedPath = Environment.GetEnvironmentVariable("TESS_RECOGNIZE_EXPECTED");
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(expectedPath) ||
            string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_RECOGNIZE_REFERENCE, TESS_RECOGNIZE_EXPECTED and TESS_CORPUS_DIR are required in CI.");
            output.WriteLine("The recognize reference or the corpus is not available; the check is skipped locally.");
            return;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        Expected expected = ParseExpected(expectedPath);
        List<CaseRow> cases = ReadCases(Path.Combine(reference, "cases.tsv"));
        Assert.Equal(expected.Done, cases.Count);
        var totals = new Totals();
        var models = new Dictionary<string, LSTMRecognizer>();
        foreach (CaseRow c in cases)
        {
            string modelKey = c.Quality + "/" + c.Lang;
            if (!models.TryGetValue(modelKey, out LSTMRecognizer? recognizer))
            {
                recognizer = LoadRecognizer(corpus, c.Quality, c.Lang);
                models[modelKey] = recognizer;
                CheckModel(totals, expected, modelKey, recognizer);
            }
            if (!filter(c))
            {
                continue;
            }
            Assert.True(expected.EndedCases.Contains(c.Id), c.Id + ": the reference has no END row");
            RunCase(totals, expected, c, recognizer, Path.Combine(reference, "images", c.Image));
        }
        output.WriteLine(totals.Cases + " cases, " + totals.Recognitions + " recognitions compared (" + totals.Failed +
                         " of them failed natively, " + totals.Inverted + " ran the inverted pass), " + totals.Tensors +
                         " tensors (" + totals.Values + " values) bit for bit, " + totals.Labels +
                         " native beam search labelings decoded to text, " + totals.SimpleDecodes +
                         " greedy decodings compared.");
        foreach (string failure in totals.Failures.Take(30))
        {
            output.WriteLine(failure);
        }
        Assert.True(totals.Failures.Count == 0, totals.Failures.Count + " differences, the first: " +
                                               (totals.Failures.Count > 0 ? totals.Failures[0] : string.Empty));
        Assert.True(totals.Cases > 0 && totals.Tensors > 0);
    }

    // The MODEL row and the DecodeSingleLabel of every label of the model.
    private static void CheckModel(Totals totals, Expected expected, string key, LSTMRecognizer recognizer)
    {
        Assert.True(expected.Models.TryGetValue(key, out string[]? m), "No MODEL row for " + key);
        string actual = string.Join("\t", new[]
        {
            recognizer.NumOutputs().ToString(CultureInfo.InvariantCulture),
            recognizer.NullChar.ToString(CultureInfo.InvariantCulture),
            recognizer.IsIntMode() ? "1" : "0",
            recognizer.IntInput() ? "1" : "0",
            recognizer.SimpleTextOutput() ? "1" : "0",
            recognizer.IsRecoding() ? "1" : "0",
            recognizer.GetNetworkObject().XScaleFactor().ToString(CultureInfo.InvariantCulture),
        });
        totals.Check(key + " MODEL", string.Join("\t", m!.Skip(3)), actual);
        Dictionary<int, string> labels = expected.SingleLabels[key];
        totals.Check(key + " label count", labels.Count.ToString(CultureInfo.InvariantCulture),
                     recognizer.NumOutputs().ToString(CultureInfo.InvariantCulture));
        for (int label = 0; label < recognizer.NumOutputs(); ++label)
        {
            totals.Check(key + " DecodeSingleLabel(" + label + ")", labels.GetValueOrDefault(label, "?"),
                         Hex(recognizer.DecodeSingleLabel(label)));
        }
    }

    private static string One(Dictionary<string, List<string[]>> rows, string tag, string label)
    {
        Assert.True(rows.TryGetValue(tag, out List<string[]>? list) && list.Count >= 1, label + ": no " + tag + " row");
        return string.Join("\t", list![0]);
    }

    private static List<int> ParseList(string field)
    {
        return field == "-" ? new List<int>() : field.Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToList();
    }

    private void RunCase(Totals totals, Expected expected, CaseRow c, LSTMRecognizer recognizer, string imagePath)
    {
        Assert.True(File.Exists(imagePath), "Missing image " + imagePath);
        Pix pix = Pix.Read(imagePath);
        var data = new ImageData(false, pix);
        ++totals.Cases;
        foreach ((char name, float threshold, bool reInvert, bool upsideDown) in Variants)
        {
            string label = c.Id + " " + c.Quality + "/" + c.Lang + " " + c.Image + " variant " + name;
            Assert.True(expected.Variants.TryGetValue((c.Id, name), out Dictionary<string, List<string[]>>? rows),
                label + ": no rows in the reference");
            var inputs = new NetworkIO();
            var outputs = new NetworkIO();
            bool ok = recognizer.RecognizeLine(data, threshold, false, reInvert, upsideDown, out float scale, inputs, outputs);
            ++totals.Recognitions;
            string[] v = rows!["V"][0];
            totals.Check(label + " ok", v[0], ok ? "1" : "0");
            if (v[0] == "0")
            {
                ++totals.Failed;
                continue;
            }
            if (!ok)
            {
                continue;
            }
            totals.Check(label + " scale factor", v[1], Bits(scale));
            totals.Check(label + " inputs", One(rows, "IN", label), Tensor(inputs));
            totals.Check(label + " outputs", One(rows, "OUT", label), Tensor(outputs));
            totals.Tensors += 2;
            totals.Values += (long)inputs.Width() * inputs.NumFeatures() + (long)outputs.Width() * outputs.NumFeatures();
            if (name == 'C' && expected.Variants.TryGetValue((c.Id, 'A'), out Dictionary<string, List<string[]>>? plain) &&
                plain.TryGetValue("IN", out List<string[]>? plainInput) &&
                string.Join("	", plainInput[0]) != One(rows, "IN", label))
            {
                // The inverted image gave the better outputs: the inputs are not the plain ones.
                ++totals.Inverted;
            }
            recognizer.OutputStats(outputs, out float min, out float mean, out float sd);
            totals.Check(label + " OutputStats", One(rows, "STATS", label), Bits(min) + "\t" + Bits(mean) + "\t" + Bits(sd));

            // LabelsFromOutputs: the managed beam search is M2.6, so a CTC model throws and the
            // native labels are decoded to text instead.
            string[] lab = rows["LAB"][0];
            List<int> nativeLabels = ParseList(lab[0]);
            if (recognizer.SimpleTextOutput())
            {
                var labels = new List<int>();
                var xcoords = new List<int>();
                recognizer.LabelsFromOutputs(outputs, labels, xcoords);
                totals.Check(label + " LabelsFromOutputs", lab[0] + "\t" + lab[1], IntList(labels) + "\t" + IntList(xcoords));
            }
            else
            {
                Assert.Throws<NotImplementedException>(
                    () => recognizer.LabelsFromOutputs(outputs, new List<int>(), new List<int>()));
            }
            totals.Check(label + " DecodeLabels of the native labels", One(rows, "TXT", label),
                         Hex(recognizer.DecodeLabels(nativeLabels)));
            ++totals.Labels;

            var simple = new List<int>();
            var simpleX = new List<int>();
            recognizer.LabelsViaSimpleText(outputs, simple, simpleX);
            string[] slab = rows["SLAB"][0];
            totals.Check(label + " LabelsViaSimpleText", slab[0] + "\t" + slab[1], IntList(simple) + "\t" + IntList(simpleX));
            totals.Check(label + " DecodeLabels of the greedy labels", One(rows, "STXT", label),
                         Hex(recognizer.DecodeLabels(simple)));
            List<string[]> dlb = rows.GetValueOrDefault("DLB") ?? new List<string[]>();
            totals.Check(label + " DecodeLabel count", dlb.Count.ToString(CultureInfo.InvariantCulture),
                         simple.Count.ToString(CultureInfo.InvariantCulture));
            for (int start = 0; start < simple.Count && start < dlb.Count; ++start)
            {
                int[] decoded = { -12345 };
                string text = Hex(recognizer.DecodeLabel(simple, start, out int end, decoded));
                totals.Check(label + " DecodeLabel(" + start + ")", string.Join("\t", dlb[start]),
                             start + "\t" + end + "\t" + decoded[0] + "\t" + text);
            }
            ++totals.SimpleDecodes;
        }
    }

    [Fact]
    public void LineImagesMatchNativeRecognition()
    {
        Run(c => !c.Image.StartsWith("edge_", StringComparison.Ordinal));
    }

    [Fact]
    public void EdgeCasesMatchNativeRecognition()
    {
        Run(c => c.Image.StartsWith("edge_", StringComparison.Ordinal));
    }
}
