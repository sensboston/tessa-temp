// Unit tests of Dict (dict.cpp, context.cpp, hyphen.cpp, stopper.cpp) on small dawgs made in memory.
// Upstream has no unit test of Dict itself (unittest/recodebeam_test.cc uses it through the beam search,
// which is M2.6). No native reference is needed here, so these tests run on every OS; the comparison
// with the native code is in DictDifferentialTests.
using System;
using System.Collections.Generic;
using System.Linq;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Dict;
using BLOB_CHOICE_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>.Iterator;
using BLOB_CHOICE_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOB_CHOICE>;
using DictClass = Tesseract.Dict.Dict;

namespace Tesseract.Tests.Dict;

public sealed class DictTests
{
    private sealed class Fixture
    {
        internal LstmParams Params = new LstmParams();
        internal UNICHARSET Unicharset = DawgTests.LoadEngUnicharset();
        internal DictClass Dict = null!;
        internal TessdataManager Manager = new TessdataManager();

        internal int Id(string s)
        {
            return Unicharset.unichar_to_id(s);
        }

        internal WERD_CHOICE Word(string s)
        {
            return new WERD_CHOICE(s, Unicharset);
        }
    }

    // Builds the dictionary of a tiny language: words "to", "tom", "Tom", "a-b"; punctuation patterns
    // "0", "(0)", "0." where 0 is the pattern placeholder; numbers "0", "00", "000".
    private static Fixture Make(bool withPunctuation = true)
    {
        var f = new Fixture();
        var u = f.Unicharset;
        int[] W(string s) => new WERD_CHOICE(s, u).unichar_ids().ToArray();
        var words = new[] { W("to"), W("tom"), W("Tom"), W("a-b") };
        var punc = new List<int[]>
        {
            new[] { 0 },
            new[] { f.Id("("), 0, f.Id(")") },
            new[] { 0, f.Id(".") },
        };
        var numbers = new List<int[]> { new[] { 0 }, new[] { 0, 0 }, new[] { 0, 0, 0 } };
        var components = new Dictionary<TessdataType, byte[]>
        {
            [TessdataType.TESSDATA_LSTM_SYSTEM_DAWG] = SquishedDawgBuilder.Build(words, u.size()),
            [TessdataType.TESSDATA_LSTM_NUMBER_DAWG] = SquishedDawgBuilder.Build(numbers, u.size()),
        };
        if (withPunctuation)
        {
            components[TessdataType.TESSDATA_LSTM_PUNC_DAWG] = SquishedDawgBuilder.Build(punc, u.size());
        }
        Assert.True(f.Manager.LoadMemBuffer("tiny.traineddata", SyntheticTraineddata.Build(components)));
        f.Dict = new DictClass(u, f.Params.MemberParams, "tiny");
        f.Dict.SetupForLoad(null);
        f.Dict.LoadLSTM("tiny", f.Manager);
        Assert.True(f.Dict.FinishLoad());
        return f;
    }

    // dict.cpp: the constructor registers 41 parameters with these defaults.
    [Fact]
    public void ParametersHaveTheUpstreamDefaults()
    {
        var f = new Fixture();
        var d = new DictClass(f.Unicharset, f.Params.MemberParams, "x");
        Assert.Equal(string.Empty, d.user_words_file.Value);
        Assert.Equal(string.Empty, d.user_words_suffix.Value);
        Assert.Equal(string.Empty, d.user_patterns_file.Value);
        Assert.Equal(string.Empty, d.user_patterns_suffix.Value);
        Assert.True(d.load_system_dawg);
        Assert.True(d.load_freq_dawg);
        Assert.True(d.load_unambig_dawg);
        Assert.True(d.load_punc_dawg);
        Assert.True(d.load_number_dawg);
        Assert.True(d.load_bigram_dawg);
        Assert.Equal(0.125, d.xheight_penalty_subscripts.Value);
        Assert.Equal(0.25, d.xheight_penalty_inconsistent.Value);
        Assert.Equal(1.0, d.segment_penalty_dict_frequent_word.Value);
        Assert.Equal(1.1, d.segment_penalty_dict_case_ok.Value);
        Assert.Equal(1.3125, d.segment_penalty_dict_case_bad.Value);
        Assert.Equal(1.25, d.segment_penalty_dict_nonword.Value);
        Assert.Equal(1.5, d.segment_penalty_garbage.Value);
        Assert.Equal(0, d.dawg_debug_level.Value);
        Assert.Equal(0, d.hyphen_debug_level.Value);
        Assert.False(d.use_only_first_uft8_step);
        Assert.Equal(20.0, d.certainty_scale.Value);
        Assert.Equal(-2.5, d.stopper_nondict_certainty_base.Value);
        Assert.Equal(1.0, d.stopper_phase2_certainty_rejection_offset.Value);
        Assert.Equal(2, d.stopper_smallword_size.Value);
        Assert.Equal(-0.5, d.stopper_certainty_per_char.Value);
        Assert.Equal(3.0, d.stopper_allowable_character_badness.Value);
        Assert.Equal(0, d.stopper_debug_level.Value);
        Assert.False(d.stopper_no_acceptable_choices);
        Assert.Equal(10, d.tessedit_truncate_wordchoice_log.Value);
        Assert.Equal(string.Empty, d.word_to_debug.Value);
        Assert.False(d.segment_nonalphabetic_script);
        Assert.False(d.save_doc_words);
        Assert.Equal(0.0, d.doc_dict_pending_threshold.Value);
        Assert.Equal(-2.25, d.doc_dict_certainty_threshold.Value);
        Assert.Equal(10000, d.max_permuter_attempts.Value);
        Assert.Equal(string.Empty, d.output_ambig_words_file.Value);
    }

    // dict.h: the probability in context stub returns 0, the function pointers can be replaced, and the
    // wildcard is kept.
    [Fact]
    public void StubsAndHooks()
    {
        var f = Make();
        var d = f.Dict;
        Assert.Equal(0.0, d.ProbabilityInContext(new byte[] { 1, 2 }, 2, new byte[] { 3 }, 1));
        d.probability_in_context_ = (lang, context, contextBytes, character, characterBytes) =>
            lang.Length + contextBytes + characterBytes;
        Assert.Equal(4 + 2 + 1, d.ProbabilityInContext(new byte[] { 1, 2 }, 2, new byte[] { 3 }, 1));
        Assert.Equal(UNICHAR.INVALID_UNICHAR_ID, d.WildcardID());
        d.SetWildcardID(7);
        Assert.Equal(7, d.WildcardID());
        d.SetWordsegRatingAdjustFactor(0.5f);

        // A replaced letter_is_okay_ is used by valid_word.
        var calls = 0;
        d.letter_is_okay_ = (args, unicharset, id, end) =>
        {
            ++calls;
            return d.def_letter_is_okay(args, unicharset, id, end);
        };
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word(f.Word("tom")));
        Assert.Equal(3, calls);
    }

    // dict.cpp: Dict::FinishLoad returns false when no dictionary was loaded.
    [Fact]
    public void FinishLoadNeedsADictionary()
    {
        var f = new Fixture();
        f.Dict = new DictClass(f.Unicharset, f.Params.MemberParams, "none");
        f.Dict.SetupForLoad(null);
        Assert.True(f.Manager.LoadMemBuffer("empty.traineddata", SyntheticTraineddata.Build(new Dictionary<TessdataType, byte[]>())));
        f.Dict.LoadLSTM("none", f.Manager);
        Assert.False(f.Dict.FinishLoad());
        Assert.Equal(0, f.Dict.NumDawgs());
    }

    // dict.cpp: Dict::LoadLSTM and FinishLoad: the order of the dawgs, the cached ones, the successors.
    [Fact]
    public void LoadLstmFindsTheDawgsAndTheirSuccessors()
    {
        var f = Make();
        Assert.Equal(3, f.Dict.NumDawgs());
        Assert.Equal(DawgType.DAWG_TYPE_PUNCTUATION, f.Dict.GetDawg(0)!.type());
        Assert.Equal(DawgType.DAWG_TYPE_WORD, f.Dict.GetDawg(1)!.type());
        Assert.Equal(DawgType.DAWG_TYPE_NUMBER, f.Dict.GetDawg(2)!.type());
        Assert.Same(f.Dict.GetDawg(0), f.Dict.GetPuncDawg());
        Assert.Null(f.Dict.GetUnambigDawg());
        Assert.Equal(new[] { 1, 2 }, f.Dict.successors_[0]);
        Assert.Equal(new[] { 0 }, f.Dict.successors_[1]);
        Assert.Equal(new[] { 0 }, f.Dict.successors_[2]);
        Assert.Null(f.Dict.document_words_);
        Assert.Null(f.Dict.bigram_dawg_);

        // With the punctuation dawg switched off the other dawgs are not subsumed.
        var g = new Fixture();
        g.Dict = new DictClass(g.Unicharset, g.Params.MemberParams, "tiny");
        g.Dict.load_punc_dawg.SetValue(false);
        g.Dict.SetupForLoad(null);
        g.Manager = f.Manager;
        g.Dict.LoadLSTM("tiny", g.Manager);
        Assert.True(g.Dict.FinishLoad());
        Assert.Equal(2, g.Dict.NumDawgs());
        Assert.Null(g.Dict.GetPuncDawg());
        var positions = new DawgPositionVector();
        g.Dict.default_dawgs(positions, false);
        Assert.Equal(2, positions.Count);
        Assert.Equal(0, positions[0].dawg_index);
        Assert.Equal(1, positions[1].dawg_index);
    }

    // dict.cpp: Dict::default_dawgs. With a punctuation dawg only it starts a word.
    [Fact]
    public void DefaultDawgsStartWithThePunctuationDawg()
    {
        var f = Make();
        var positions = new DawgPositionVector();
        f.Dict.default_dawgs(positions, false);
        Assert.Single(positions);
        Assert.Equal(-1, positions[0].dawg_index);
        Assert.Equal(0, positions[0].punc_index);
        Assert.Equal(Dawg.NO_EDGE, positions[0].punc_ref);
        Assert.False(positions[0].back_to_punc);
    }

    // dict.cpp: Dict::valid_word and def_letter_is_okay on words, words with punctuation and numbers.
    [Fact]
    public void ValidWordUsesTheDawgs()
    {
        var f = Make();
        var d = f.Dict;
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word(f.Word("to")));
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word(f.Word("tom")));
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word(f.Word("Tom")));
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word(f.Word("a-b")));
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(f.Word("t")));
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(f.Word("tox")));
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(f.Word("TOM")));
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(f.Word(string.Empty)));
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word(f.Word("(to)")));
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word(f.Word("tom.")));
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(f.Word("(to")));
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word("tom"));
        // Numbers are valid only when the caller asks for them.
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(f.Word("123")));
        Assert.Equal((int)PermuterType.NUMBER_PERM, d.valid_word_or_number(f.Word("123")));
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word_or_number(f.Word("1234")));
    }

    // dict.cpp: def_letter_is_okay rejects the pattern placeholder and clears nothing before it.
    [Fact]
    public void LetterIsOkayRejectsThePatternPlaceholder()
    {
        var f = Make();
        var active = new DawgPositionVector();
        var updated = new DawgPositionVector();
        f.Dict.default_dawgs(active, false);
        updated.Add(new DawgPosition(1, 2, 3, 4, true));
        var args = new DawgArgs(active, updated, PermuterType.SYSTEM_DAWG_PERM);
        Assert.Equal(0, f.Dict.LetterIsOkay(args, f.Unicharset, Dawg.kPatternUnicharID, false));
        Assert.Equal(PermuterType.NO_PERM, args.permuter);
        Assert.Single(updated); // not cleared
        Assert.Throws<TessErrorException>(() => f.Dict.LetterIsOkay(args, f.Unicharset, f.Unicharset.size(), false));
        Assert.Throws<TessErrorException>(() => f.Dict.LetterIsOkay(args, f.Unicharset, -1, false));

        // One letter: "t" is the start of a word, but not a word.
        Assert.NotEqual(0, f.Dict.LetterIsOkay(args, f.Unicharset, f.Id("t"), false));
        Assert.False(args.valid_end);
        Assert.Equal(PermuterType.SYSTEM_DAWG_PERM, args.permuter);
        Assert.Single(args.updated_dawgs);
        Assert.Equal(1, args.updated_dawgs[0].dawg_index);
        Assert.Equal(0, args.updated_dawgs[0].punc_index);
    }

    // context.cpp: Dict::case_ok, the lexical case rules.
    [Theory]
    [InlineData("Abc", 1)]
    [InlineData("ABC", 1)]
    [InlineData("abc", 1)]
    [InlineData("aBc", 0)]
    [InlineData("a", 0)]
    [InlineData("A", 1)]
    [InlineData("a1", 0)]
    [InlineData("A1", 1)]
    [InlineData("1a", 0)]
    [InlineData("12", 1)]
    [InlineData("AbC", 0)]
    [InlineData("", 1)]
    public void CaseOkFollowsTheStateTable(string text, int expected)
    {
        var f = Make();
        Assert.Equal(expected, f.Dict.case_ok(f.Word(text)));
    }

    // context.cpp: Dict::absolute_garbage needs 10 unichars and fewer than half alphanumeric.
    [Fact]
    public void AbsoluteGarbageNeedsLongPunctuationStrings()
    {
        var f = Make();
        Assert.False(f.Dict.absolute_garbage(f.Word("a.b.c.d."), f.Unicharset));
        Assert.True(f.Dict.absolute_garbage(f.Word("....a....."), f.Unicharset));
        Assert.True(f.Dict.absolute_garbage(f.Word(".....a...."), f.Unicharset));
        Assert.False(f.Dict.absolute_garbage(f.Word("abcde....."), f.Unicharset));
        Assert.False(f.Dict.absolute_garbage(f.Word("abcdefghij"), f.Unicharset));
    }

    // dict.cpp: Dict::valid_punctuation.
    [Fact]
    public void ValidPunctuationUsesThePunctuationDawg()
    {
        var f = Make();
        Assert.True(f.Dict.valid_punctuation(f.Word("(abc)")));
        Assert.True(f.Dict.valid_punctuation(f.Word("abc.")));
        Assert.True(f.Dict.valid_punctuation(f.Word("abc")));
        Assert.False(f.Dict.valid_punctuation(f.Word("(abc")));
        Assert.False(f.Dict.valid_punctuation(f.Word("..")));
        Assert.False(f.Dict.valid_punctuation(f.Word(string.Empty)));
        var g = Make(withPunctuation: false);
        Assert.False(g.Dict.valid_punctuation(g.Word("abc")));
    }

    // hyphen.cpp: Dict::reset_hyphen_vars and set_hyphen_word, dict.h: hyphenated and the helpers.
    [Fact]
    public void HyphenStateIsKeptUntilTheNextLine()
    {
        var f = Make();
        var d = f.Dict;
        Assert.False(d.hyphenated());
        Assert.Equal(0, d.hyphen_base_size());

        // "to-" at the end of a line: the hyphen is dropped from the saved word.
        var first = f.Word("to-");
        first.set_rating(5.0f);
        var positions = new DawgPositionVector { new DawgPosition(1, 7, 0, 3, false) };
        d.set_hyphen_word(first, positions);
        Assert.True(d.hyphenated());
        Assert.Equal(2, d.hyphen_base_size());
        positions.Clear();
        Assert.Single(d.hyphen_active_dawgs_); // a copy

        // A worse rating does not replace it, a better one does.
        var worse = f.Word("tom-");
        worse.set_rating(6.0f);
        d.set_hyphen_word(worse, new DawgPositionVector());
        Assert.Equal(2, d.hyphen_base_size());
        var better = f.Word("tom-");
        better.set_rating(4.0f);
        d.set_hyphen_word(better, new DawgPositionVector());
        Assert.Equal(3, d.hyphen_base_size());
        Assert.Empty(d.hyphen_active_dawgs_);

        // The second part of the word is checked from the saved state.
        var copy = new WERD_CHOICE(f.Unicharset);
        d.copy_hyphen_info(copy);
        Assert.Equal(3u, copy.length());
        var init = new DawgPositionVector();
        d.init_active_dawgs(init, false);
        Assert.Empty(init);

        // The last word on the line: the state is dropped on the next call with false and kept for true.
        d.reset_hyphen_vars(true);
        Assert.False(d.hyphenated()); // last_word_on_line_ makes hyphenated() false, the word is gone
        Assert.Null(d.hyphen_word_);
        d.set_hyphen_word(better, new DawgPositionVector());
        d.reset_hyphen_vars(false); // true -> false keeps the word
        Assert.NotNull(d.hyphen_word_);
        d.reset_hyphen_vars(false); // false -> false drops it
        Assert.Null(d.hyphen_word_);
    }

    // dict.h: has_hyphen_end only works for the last word on a line and not for the first position.
    [Fact]
    public void HasHyphenEndNeedsTheLastWordOnTheLine()
    {
        var f = Make();
        var d = f.Dict;
        var word = f.Word("tom-");
        Assert.False(d.has_hyphen_end(word));
        d.reset_hyphen_vars(true);
        Assert.True(d.has_hyphen_end(word));
        Assert.False(d.has_hyphen_end(f.Word("tom")));
        Assert.False(d.has_hyphen_end(f.Word("-"))); // first position
        Assert.True(d.has_hyphen_end(f.Unicharset, f.Id("-"), false));
        Assert.False(d.has_hyphen_end(f.Unicharset, f.Id("-"), true));
        Assert.True(d.compound_marker(f.Id("-")));
        Assert.True(d.compound_marker(f.Id("/")));
        Assert.False(d.compound_marker(f.Id("a")));
        Assert.True(d.is_apostrophe(f.Id("'")));
        Assert.False(d.is_apostrophe(f.Id("-")));
    }

    // dict.cpp: valid_word when the word is the second part of a hyphenated word.
    [Fact]
    public void ValidWordContinuesAHyphenatedWord()
    {
        var f = Make();
        var d = f.Dict;
        var first = f.Word("to-");
        // The positions after "to".
        var av = new[] { new DawgPositionVector(), new DawgPositionVector() };
        d.default_dawgs(av[0], false);
        var args = new DawgArgs(av[0], av[1], PermuterType.NO_PERM);
        Assert.NotEqual(0, d.LetterIsOkay(args, f.Unicharset, f.Id("t"), false));
        var after = args.updated_dawgs;
        var args2 = new DawgArgs(after, av[0], PermuterType.NO_PERM);
        Assert.NotEqual(0, d.LetterIsOkay(args2, f.Unicharset, f.Id("o"), false));
        var saved = new DawgPositionVector();
        saved.AddRange(args2.updated_dawgs);
        d.set_hyphen_word(first, saved);
        // "m" continues "to" to "tom".
        Assert.Equal((int)PermuterType.SYSTEM_DAWG_PERM, d.valid_word(f.Word("m")));
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(f.Word("x")));
    }

    // dict.cpp: valid_bigram without a bigram dawg (as in the LSTM load).
    [Fact]
    public void ValidBigramNeedsTheBigramDawg()
    {
        var f = Make();
        Assert.False(f.Dict.valid_bigram(f.Word("to"), f.Word("tom")));
    }

    // stopper.cpp: LengthOfShortestAlphaRun and UniformCertainties.
    [Fact]
    public void StopperHelpers()
    {
        var f = Make();
        var d = f.Dict;
        Assert.Equal(0, d.LengthOfShortestAlphaRun(f.Word("123")));
        Assert.Equal(2, d.LengthOfShortestAlphaRun(f.Word("to")));
        Assert.Equal(2, d.LengthOfShortestAlphaRun(f.Word("tom-to")));
        Assert.Equal(1, d.LengthOfShortestAlphaRun(f.Word("tom-t")));
        Assert.Equal(1, d.LengthOfShortestAlphaRun(f.Word("t-tom")));

        // Two unichars are always uniform; for three the worst one is left out.
        var w = new WERD_CHOICE(f.Unicharset);
        w.append_unichar_id(f.Id("a"), 1, 0.0f, -1.0f);
        w.append_unichar_id(f.Id("b"), 1, 0.0f, -1.0f);
        Assert.Equal(1, d.UniformCertainties(w));
        w.append_unichar_id(f.Id("c"), 1, 0.0f, -1.0f);
        Assert.Equal(1, d.UniformCertainties(w));
        // One much worse certainty: the word certainty (the worst) is below mean - 3 sigma and below the
        // base threshold.
        var bad = new WERD_CHOICE(f.Unicharset);
        bad.append_unichar_id(f.Id("a"), 1, 0.0f, -1.0f);
        bad.append_unichar_id(f.Id("b"), 1, 0.0f, -1.0f);
        bad.append_unichar_id(f.Id("c"), 1, 0.0f, -9.0f);
        Assert.Equal(0, d.UniformCertainties(bad));
    }

    // stopper.cpp: AcceptableChoice and AcceptableResult in the two passes.
    [Fact]
    public void AcceptableChoiceAndResult()
    {
        var f = Make();
        var d = f.Dict;
        var word = f.Word("to");
        word.set_permuter((byte)PermuterType.SYSTEM_DAWG_PERM);
        Assert.True(d.AcceptableChoice(word, XHeightConsistencyEnum.XH_GOOD));
        Assert.True(d.AcceptableChoice(word, XHeightConsistencyEnum.XH_SUBNORMAL));
        Assert.False(d.AcceptableChoice(word, XHeightConsistencyEnum.XH_INCONSISTENT));
        word.set_dangerous_ambig_found_(true);
        Assert.False(d.AcceptableChoice(word, XHeightConsistencyEnum.XH_GOOD));
        word.set_dangerous_ambig_found_(false);
        Assert.False(d.AcceptableChoice(f.Word(string.Empty), XHeightConsistencyEnum.XH_GOOD));

        // A non-word is not accepted in the first pass, and is in the second if the certainty is good.
        var nonword = f.Word("tox");
        nonword.set_permuter((byte)PermuterType.TOP_CHOICE_PERM);
        d.SetupStopperPass1();
        Assert.False(d.AcceptableChoice(nonword, XHeightConsistencyEnum.XH_GOOD));
        d.SetupStopperPass2();
        Assert.True(d.AcceptableChoice(nonword, XHeightConsistencyEnum.XH_GOOD));
        d.stopper_no_acceptable_choices.SetValue(true);
        Assert.False(d.AcceptableChoice(word, XHeightConsistencyEnum.XH_GOOD));
        Assert.False(d.AcceptableResult(word, true));
        d.stopper_no_acceptable_choices.SetValue(false);

        // AcceptableResult needs a single best choice.
        Assert.True(d.AcceptableResult(word, true));
        Assert.False(d.AcceptableResult(word, false));
        Assert.False(d.AcceptableResult(null, true));
        Assert.False(d.AcceptableResult(f.Word(string.Empty), true));
        // The threshold of a non-word is the base minus the second pass offset.
        var weak = new WERD_CHOICE(f.Unicharset);
        weak.append_unichar_id(f.Id("t"), 1, 0.0f, -3.0f);
        weak.append_unichar_id(f.Id("x"), 1, 0.0f, -3.0f);
        d.SetupStopperPass1();
        Assert.False(d.AcceptableResult(weak, true)); // -3.0 > -2.5 is false
        d.SetupStopperPass2();
        Assert.True(d.AcceptableResult(weak, true));
    }

    // dict.cpp: adjust_word, the rating factors for words, non-words, case and the frequent words.
    [Fact]
    public void AdjustWordScalesTheRating()
    {
        var f = Make();
        var d = f.Dict;
        var word = f.Word("Tom");
        word.set_rating(6.0f);
        d.adjust_word(word, false, XHeightConsistencyEnum.XH_GOOD, 0.0f, true, false);
        // (6 + 4) * 1.1 - 4
        Assert.Equal((float)((6.0f + 4) * (0.0f + 1.1)) - 4, word.rating(), 4);
        Assert.Equal((float)(0.0f + 1.1), word.adjust_factor());

        var bad = f.Word("aBc");
        bad.set_rating(6.0f);
        d.adjust_word(bad, false, XHeightConsistencyEnum.XH_SUBNORMAL, 0.5f, false, false);
        Assert.Equal(6.0f, bad.rating()); // modify_rating is false
        Assert.Equal((float)(0.5f + 0.125 + 1.3125), bad.adjust_factor());

        var nonword = f.Word("tox");
        nonword.set_rating(2.0f);
        d.adjust_word(nonword, true, XHeightConsistencyEnum.XH_INCONSISTENT, 0.0f, true, false);
        Assert.Equal((float)(0.25 + 1.25), nonword.adjust_factor());

        var garbage = f.Word("..a");
        garbage.set_rating(2.0f);
        d.adjust_word(garbage, true, XHeightConsistencyEnum.XH_GOOD, 0.0f, true, false);
        Assert.Equal((float)1.5, garbage.adjust_factor()); // punctuation not valid: the garbage factor
    }

    // dict.cpp: Dict::Load, the document dictionary and the frequent words (the non-LSTM dawgs).
    [Fact]
    public void LoadFindsTheLegacyDawgsAndKeepsDocumentWords()
    {
        var f = new Fixture();
        var u = f.Unicharset;
        int[] W(string s) => new WERD_CHOICE(s, u).unichar_ids().ToArray();
        var components = new Dictionary<TessdataType, byte[]>
        {
            [TessdataType.TESSDATA_SYSTEM_DAWG] = SquishedDawgBuilder.Build(new[] { W("to"), W("tom"), W("Tom") }, u.size()),
            [TessdataType.TESSDATA_FREQ_DAWG] = SquishedDawgBuilder.Build(new[] { W("to") }, u.size()),
            [TessdataType.TESSDATA_UNAMBIG_DAWG] = SquishedDawgBuilder.Build(new[] { W("tom") }, u.size()),
            [TessdataType.TESSDATA_BIGRAM_DAWG] = SquishedDawgBuilder.Build(new[] { W("to tom") }, u.size()),
        };
        Assert.True(f.Manager.LoadMemBuffer("legacy.traineddata", SyntheticTraineddata.Build(components)));
        var d = new DictClass(u, f.Params.MemberParams, "legacy");
        f.Dict = d;
        d.SetupForLoad(null);
        d.Load("legacy", f.Manager);
        Assert.True(d.FinishLoad());
        // system, freq, unambig, document words (the bigram dawg and the pending words are not searched).
        Assert.Equal(4, d.NumDawgs());
        Assert.NotNull(d.document_words_);
        Assert.NotNull(d.pending_words_);
        Assert.NotNull(d.bigram_dawg_);
        Assert.Same(d.unambig_dawg_, d.GetUnambigDawg());
        Assert.Equal((int)PermuterType.FREQ_DAWG_PERM, d.valid_word(f.Word("to")));

        // A word that is not valid gets into the document dictionary on its second sighting.
        d.doc_dict_pending_threshold.SetValue(-20.0);
        var word = f.Word("xyz");
        word.set_rating(1.0f);
        word.set_certainty(-3.0f);
        d.add_document_word(word);
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(word));
        d.add_document_word(word);
        Assert.Equal((int)PermuterType.DOC_DAWG_PERM, d.valid_word(word));
        d.ResetDocumentDictionary();
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(word));

        // A word with 4 repeated unichars is never added, nor a single unichar, nor a hyphenated part.
        var rep = f.Word("xxxx");
        rep.set_certainty(-3.0f);
        d.add_document_word(rep);
        d.add_document_word(rep);
        Assert.Equal((int)PermuterType.NO_PERM, d.valid_word(rep));

        // valid_bigram: "to tom" is in the bigram dawg, with digits as '?'.
        Assert.True(d.valid_bigram(f.Word("to"), f.Word("tom")));
        Assert.False(d.valid_bigram(f.Word("tom"), f.Word("to")));
        Assert.True(d.valid_bigram(f.Word("."), f.Word("to"))); // a single punctuation: shorter than 3
        Assert.False(d.valid_bigram(f.Word("..."), f.Word("to")));
    }

    // dict.cpp: add_document_word of a dictionary that was only loaded with LoadLSTM: the document words
    // do not exist and upstream dereferences a null pointer; the early returns still work.
    [Fact]
    public void AddDocumentWordNeedsLoad()
    {
        var f = Make();
        var word = f.Word("xyz");
        word.set_certainty(-3.0f);
        f.Dict.doc_dict_pending_threshold.SetValue(-20.0);
        f.Dict.add_document_word(f.Word("a")); // too short: returns first
        f.Dict.add_document_word(f.Word("to")); // valid word: returns first
        Assert.Throws<NullReferenceException>(() => f.Dict.add_document_word(word));
    }

    // dict.cpp: add_document_word with save_doc_words writes the word to <imagefile>.doc.
    [Fact]
    public void SaveDocWordsAppendsToTheDocFile()
    {
        var f = new Fixture();
        var u = f.Unicharset;
        int[] W(string s) => new WERD_CHOICE(s, u).unichar_ids().ToArray();
        var components = new Dictionary<TessdataType, byte[]>
        {
            [TessdataType.TESSDATA_SYSTEM_DAWG] = SquishedDawgBuilder.Build(new[] { W("to") }, u.size()),
        };
        Assert.True(f.Manager.LoadMemBuffer("doc.traineddata", SyntheticTraineddata.Build(components)));
        var d = new DictClass(u, f.Params.MemberParams, "doc");
        d.SetupForLoad(null);
        d.Load("doc", f.Manager);
        Assert.True(d.FinishLoad());
        var image = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dict_doc_" + Guid.NewGuid().ToString("N"));
        d.ImageFile = image;
        d.save_doc_words.SetValue(true);
        d.doc_dict_pending_threshold.SetValue(-20.0);
        var word = f.Word("xyz");
        word.set_certainty(-3.0f);
        try
        {
            d.add_document_word(word); // pending
            d.add_document_word(word); // saved
            Assert.True(System.IO.File.Exists(image + ".doc"));
            Assert.Single(System.IO.File.ReadAllLines(image + ".doc"));
        }
        finally
        {
            System.IO.File.Delete(image + ".doc");
        }
    }

    // dict.cpp: End frees the dawgs and may be called twice; SetupForLoad ends a loaded dictionary.
    [Fact]
    public void EndIsIdempotentAndSetupForLoadEnds()
    {
        var f = Make();
        var cache = new DawgCache();
        var d = new DictClass(f.Unicharset, f.Params.MemberParams, "tiny");
        d.SetupForLoad(cache);
        d.LoadLSTM("tiny", f.Manager);
        Assert.True(d.FinishLoad());
        Assert.Equal(3, d.NumDawgs());
        d.End();
        Assert.Equal(0, d.NumDawgs());
        d.End();
        d.Dispose();
        // The cache still holds the dawgs for the next load (they were released, not deleted).
        d.SetupForLoad(cache);
        d.LoadLSTM("tiny", f.Manager);
        Assert.True(d.FinishLoad());
        d.SetupForLoad(cache); // ends the loaded dictionary first
        Assert.Equal(0, d.NumDawgs());
    }

    // dict.cpp: IsSpaceDelimitedLang is false when the unicharset has Han, Katakana or Thai.
    [Fact]
    public void SpaceDelimitedLanguages()
    {
        var f = Make();
        Assert.True(f.Dict.IsSpaceDelimitedLang());
        var u = new UNICHARSET();
        u.unichar_insert("a");
        u.unichar_insert(new byte[] { 0xE6, 0xBC, 0xA2 });
        u.set_script(u.unichar_to_id("a"), "Latin");
        u.set_script(u.size() - 1, "Han");
        u.post_load_setup();
        var d = new DictClass(u, new LstmParams().MemberParams, "han");
        Assert.False(d.IsSpaceDelimitedLang());
    }

    // stopper.cpp: ReplaceAmbig puts the ngram into the matrix and the word.
    [Fact]
    public void ReplaceAmbigReplacesTheNgram()
    {
        var f = Make();
        var d = f.Dict;
        int a = f.Id("a");
        int b = f.Id("b");
        int c = f.Id("c");
        int m = f.Id("m");
        // Word "abc" with 1, 2 and 1 blobs.
        var word = new WERD_CHOICE(f.Unicharset);
        word.append_unichar_id(a, 1, 1.0f, -1.0f);
        word.append_unichar_id(b, 2, 2.0f, -2.0f);
        word.append_unichar_id(c, 1, 3.0f, -3.0f);
        var ratings = new MATRIX(4, 2);
        void Put(int col, int row, int id, float rating, float certainty)
        {
            var list = new BLOB_CHOICE_LIST();
            new BLOB_CHOICE_IT(list).AddToEnd(new BLOB_CHOICE(id, rating, certainty, -1, 0, 1, 0, BlobChoiceClassifier.BCC_STATIC_CLASSIFIER));
            ratings[col, row] = list;
        }
        Put(0, 0, a, 1.0f, -1.0f);
        Put(1, 2, b, 2.0f, -2.0f);
        Put(3, 3, c, 3.0f, -3.0f);
        // "bc" -> "m": the cells (1,2) and (3,3) are merged into (1,3), which is out of the band of 2... the
        // matrix grows.
        d.ReplaceAmbig(1, 2, m, word, ratings);
        Assert.Equal(2u, word.length());
        Assert.Equal(a, word.unichar_id(0));
        Assert.Equal(m, word.unichar_id(1));
        Assert.Equal(3u, word.state(1));
        Assert.True(ratings.bandwidth() >= 3);
        var cell = ratings[1, 3]!;
        var choice = Ratngs.FindMatchingChoice(m, cell)!;
        Assert.Equal(5.0f, choice.rating());
        Assert.Equal(-2.5f, choice.certainty());
        Assert.Equal(BlobChoiceClassifier.BCC_AMBIG, choice.classifier());
        Assert.Equal(1, choice.matrix_cell().col);
        Assert.Equal(3, choice.matrix_cell().row);
        // The same ambiguity again finds the choice and keeps the better values.
        d.ReplaceAmbig(1, 1, m, word, ratings);
        Assert.Equal(m, word.unichar_id(1));
    }
}
