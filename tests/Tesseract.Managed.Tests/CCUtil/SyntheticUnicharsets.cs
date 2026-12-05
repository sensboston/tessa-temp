// Synthetic unicharsets for the encode_string and property-transfer
// differential tests. The native mirror is in
// tests/native/unicharset/harness.cpp (PrintSyntheticEncode,
// PrintSyntheticSetProps, PrintSyntheticAppend); keep the insert order
// and the set_other_case/set_mirror calls in sync.
using System;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

internal static class SyntheticUnicharsets
{
    // U+FB01 fi ligature as raw UTF-8 bytes.
    internal static readonly byte[] FiLigature = { 0xEF, 0xAC, 0x81 };

    // A with diaeresis, capital and small, as raw UTF-8 bytes.
    internal static readonly byte[] CapitalADiaeresis = { 0xC3, 0x84 };
    internal static readonly byte[] SmallADiaeresis = { 0xC3, 0xA4 };

    private static void Insert(UNICHARSET unicharset, params string[] reprs)
    {
        foreach (var repr in reprs)
        {
            unicharset.unichar_insert_backwards_compatible(repr);
        }
    }

    private static void InsertBytes(UNICHARSET unicharset, params byte[][] reprs)
    {
        foreach (var repr in reprs)
        {
            unicharset.unichar_insert_backwards_compatible(repr.AsSpan());
        }
    }

    // "ab" and "bc" next to their letters: "abc" segments three ways.
    public static UNICHARSET BuildAmb1()
    {
        var unicharset = new UNICHARSET();
        Insert(unicharset, "a", "b", "c", "ab", "bc");
        return unicharset;
    }

    // Ligature-like entries over f and i.
    public static UNICHARSET BuildFfi1()
    {
        var unicharset = new UNICHARSET();
        Insert(unicharset, "f", "i", "fi", "ff", "ffi");
        return unicharset;
    }

    // The same entries inserted in reverse order (different ids).
    public static UNICHARSET BuildFfi2()
    {
        var unicharset = new UNICHARSET();
        Insert(unicharset, "ffi", "ff", "fi", "i", "f");
        return unicharset;
    }

    // The U+FB01 ligature as its own entry next to the ASCII "fi".
    public static UNICHARSET BuildLig()
    {
        var unicharset = new UNICHARSET();
        Insert(unicharset, "a", "f", "i");
        InsertBytes(unicharset, FiLigature);
        Insert(unicharset, "fi", "e", "n");
        return unicharset;
    }

    // An ngram entry over its own letters, flagged like training
    // ngrams.
    public static UNICHARSET BuildNgram()
    {
        var unicharset = new UNICHARSET();
        Insert(unicharset, "t", "h", "e", "a", "he", "the");
        unicharset.set_isngram(unicharset.unichar_to_id("the"), true);
        return unicharset;
    }

    // Cyrillic а, б, в and the pairs аб and бв, as UTF-8 bytes.
    public static UNICHARSET BuildMulti()
    {
        var unicharset = new UNICHARSET();
        InsertBytes(
            unicharset,
            new byte[] { 0xD0, 0xB0 },
            new byte[] { 0xD0, 0xB1 },
            new byte[] { 0xD0, 0xB2 },
            new byte[] { 0xD0, 0xB0, 0xD0, 0xB1 },
            new byte[] { 0xD0, 0xB1, 0xD0, 0xB2 });
        return unicharset;
    }

    // Source for the SetPropertiesFromOther transfer: case pairs for
    // a, b and z, and a mirror pair for the parentheses.
    public static UNICHARSET BuildSetPropsSource()
    {
        var src = new UNICHARSET();
        Insert(src, "a", "A", "b", "B", "z", "Z", "(", ")");
        src.set_other_case(src.unichar_to_id("a"), src.unichar_to_id("A"));
        src.set_other_case(src.unichar_to_id("A"), src.unichar_to_id("a"));
        src.set_other_case(src.unichar_to_id("b"), src.unichar_to_id("B"));
        src.set_other_case(src.unichar_to_id("B"), src.unichar_to_id("b"));
        src.set_other_case(src.unichar_to_id("z"), src.unichar_to_id("Z"));
        src.set_other_case(src.unichar_to_id("Z"), src.unichar_to_id("z"));
        src.set_mirror(src.unichar_to_id("("), src.unichar_to_id(")"));
        src.set_mirror(src.unichar_to_id(")"), src.unichar_to_id("("));
        return src;
    }

    // Target with only a/A, b and '(': the other case of b and the
    // mirror of '(' are absent, so the transfer must fall back to the
    // character itself.
    public static UNICHARSET BuildSetPropsTarget()
    {
        var target = new UNICHARSET();
        Insert(target, "a", "A", "b", "(");
        return target;
    }

    // Base for the AppendOtherUnicharset transfer. Plain inserts with
    // "fi" first, so the old-style flag stays clear.
    public static UNICHARSET BuildAppendBase()
    {
        var unicharset = new UNICHARSET();
        unicharset.unichar_insert("fi");
        unicharset.unichar_insert("f");
        unicharset.unichar_insert("i");
        unicharset.unichar_insert("a");
        return unicharset;
    }

    // Source for the append transfer: the U+FB01 ligature, Ä and ä
    // (Ä points at the ligature for other_case and mirror), and an
    // unclean q + tatweel entry that flips the base to old-style when
    // appended.
    public static UNICHARSET BuildAppendSrc()
    {
        var src = new UNICHARSET();
        InsertBytes(
            src,
            FiLigature,
            CapitalADiaeresis,
            SmallADiaeresis,
            new byte[] { (byte)'q', 0xD9, 0x80 });
        src.set_other_case(
            src.unichar_to_id(CapitalADiaeresis.AsSpan()),
            src.unichar_to_id(FiLigature.AsSpan()));
        src.set_mirror(
            src.unichar_to_id(CapitalADiaeresis.AsSpan()),
            src.unichar_to_id(FiLigature.AsSpan()));
        return src;
    }
}
