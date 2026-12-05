// M2.6: port of unittest/recodebeam_test.cc of Tesseract 5.5.5 (the synthetic network outputs), run on the
// managed RecodeBeamSearch.
//
// What is ported: the generators of synthetic outputs (GenerateRandomPaddedOutputs, EncodeUTF8,
// GenerateSyntheticOutputs) and ExpectCorrect (the labels of ExtractBestPathAsLabels decoded through the
// recoder, and the text of ExtractBestPathAsUnicharIds), for the tests DoesChinese, DoesJapanese,
// DoesKorean, DoesKannada, DoesMarathi and DoesEnglish.
//
// What is different, and why:
// - Upstream builds the recoder of each language with UnicharCompress::ComputeEncoding (training code, not
//   ported) from a unicharset file of its test data (chi_tra, chi_sim, jpn, kor, kan, mar, eng), which are not in
//   this repository. Here the recoder and the unicharset come from the models of the corpus (chi_sim for the
//   Han encoding, hin for the Indic encoding, ara, rus, deu, eng), which are the real recoders of
//   tessdata_fast and tessdata_best, and from the pass-through recoder (SetupPassThrough) of the test
//   unicharset eng.unicharset. The test names say which model.
// - The third part of upstream ExpectCorrect (ExtractBestPathAsWords, then the text of the WERD_RES words)
//   needs WERD_RES, which is not ported yet.
// - DISABLED_EngDictionary, DISABLED_ChiDictionary and DISABLED_MultiCodeSequences are disabled upstream
//   (they need eng_beam, zh_hans and vie.d traineddata and unicharsets that are not available here).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Tesseract.CCUtil;
using Tesseract.Lstm;
using Xunit.Abstractions;

namespace Tesseract.Tests.Lstm;

public sealed class RecodeBeamTests
{
    // Number of characters to test beam search with.
    private const int kNumChars = 100;

    // Amount of extra random data to pad with after.
    private const int kPadding = 64;

    private readonly ITestOutputHelper output;

    public RecodeBeamTests(ITestOutputHelper output) => this.output = output;

    // The state of the RecodeBeamTest fixture.
    private sealed class Fixture
    {
        internal UNICHARSET Unicharset = new UNICHARSET();
        internal UnicharCompress Recoder = new UnicharCompress();
        internal int UnicharNullChar;
        internal int EncodedNullChar;

        // RecodeBeamTest::LoadUnicharset for a unicharset with the pass-through recoder.
        internal static Fixture FromUnicharset(string unicharsetPath)
        {
            var f = new Fixture();
            Assert.True(f.Unicharset.load_from_file(unicharsetPath));
            f.UnicharNullChar = f.Unicharset.has_special_codes() ? (int)SpecialUnicharCodes.UNICHAR_BROKEN
                                                                  : (int)f.Unicharset.size();
            f.Recoder.SetupPassThrough(f.Unicharset);
            f.Finish();
            return f;
        }

        // The same with the unicharset and the recoder of a model of the corpus.
        internal static Fixture FromModel(string modelPath)
        {
            var manager = new TessdataManager();
            Assert.True(manager.Init(modelPath), "Could not initialize " + modelPath);
            var recognizer = new LSTMRecognizer();
            Assert.True(recognizer.Load(null, string.Empty, manager), "Could not load " + modelPath);
            var f = new Fixture { Unicharset = recognizer.GetUnicharset(), Recoder = recognizer.GetRecoder() };
            f.UnicharNullChar = f.Unicharset.has_special_codes() ? (int)SpecialUnicharCodes.UNICHAR_BROKEN
                                                                  : (int)f.Unicharset.size();
            f.Finish();
            Assert.Equal(recognizer.NullChar, f.EncodedNullChar);
            return f;
        }

        private void Finish()
        {
            var code = new RecodedCharID();
            Recoder.EncodeUnichar((uint)UnicharNullChar, code);
            EncodedNullChar = code[0];
            // Space should encode as itself.
            Recoder.EncodeUnichar((uint)SpecialUnicharCodes.UNICHAR_SPACE, code);
            Assert.Equal((int)SpecialUnicharCodes.UNICHAR_SPACE, code[0]);
        }

        // RecodeBeamTest::GenerateRandomPaddedOutputs. Generates easy encoding of the given unichar_ids, and
        // pads with at least padding of random data.
        internal Generic2DArray<float> GenerateRandomPaddedOutputs(IReadOnlyList<int> unichar_ids, int padding)
        {
            int width = unichar_ids.Count * 2 * RecodedCharID.kMaxCodeLen;
            int num_codes = Recoder.code_range();
            var outputs = new Generic2DArray<float>(width + padding, num_codes, 0.0f);
            // Fill with random data.
            var random = new TRand();
            for (int t = 0; t < width; ++t)
            {
                for (int i = 0; i < num_codes; ++i)
                {
                    outputs[t, i] = (float)random.UnsignedRand(0.25);
                }
            }
            int tt = 0;
            foreach (int unichar_id in unichar_ids)
            {
                var code = new RecodedCharID();
                int len = Recoder.EncodeUnichar((uint)unichar_id, code);
                Assert.NotEqual(0, len);
                for (uint j = 0; j < len; ++j)
                {
                    // Make the desired answer a clear winner.
                    if (j > 0 && code[j] == code[j - 1])
                    {
                        // We will collapse adjacent equal codes so put a null in between.
                        outputs[tt++, EncodedNullChar] = 1.0f;
                    }
                    outputs[tt++, code[j]] = 1.0f;
                }
                // Put a 0 as a null char in between.
                outputs[tt++, EncodedNullChar] = 1.0f;
            }
            // Normalize the probs.
            for (int t = 0; t < width; ++t)
            {
                double sum = 0.0;
                for (int i = 0; i < num_codes; ++i)
                {
                    sum += outputs[t, i];
                }
                for (int i = 0; i < num_codes; ++i)
                {
                    outputs[t, i] = (float)(outputs[t, i] / sum);
                }
            }
            return outputs;
        }

        // RecodeBeamTest::EncodeUTF8. Encodes a utf8 string (character) as unichar_id, then recodes, and sets
        // the score for the appropriate sequence of codes, returning the ending t.
        internal int EncodeUTF8(string utf8_str, float score, int start_t, TRand? random, Generic2DArray<float> outputs)
        {
            int t = start_t;
            var unichar_ids = new List<int>();
            Assert.True(Unicharset.encode_string(utf8_str, true, unichar_ids, null, out _));
            if (unichar_ids.Count == 0 || utf8_str.Length == 0)
            {
                unichar_ids.Clear();
                unichar_ids.Add(UnicharNullChar);
            }
            int num_ids = unichar_ids.Count;
            for (int u = 0; u < num_ids; ++u)
            {
                var code = new RecodedCharID();
                int len = Recoder.EncodeUnichar((uint)unichar_ids[u], code);
                Assert.NotEqual(0, len);
                for (uint i = 0; i < len; ++i)
                {
                    // Apply the desired score.
                    outputs[t++, code[i]] = score;
                    if (random != null && t + (num_ids - u) * RecodedCharID.kMaxCodeLen < outputs.Dim1)
                    {
                        int dups = (int)random.UnsignedRand(3.0);
                        for (int d = 0; d < dups; ++d)
                        {
                            // Duplicate the desired score.
                            outputs[t++, code[i]] = score;
                        }
                    }
                }
                if (random != null && t + (num_ids - u) * RecodedCharID.kMaxCodeLen < outputs.Dim1)
                {
                    int dups = (int)random.UnsignedRand(3.0);
                    for (int d = 0; d < dups; ++d)
                    {
                        // Add a random number of nulls as well.
                        outputs[t++, EncodedNullChar] = score;
                    }
                }
            }
            return t;
        }

        // RecodeBeamTest::GenerateSyntheticOutputs. Generates an encoding of the given 4 arrays as synthetic
        // network scores. Uses scores1 for chars1 and scores2 for chars2, and everything else gets the
        // leftovers shared out equally. Note that empty string encodes as the null_char_.
        internal Generic2DArray<float> GenerateSyntheticOutputs(string[] chars1, float[] scores1, string[] chars2,
                                                                float[] scores2, TRand? random)
        {
            int width = chars1.Length;
            int padding = width * RecodedCharID.kMaxCodeLen;
            int num_codes = Recoder.code_range();
            var outputs = new Generic2DArray<float>(width + padding, num_codes, 0.0f);
            int t = 0;
            for (int i = 0; i < width; ++i)
            {
                // In case there is overlap in the codes between 1st and 2nd choice, it is better to encode the
                // 2nd choice first.
                int end_t2 = EncodeUTF8(chars2[i], scores2[i], t, random, outputs);
                int end_t1 = EncodeUTF8(chars1[i], scores1[i], t, random, outputs);
                // Advance t to the max end, setting everything else to the leftovers.
                int max_t = Math.Max(end_t1, end_t2);
                while (t < max_t)
                {
                    double total_score = 0.0;
                    for (int j = 0; j < num_codes; ++j)
                    {
                        total_score += outputs[t, j];
                    }
                    double null_remainder = (1.0 - total_score) / 2.0;
                    double remainder = null_remainder / (num_codes - 2);
                    if (outputs[t, EncodedNullChar] < null_remainder)
                    {
                        outputs[t, EncodedNullChar] += (float)null_remainder;
                    }
                    else
                    {
                        remainder += remainder;
                    }
                    for (int j = 0; j < num_codes; ++j)
                    {
                        if (outputs[t, j] == 0.0f)
                        {
                            outputs[t, j] = (float)remainder;
                        }
                    }
                    ++t;
                }
            }
            // Fill the rest with null chars.
            while (t < width + padding)
            {
                outputs[t++, EncodedNullChar] = 1.0f;
            }
            return outputs;
        }

        // RecodeBeamTest::ExpectCorrect(output, transcription).
        internal void ExpectCorrect(Generic2DArray<float> output, IReadOnlyList<int> transcription)
        {
            // Get the utf8 string of the transcription.
            var truth_utf8 = new List<byte>();
            foreach (int i in transcription)
            {
                truth_utf8.AddRange(Unicharset.id_to_unichar(i));
            }
            ExpectCorrect(output, truth_utf8, null);
        }

        // RecodeBeamTest::ExpectCorrect(output, truth_utf8, dict, words) without the words.
        internal void ExpectCorrect(Generic2DArray<float> output, List<byte> truth_utf8, Tesseract.Dict.Dict? dict)
        {
            var beam_search = new RecodeBeamSearch(Recoder, EncodedNullChar, false, dict);
            beam_search.Decode(output, 3.5, -0.125, -25.0, null);
            var labels = new List<int>();
            var xcoords = new List<int>();
            beam_search.ExtractBestPathAsLabels(labels, xcoords);
            // Now decode using recoder_.
            var decoded = new List<byte>();
            int end = 1;
            for (int start = 0; start < labels.Count; start = end)
            {
                var code = new RecodedCharID();
                int index = start;
                int uni_id;
                do
                {
                    code.Set(code.length(), labels[index++]);
                    uni_id = Recoder.DecodeUnichar(code);
                }
                while (index < labels.Count && code.length() < RecodedCharID.kMaxCodeLen &&
                       (uni_id == UNICHAR.INVALID_UNICHAR_ID || !Recoder.IsValidFirstCode(labels[index])));
                Assert.NotEqual(UNICHAR.INVALID_UNICHAR_ID, uni_id);
                // To the extent of truth_utf8, we expect decoded to match, but if transcription is shorter, that
                // is OK too, as we may just be testing that we get a valid sequence when padded with random
                // data.
                if (uni_id != UnicharNullChar && decoded.Count < truth_utf8.Count)
                {
                    decoded.AddRange(Unicharset.id_to_unichar(uni_id));
                }
                end = index;
            }
            Assert.Equal(truth_utf8, decoded);

            // Check that ExtractBestPathAsUnicharIds does the same thing.
            var unichar_ids = new List<int>();
            var certainties = new List<float>();
            var ratings = new List<float>();
            beam_search.ExtractBestPathAsUnicharIds(false, Unicharset, unichar_ids, certainties, ratings, xcoords);
            var u_decoded = new List<byte>();
            for (int u = 0; u < unichar_ids.Count; ++u)
            {
                if (u_decoded.Count < truth_utf8.Count)
                {
                    u_decoded.AddRange(Unicharset.id_to_unichar(unichar_ids[u]));
                }
            }
            Assert.Equal(truth_utf8, u_decoded);
            // The third check of upstream (ExtractBestPathAsWords) needs WERD_RES.
        }

        // The body of DoesChinese etc: the first kNumChars characters from easy output.
        internal void ReproducesFirstCharacters()
        {
            var transcription = new List<int>();
            int count = Math.Min(kNumChars, (int)Unicharset.size());
            for (int i = (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT; i < count; ++i)
            {
                transcription.Add(i);
            }
            Generic2DArray<float> outputs = GenerateRandomPaddedOutputs(transcription, kPadding);
            ExpectCorrect(outputs, transcription);
        }
    }

    private static string? CorpusModel(string quality, string lang, ITestOutputHelper output)
    {
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrWhiteSpace(corpus))
        {
            Assert.False(string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_CORPUS_DIR is required in CI.");
            output.WriteLine("TESS_CORPUS_DIR is not set; the corpus model tests are skipped locally.");
            return null;
        }
        string path = Path.Combine(corpus, "models", "tessdata_" + quality, lang + ".traineddata");
        Assert.True(File.Exists(path), "Missing corpus model " + path);
        return path;
    }

    // A warm search makes no allocations per time step: the nodes, the dawg vectors, the heaps and the beams
    // are reused (the second decode of the same outputs allocates a few bytes at most, not per step).
    [Fact]
    public void WarmDecodeDoesNotAllocatePerTimeStep()
    {
        Fixture f = Fixture.FromUnicharset(Path.Combine(AppContext.BaseDirectory, "eng.unicharset"));
        var transcription = new List<int>();
        for (int i = (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT; i < 100; ++i)
        {
            transcription.Add(i);
        }
        Generic2DArray<float> outputs = f.GenerateRandomPaddedOutputs(transcription, kPadding);
        var search = new RecodeBeamSearch(f.Recoder, f.EncodedNullChar, false, null);
        for (int i = 0; i < 3; ++i)
        {
            search.Decode(outputs, 3.5, -0.125, -25.0, null);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        search.Decode(outputs, 3.5, -0.125, -25.0, null);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine("Allocated by a warm decode of " + outputs.Dim1 + " time steps: " + allocated + " bytes");
        Assert.True(allocated < 1024, "A warm decode of " + outputs.Dim1 + " time steps allocated " + allocated + " bytes");
    }

    // The same with the dictionary of a model (the real dawgs of the LSTM dictionary).
    [Fact]
    public void WarmDecodeWithDictionaryDoesNotAllocatePerTimeStep()
    {
        string? model = CorpusModel("fast", "eng", output);
        if (model == null)
        {
            return;
        }
        var manager = new TessdataManager();
        Assert.True(manager.Init(model));
        var recognizer = new LSTMRecognizer();
        Assert.True(recognizer.Load(new ParamsVectors(), "eng", manager));
        Assert.NotNull(recognizer.GetDict());
        var f = new Fixture { Unicharset = recognizer.GetUnicharset(), Recoder = recognizer.GetRecoder() };
        f.EncodedNullChar = recognizer.NullChar;
        var transcription = new List<int>();
        for (int i = (int)SpecialUnicharCodes.SPECIAL_UNICHAR_CODES_COUNT; i < 100; ++i)
        {
            transcription.Add(i);
        }
        Generic2DArray<float> outputs = f.GenerateRandomPaddedOutputs(transcription, kPadding);
        var search = new RecodeBeamSearch(f.Recoder, f.EncodedNullChar, false, recognizer.GetDict());
        for (int i = 0; i < 3; ++i)
        {
            search.Decode(outputs, 2.25, -0.085, -25.0 / 7.0, recognizer.GetUnicharset());
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        search.Decode(outputs, 2.25, -0.085, -25.0 / 7.0, recognizer.GetUnicharset());
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        output.WriteLine("Allocated by a warm decode with the dictionary of " + outputs.Dim1 + " time steps: " + allocated +
                         " bytes");
        Assert.True(allocated < 1024, "A warm decode of " + outputs.Dim1 + " time steps allocated " + allocated + " bytes");
    }

    // DoesEnglish with the test unicharset and the pass-through recoder (no corpus needed).
    [Fact]
    public void DoesEnglishWithPassThroughRecoder()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "eng.unicharset");
        Fixture.FromUnicharset(path).ReproducesFirstCharacters();
    }

    // DoesChinese: chi_sim has the Han encoding (several codes per character).
    [Theory]
    [InlineData("fast")]
    [InlineData("best")]
    public void DoesChineseWithChiSimRecoder(string quality)
    {
        string? model = CorpusModel(quality, "chi_sim", output);
        if (model == null)
        {
            return;
        }
        Fixture f = Fixture.FromModel(model);
        output.WriteLine("chi_sim " + quality + ": code range " + f.Recoder.code_range());
        f.ReproducesFirstCharacters();
    }

    // DoesKannada and DoesMarathi: hin has the Indic encoding (the codes of a syllable are a sequence).
    [Theory]
    [InlineData("fast")]
    [InlineData("best")]
    public void DoesIndicWithHinRecoder(string quality)
    {
        string? model = CorpusModel(quality, "hin", output);
        if (model == null)
        {
            return;
        }
        Fixture f = Fixture.FromModel(model);
        output.WriteLine("hin " + quality + ": code range " + f.Recoder.code_range());
        f.ReproducesFirstCharacters();
    }

    // DoesEnglish with the other Latin, Cyrillic and Arabic models.
    [Theory]
    [InlineData("fast", "eng")]
    [InlineData("best", "eng")]
    [InlineData("fast", "deu")]
    [InlineData("fast", "rus")]
    [InlineData("fast", "ara")]
    [InlineData("best", "ara")]
    public void DoesLatinCyrillicArabicWithModelRecoder(string quality, string lang)
    {
        string? model = CorpusModel(quality, lang, output);
        if (model == null)
        {
            return;
        }
        Fixture.FromModel(model).ReproducesFirstCharacters();
    }
}
