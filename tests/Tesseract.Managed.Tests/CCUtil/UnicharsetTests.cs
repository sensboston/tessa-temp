// Port of upstream unittest/unicharset_test.cc and
// unittest/unicharset_load_test.cc (Tesseract 5.5.5), plus corrupt-input
// checks for load_via_fgets. The MultibyteBigrams save/load round trip is
// dropped because save_to_file is not ported (recognition never writes a
// unicharset); its insert and id assertions are kept.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

public sealed class UnicharsetTests
{
    // Loads unicharset text through a TFile, like LoadUnicharset in
    // unicharset_load_test.cc.
    private static bool LoadUnicharset(byte[] text, UNICHARSET unicharset)
    {
        var file = new TFile();
        if (!file.Open(text))
        {
            return false;
        }
        return unicharset.load_from_file(file, false);
    }

    private static bool LoadUnicharset(string text, UNICHARSET unicharset)
    {
        return LoadUnicharset(Encoding.UTF8.GetBytes(text), unicharset);
    }

    // unicharset_test.cc: UnicharsetTest.Basics.
    [Fact]
    public void Basics()
    {
        var u = new UNICHARSET();
        u.unichar_insert("a");
        Assert.Equal(4, u.size());
        u.unichar_insert("f");
        Assert.Equal(5, u.size());
        u.unichar_insert("i");
        Assert.Equal(6, u.size());
        // The fi ligature is NOT added because it can be encoded with a
        // cleanup as f then i.
        u.unichar_insert("\uFB01");
        Assert.Equal(6, u.size());
        u.unichar_insert("e");
        Assert.Equal(7, u.size());
        u.unichar_insert("n");
        Assert.Equal(8, u.size());
        Assert.Equal(4, u.unichar_to_id("f"));
        Assert.Equal(5, u.unichar_to_id("i"));
        // The fi ligature has no valid id.
        Assert.Equal(UNICHAR.INVALID_UNICHAR_ID, u.unichar_to_id("\uFB01"));
        // The fi pair has no valid id.
        Assert.Equal(UNICHAR.INVALID_UNICHAR_ID, u.unichar_to_id("fi"));
        var labels = new List<int>();
        Assert.True(u.encode_string("affine", true, labels, null, out _));
        Assert.Equal(new[] { 3, 4, 4, 5, 7, 6 }, labels);
        // With the fi ligature encoding fails without a pre-cleanup.
        var ligStr = "af\uFB01ne";
        Assert.False(u.encode_string(ligStr, true, labels, null, out _));
        ligStr = UNICHARSET.CleanupString(ligStr);
        Assert.True(u.encode_string(ligStr, true, labels, null, out _));
        Assert.Equal(new[] { 3, 4, 4, 5, 7, 6 }, labels);
    }

    // unicharset_test.cc: UnicharsetTest.Multibyte.
    [Fact]
    public void Multibyte()
    {
        var u = new UNICHARSET();
        // Insert some Arabic letters.
        u.unichar_insert("\u0627");
        Assert.Equal(4, u.size());
        u.unichar_insert("\u062C");
        Assert.Equal(5, u.size());
        u.unichar_insert("\u062F");
        Assert.Equal(6, u.size());
        u.unichar_insert("\uFB01"); // fi ligature is added as fi pair.
        Assert.Equal(7, u.size());
        u.unichar_insert("\u062B");
        Assert.Equal(8, u.size());
        u.unichar_insert("\u0635");
        Assert.Equal(9, u.size());
        Assert.Equal(3, u.unichar_to_id("\u0627"));
        Assert.Equal(4, u.unichar_to_id("\u062C"));
        // The first two bytes of this string is U+0627, which matches id 3.
        Assert.Equal(3, u.unichar_to_id("\u0627\u062C", 2));
        Assert.Equal(5, u.unichar_to_id("\u062F"));
        // Individual f and i are not present, but they are there as a pair.
        Assert.Equal(UNICHAR.INVALID_UNICHAR_ID, u.unichar_to_id("f"));
        Assert.Equal(UNICHAR.INVALID_UNICHAR_ID, u.unichar_to_id("i"));
        Assert.Equal(6, u.unichar_to_id("fi"));
        // The fi ligature is findable.
        Assert.Equal(6, u.unichar_to_id("\uFB01"));
        var labels = new List<int>();
        Assert.True(u.encode_string("\u0627\u062C\u062C\u062F\u0635\u062B", true, labels, null, out _));
        Assert.Equal(new[] { 3, 4, 4, 5, 8, 7 }, labels);
        // With the fi ligature the fi is picked out.
        var lengths = new List<byte>();
        var srcStr = "\u0627\u062C\uFB01\u0635\u062B";
        // src_str has to be pre-cleaned for lengths to be correct.
        var cleaned = UNICHARSET.CleanupString(srcStr);
        Assert.True(u.encode_string(cleaned, true, labels, lengths, out var encodedLength));
        Assert.Equal((uint)Encoding.UTF8.GetByteCount(cleaned), encodedLength);
        Assert.Equal(new byte[] { 2, 2, 2, 2, 2 }, lengths);
        Assert.Equal(new[] { 3, 4, 6, 8, 7 }, labels);
    }

    // unicharset_test.cc: UnicharsetTest.MultibyteBigrams, without the
    // save_to_file/load_from_file round trip (saving is not ported).
    [Fact]
    public void MultibyteBigrams()
    {
        var u = new UNICHARSET();
        // Insert some Kannada letters.
        u.unichar_insert("\u0C9C");
        Assert.Equal(4, u.size());
        u.unichar_insert("\u0CAD");
        Assert.Equal(5, u.size());
        u.unichar_insert("\u0CCD\u0C9C");
        Assert.Equal(6, u.size());
        u.unichar_insert("\u0CCD");
        Assert.Equal(7, u.size());
        // By default the encodable bigram is NOT added.
        u.unichar_insert("\u0CCD\u0CAD");
        Assert.Equal(7, u.size());
        // It is added if we force it to be.
        u.unichar_insert("\u0CCD\u0CAD", OldUncleanUnichars.kTrue);
        Assert.Equal(8, u.size());
        Assert.Equal(3, u.unichar_to_id("\u0C9C"));
        Assert.Equal(4, u.unichar_to_id("\u0CAD"));
        Assert.Equal(5, u.unichar_to_id("\u0CCD\u0C9C"));
        Assert.Equal(6, u.unichar_to_id("\u0CCD"));
        Assert.Equal(7, u.unichar_to_id("\u0CCD\u0CAD"));
    }

    // unicharset_test.cc: UnicharsetTest.OldStyle. The fixture is the
    // upstream test/testdata/eng.unicharset (111 entries, fi at id 107,
    // fl at id 110), copied to the test output directory.
    [Fact]
    public void OldStyle()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "eng.unicharset");
        Assert.True(File.Exists(path), "Fixture not found: " + path);
        var u = new UNICHARSET();
        Assert.True(u.load_from_file(path));
        Assert.Equal(111, u.size());
        Assert.Equal(107, u.unichar_to_id("\uFB01"));
        Assert.Equal(110, u.unichar_to_id("\uFB02"));
        Assert.Equal(Encoding.UTF8.GetBytes("\uFB01"), u.id_to_unichar(107));
    }

    // unicharset_test.cc: UnicharsetTest.SpaceDelimited.
    [Fact]
    public void SpaceDelimited()
    {
        // The id of a script which is missing in the unicharset is the id of
        // the null script, so characters with the null script (like the
        // space) must not be reported as not space delimited.
        var u = new UNICHARSET();
        u.unichar_insert(" ");
        u.unichar_insert("a");
        Assert.Equal((int)SpecialUnicharCodes.UNICHAR_SPACE, u.unichar_to_id(" "));
        u.set_script(u.unichar_to_id("a"), "Latin");
        u.post_load_setup();
        Assert.True(u.IsSpaceDelimited((int)SpecialUnicharCodes.UNICHAR_SPACE));
        Assert.True(u.IsSpaceDelimited(u.unichar_to_id("a")));
        Assert.True(u.IsSpaceDelimited(UNICHAR.INVALID_UNICHAR_ID));
        // With a script which is not space delimited.
        u.unichar_insert("\u4E2D");
        u.set_script(u.unichar_to_id("\u4E2D"), "Han");
        u.post_load_setup();
        Assert.True(u.IsSpaceDelimited((int)SpecialUnicharCodes.UNICHAR_SPACE));
        Assert.True(u.IsSpaceDelimited(u.unichar_to_id("a")));
        Assert.False(u.IsSpaceDelimited(u.unichar_to_id("\u4E2D")));
    }

    // unicharset_load_test.cc: RejectsDuplicateRepresentation. A duplicate
    // representation makes the second insert a no-op, desynchronizing the
    // id loop from the unichars vector.
    [Fact]
    public void RejectsDuplicateRepresentation()
    {
        var unicharset = new UNICHARSET();
        Assert.False(LoadUnicharset("3\nA 0 Latin\nA 0 Latin\nB 0 Latin\n", unicharset));
        Assert.Equal(1, unicharset.size());
    }

    // unicharset_load_test.cc: RejectsNonPositiveCount.
    [Fact]
    public void RejectsNonPositiveCount()
    {
        foreach (var text in new[] { "0\n", "-1\n" })
        {
            var unicharset = new UNICHARSET();
            Assert.False(LoadUnicharset(text, unicharset));
        }
    }

    // unicharset_load_test.cc: RejectsOversizedCount. MAX_NUM_CLASSES + 1
    // must be rejected with an empty set.
    [Fact]
    public void RejectsOversizedCount()
    {
        var text = (UNICHARSET.MaxNumClasses + 1) + "\nA 0 Latin\n";
        var unicharset = new UNICHARSET();
        Assert.False(LoadUnicharset(text, unicharset));
        Assert.Equal(0, unicharset.size());
    }

    // unicharset_load_test.cc: AcceptsMaximumCount. Exactly
    // MAX_NUM_CLASSES entries must be accepted.
    [Fact]
    public void AcceptsMaximumCount()
    {
        var builder = new StringBuilder();
        builder.Append(UNICHARSET.MaxNumClasses);
        builder.Append('\n');
        for (var i = 0; i < UNICHARSET.MaxNumClasses; i++)
        {
            builder.Append('c');
            builder.Append(i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture));
            builder.Append(" 0 Latin\n");
        }
        var unicharset = new UNICHARSET();
        Assert.True(LoadUnicharset(builder.ToString(), unicharset));
        Assert.Equal(UNICHARSET.MaxNumClasses, unicharset.size());
    }

    // unicharset_load_test.cc: AcceptsValidUnicharset.
    [Fact]
    public void AcceptsValidUnicharset()
    {
        var unicharset = new UNICHARSET();
        Assert.True(LoadUnicharset("3\nA 0 Latin\nB 0 Latin\nC 0 Latin\n", unicharset));
        Assert.Equal(3, unicharset.size());
        Assert.Equal("B", Encoding.UTF8.GetString(unicharset.id_to_unichar(1)));
    }

    // Corrupt inputs: truncated files, a wrong count and unreadable
    // property tokens are rejected with false, as upstream, and leave no
    // unhandled exception. A broken UTF-8 token is accepted raw, because
    // the loader stores representations as bytes.
    [Fact]
    public void RejectsTruncatedAndWrongCount()
    {
        var truncated = new UNICHARSET();
        Assert.False(LoadUnicharset("2\nA 0 Latin\n", truncated));
        Assert.Equal(1, truncated.size());
        var wrongCount = new UNICHARSET();
        Assert.False(LoadUnicharset("5\nA 0 Latin\nB 0 Latin\n", wrongCount));
        var badCount = new UNICHARSET();
        Assert.False(LoadUnicharset("abc\nA 0 Latin\n", badCount));
        Assert.Equal(0, badCount.size());
        var badProperties = new UNICHARSET();
        Assert.False(LoadUnicharset("1\nA zz Latin\n", badProperties));
        Assert.Equal(0, badProperties.size());
        var empty = new UNICHARSET();
        Assert.False(LoadUnicharset("", empty));
        Assert.False(empty.load_from_inmemory_file(Array.Empty<byte>()));
        Assert.False(empty.load_from_inmemory_file(null!));
    }

    [Fact]
    public void BrokenUtf8TokenIsStoredRaw()
    {
        var text = new List<byte>();
        text.AddRange(Encoding.ASCII.GetBytes("2\n"));
        text.Add(0x80);
        text.Add(0x81);
        text.AddRange(Encoding.ASCII.GetBytes(" 0 Latin\nB 0 Latin\n"));
        var unicharset = new UNICHARSET();
        Assert.True(LoadUnicharset(text.ToArray(), unicharset));
        Assert.Equal(2, unicharset.size());
        Assert.Equal(new byte[] { 0x80, 0x81 }, unicharset.id_to_unichar(0));
    }

    // A full-statistics line, as written by training tools: every field
    // lands where the cascade puts it. The full line is the second entry,
    // because get_normed_unichar always returns a space for id 0
    // (UNICHAR_SPACE), as upstream.
    [Fact]
    public void FullStatsLine()
    {
        var unicharset = new UNICHARSET();
        Assert.True(LoadUnicharset("2\nX 0 Latin\nI 5 59,68,216,255,10,155,0,50,29,173 Latin 7 0 1 I\n", unicharset));
        Assert.Equal(2, unicharset.size());
        Assert.Equal(" ", Encoding.UTF8.GetString(unicharset.get_normed_unichar(0)));
        Assert.True(unicharset.get_isalpha(1));
        Assert.True(unicharset.get_isupper(1));
        Assert.False(unicharset.get_islower(1));
        Assert.Equal("Latin", unicharset.get_script_from_script_id(unicharset.get_script(1)));
        Assert.Equal(1, unicharset.get_other_case(1));
        Assert.Equal(1, unicharset.get_mirror(1));
        Assert.Equal(UNICHARSET.Direction.U_LEFT_TO_RIGHT, unicharset.get_direction(1));
        unicharset.get_top_bottom(1, out var minBottom, out var maxBottom, out var minTop, out var maxTop);
        Assert.Equal(59, minBottom);
        Assert.Equal(68, maxBottom);
        Assert.Equal(216, minTop);
        Assert.Equal(255, maxTop);
        unicharset.get_width_stats(1, out var width, out var widthSd);
        Assert.Equal(10.0f, width);
        Assert.Equal(155.0f, widthSd);
        unicharset.get_bearing_stats(1, out var bearing, out var bearingSd);
        Assert.Equal(0.0f, bearing);
        Assert.Equal(50.0f, bearingSd);
        unicharset.get_advance_stats(1, out var advance, out var advanceSd);
        Assert.Equal(29.0f, advance);
        Assert.Equal(173.0f, advanceSd);
        Assert.Equal("I", Encoding.UTF8.GetString(unicharset.get_normed_unichar(1)));
        Assert.Equal(new[] { 1 }, unicharset.normed_ids(1));
    }

    // Properties are hex: 0x1f sets all five flags.
    [Fact]
    public void HexProperties()
    {
        var unicharset = new UNICHARSET();
        Assert.True(LoadUnicharset("1\nA 0x1f Latin\n", unicharset));
        Assert.Equal(0x1fu, unicharset.get_properties(0));
        Assert.True(unicharset.get_isalpha(0));
        Assert.True(unicharset.get_islower(0));
        Assert.True(unicharset.get_isupper(0));
        Assert.True(unicharset.get_isdigit(0));
        Assert.True(unicharset.get_ispunctuation(0));
    }

    // The in-memory loader takes the same path as the TFile loader.
    [Fact]
    public void InMemoryLoad()
    {
        var unicharset = new UNICHARSET();
        Assert.True(unicharset.load_from_inmemory_file(Encoding.UTF8.GetBytes("3\nA 0 Latin\nB 0 Latin\nC 0 Latin\n")));
        Assert.Equal(3, unicharset.size());
        Assert.Equal("B", Encoding.UTF8.GetString(unicharset.id_to_unichar(1)));
    }

    // The constructor inserts the three special codes; Joined is an ngram.
    [Fact]
    public void SpecialCodes()
    {
        var u = new UNICHARSET();
        Assert.Equal(3, u.size());
        Assert.Equal(" ", Encoding.UTF8.GetString(u.id_to_unichar((int)SpecialUnicharCodes.UNICHAR_SPACE)));
        Assert.Equal("Joined", Encoding.UTF8.GetString(u.id_to_unichar((int)SpecialUnicharCodes.UNICHAR_JOINED)));
        Assert.Equal("|Broken|0|1", Encoding.UTF8.GetString(u.id_to_unichar((int)SpecialUnicharCodes.UNICHAR_BROKEN)));
        Assert.True(u.get_isngram((int)SpecialUnicharCodes.UNICHAR_JOINED));
        Assert.True(u.has_special_codes());
        var fragment = u.get_fragment((int)SpecialUnicharCodes.UNICHAR_BROKEN);
        Assert.NotNull(fragment);
        // CHAR_FRAGMENT::to_string returns just the unichar when total is 1.
        Assert.Equal("Broken", Encoding.UTF8.GetString(fragment!.to_string()));
    }

    // encode_string keeps the first segmentation that reaches the
    // longest prefix. "abc" also segments as [ab,c] and [a,bc], and
    // "ffi" as [f,fi], [ff,i] and [ffi], but the unknown '#' stops the
    // encoding at the same offset for every segmentation, so the
    // strict > in the recursive best-so-far update decides: the
    // first-found segmentation ([a,b,c], [f,f,i]) must be reported,
    // not a later equal-length one.
    [Fact]
    public void EncodeAmbiguousPrefixKeepsFirstSegmentation()
    {
        var amb = SyntheticUnicharsets.BuildAmb1();
        var labels = new List<int>();
        var lengths = new List<byte>();
        Assert.False(amb.encode_string(Encoding.UTF8.GetBytes("abc#").AsSpan(), true, labels, lengths, out var encodedLength));
        Assert.Equal(3u, encodedLength);
        Assert.Equal(new[] { 3, 4, 5 }, labels);
        Assert.Equal(new byte[] { 1, 1, 1 }, lengths);
        Assert.Equal(1, amb.step(Encoding.UTF8.GetBytes("abc#").AsSpan()));

        var ffi = SyntheticUnicharsets.BuildFfi1();
        var ffiLabels = new List<int>();
        var ffiLengths = new List<byte>();
        Assert.False(ffi.encode_string(Encoding.UTF8.GetBytes("ffi#").AsSpan(), true, ffiLabels, ffiLengths, out encodedLength));
        Assert.Equal(3u, encodedLength);
        Assert.Equal(new[] { 3, 3, 4 }, ffiLabels);
        Assert.Equal(new byte[] { 1, 1, 1 }, ffiLengths);
        Assert.Equal(1, ffi.step(Encoding.UTF8.GetBytes("ffi#").AsSpan()));
    }

    // PartialSetPropertiesFromOther falls back to the character itself
    // (other_case = ch) when the counterpart is absent from the
    // target, for both other_case and mirror.
    [Fact]
    public void SetPropertiesFallsBackToSelfWhenCounterpartAbsent()
    {
        var target = SyntheticUnicharsets.BuildSetPropsTarget();
        target.SetPropertiesFromOther(SyntheticUnicharsets.BuildSetPropsSource());
        var aId = target.unichar_to_id("a");
        var capitalAId = target.unichar_to_id("A");
        var bId = target.unichar_to_id("b");
        var parenId = target.unichar_to_id("(");
        Assert.Equal(capitalAId, target.get_other_case(aId));
        Assert.Equal(aId, target.get_other_case(capitalAId));
        // 'B' is not in the target: b falls back to itself.
        Assert.Equal(bId, target.get_other_case(bId));
        // ')' is not in the target: '(' falls back to itself as mirror.
        Assert.Equal(parenId, target.get_mirror(parenId));
    }

    // The same fallback through AppendOtherUnicharset: the appended Ä
    // points at the source's U+FB01 ligature, which the base absorbed
    // into its ASCII "fi" entry, so Ä falls back to itself.
    [Fact]
    public void AppendOtherFallsBackToSelfWhenCounterpartAbsent()
    {
        var baseSet = SyntheticUnicharsets.BuildAppendBase();
        baseSet.AppendOtherUnicharset(SyntheticUnicharsets.BuildAppendSrc());
        var aDiaeresisId = baseSet.unichar_to_id(SyntheticUnicharsets.CapitalADiaeresis.AsSpan());
        Assert.True(aDiaeresisId >= 0);
        Assert.Equal(aDiaeresisId, baseSet.get_other_case(aDiaeresisId));
        Assert.Equal(aDiaeresisId, baseSet.get_mirror(aDiaeresisId));
    }
}
