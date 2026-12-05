// Subset of Tesseract 5.5.5 src/ccstruct/ratngs.h and src/ccstruct/ratngs.cpp that dawg.cpp
// and trie.cpp call, so that the dictionaries can be ported before the ratings types (M2.4).
//
// Ported: PermuterType; WERD_CHOICE with the unichar id vector and the constructors, accessors
// and methods used by Dawg and Trie (length, empty, unichar_id, set_unichar_id,
// append_unichar_id, contains_unichar_id, has_rtl_unichar_id, reverse_and_mirror_unichar_ids,
// string_and_lengths, debug_string, print).
// Not ported (M2.4 ports the whole of ratngs.h): rating, certainty, state, script positions,
// permuter and x-heights of a word, blob choices and the ratings matrix. Dawg and Trie only
// pass 0.0 as rating and certainty and never read them back. When M2.4 lands this file is
// replaced by the full WERD_CHOICE.

using System;
using System.Collections.Generic;
using System.Text;
using Tesseract.CCUtil;

namespace Tesseract.Dict;

/// <summary>Permuter codes used in WERD_CHOICEs, from ccstruct/ratngs.h.</summary>
internal enum PermuterType
{
    NO_PERM = 0,
    PUNC_PERM = 1,
    TOP_CHOICE_PERM = 2,
    LOWER_CASE_PERM = 3,
    UPPER_CASE_PERM = 4,
    NGRAM_PERM = 5,
    NUMBER_PERM = 6,
    USER_PATTERN_PERM = 7,
    SYSTEM_DAWG_PERM = 8,
    DOC_DAWG_PERM = 9,
    USER_DAWG_PERM = 10,
    FREQ_DAWG_PERM = 11,
    COMPOUND_PERM = 12,
    NUM_PERMUTER_TYPES = 13
}

/// <summary>A word as a vector of unichar ids, the part of WERD_CHOICE that dictionaries use.</summary>
internal sealed class WERD_CHOICE
{
    private readonly UNICHARSET unicharset_;
    private readonly List<int> unichar_ids_;

    // ratngs.h: WERD_CHOICE(const UNICHARSET *unicharset).
    internal WERD_CHOICE(UNICHARSET unicharset)
    {
        unicharset_ = unicharset;
        unichar_ids_ = new List<int>(8);
    }

    // ratngs.h: WERD_CHOICE(const UNICHARSET *unicharset, int reserved).
    internal WERD_CHOICE(UNICHARSET unicharset, int reserved)
    {
        unicharset_ = unicharset;
        unichar_ids_ = new List<int>(reserved);
    }

    // ratngs.cpp: WERD_CHOICE::WERD_CHOICE(const char *src_string, const UNICHARSET &unicharset).
    // src_string is a UTF-8 string that ends at the first NUL byte, like a C string.
    internal WERD_CHOICE(ReadOnlySpan<byte> src_string, UNICHARSET unicharset)
    {
        unicharset_ = unicharset;
        unichar_ids_ = new List<int>(8);
        var encoding = new List<int>();
        var lengths = new List<byte>();
        var cleaned = UNICHARSET.CleanupString(src_string);
        if (unicharset.encode_string(cleaned, true, encoding, lengths, out _))
        {
            // lengths.push_back('\0'); std::string src_lengths = &lengths[0];
            init(cleaned, lengths);
        }
        else
        {
            // There must have been an invalid unichar in the string.
            make_bad();
        }
    }

    // Managed convenience for the constructor above.
    internal WERD_CHOICE(string src_string, UNICHARSET unicharset)
        : this(Encoding.UTF8.GetBytes(src_string), unicharset)
    {
    }

    // ratngs.h: WERD_CHOICE(const WERD_CHOICE &word).
    internal WERD_CHOICE(WERD_CHOICE word)
    {
        unicharset_ = word.unicharset_;
        unichar_ids_ = new List<int>(word.unichar_ids_);
    }

    // ratngs.cpp: WERD_CHOICE::init(const char *src_string, const char *src_lengths, ...).
    // The lengths are those of encode_string; each one is at least 1, so the C string
    // src_lengths of upstream has exactly src_lengths.Count characters.
    private void init(byte[] src_string, List<byte> src_lengths)
    {
        if (src_string.Length == 0)
        {
            return;
        }
        var length = src_lengths.Count;
        var offset = 0;
        for (var i = 0; i < length; ++i)
        {
            int unichar_length = src_lengths[i];
            unichar_ids_.Add(unicharset_.unichar_to_id(src_string.AsSpan(offset), unichar_length));
            offset += unichar_length;
        }
    }

    // ratngs.h: WERD_CHOICE::make_bad (the rating and certainty it sets are not kept here).
    private void make_bad()
    {
        unichar_ids_.Clear();
    }

    // ratngs.h: WERD_CHOICE::unicharset.
    internal UNICHARSET unicharset()
    {
        return unicharset_;
    }

    // ratngs.h: WERD_CHOICE::empty.
    internal bool empty()
    {
        return unichar_ids_.Count == 0;
    }

    // ratngs.h: WERD_CHOICE::length.
    internal uint length()
    {
        return (uint)unichar_ids_.Count;
    }

    // ratngs.h: WERD_CHOICE::unichar_id.
    internal int unichar_id(uint index)
    {
        return unichar_ids_[(int)index];
    }

    // ratngs.h: WERD_CHOICE::unichar_ids.
    internal IReadOnlyList<int> unichar_ids()
    {
        return unichar_ids_;
    }

    // ratngs.h: WERD_CHOICE::set_unichar_id(UNICHAR_ID, unsigned).
    internal void set_unichar_id(int unichar_id, uint index)
    {
        unichar_ids_[(int)index] = unichar_id;
    }

    // ratngs.cpp: WERD_CHOICE::append_unichar_id. blob_count, rating and certainty are not
    // kept in this subset.
    internal void append_unichar_id(int unichar_id, int blob_count, float rating, float certainty)
    {
        unichar_ids_.Add(unichar_id);
    }

    // ratngs.cpp: WERD_CHOICE::contains_unichar_id.
    internal bool contains_unichar_id(int unichar_id)
    {
        for (var i = 0; i < unichar_ids_.Count; ++i)
        {
            if (unichar_ids_[i] == unichar_id)
            {
                return true;
            }
        }
        return false;
    }

    // ratngs.cpp: WERD_CHOICE::reverse_and_mirror_unichar_ids.
    internal void reverse_and_mirror_unichar_ids()
    {
        var length_ = unichar_ids_.Count;
        for (var i = 0; i < length_ / 2; ++i)
        {
            var tmp_id = unichar_ids_[i];
            unichar_ids_[i] = unicharset_.get_mirror(unichar_ids_[length_ - 1 - i]);
            unichar_ids_[length_ - 1 - i] = unicharset_.get_mirror(tmp_id);
        }
        if (length_ % 2 != 0)
        {
            unichar_ids_[length_ / 2] = unicharset_.get_mirror(unichar_ids_[length_ / 2]);
        }
    }

    // ratngs.cpp: WERD_CHOICE::has_rtl_unichar_id.
    internal bool has_rtl_unichar_id()
    {
        for (var i = 0; i < unichar_ids_.Count; ++i)
        {
            var dir = unicharset_.get_direction(unichar_ids_[i]);
            if (dir == UNICHARSET.Direction.U_RIGHT_TO_LEFT || dir == UNICHARSET.Direction.U_RIGHT_TO_LEFT_ARABIC)
            {
                return true;
            }
        }
        return false;
    }

    // ratngs.cpp: WERD_CHOICE::string_and_lengths. Returns the UTF-8 bytes of the word; the
    // lengths of the unichars (one byte each upstream) are returned when requested.
    internal byte[] string_and_lengths(List<byte>? word_lengths_str)
    {
        var word_str = new List<byte>();
        word_lengths_str?.Clear();
        for (var i = 0; i < unichar_ids_.Count; ++i)
        {
            var ch = unicharset_.id_to_unichar_ext(unichar_ids_[i]);
            word_str.AddRange(ch);
            word_lengths_str?.Add((byte)ch.Length);
        }
        return word_str.ToArray();
    }

    // ratngs.h: WERD_CHOICE::debug_string.
    internal string debug_string()
    {
        var word_str = new StringBuilder();
        for (var i = 0; i < unichar_ids_.Count; ++i)
        {
            word_str.Append(Encoding.UTF8.GetString(unicharset_.debug_str(unichar_ids_[i])));
            word_str.Append(' ');
        }
        return word_str.ToString();
    }

    // ratngs.cpp: WERD_CHOICE::print. Upstream also prints rating, certainty and the
    // per-blob state, which this subset does not keep; only the unichar line is printed.
    internal void print(string msg)
    {
        var text = new StringBuilder();
        text.Append(msg).Append(" : ");
        for (var i = 0; i < unichar_ids_.Count; ++i)
        {
            text.Append(Encoding.UTF8.GetString(unicharset_.id_to_unichar(unichar_ids_[i])));
        }
        text.Append('\n');
        TessLog.TPrintf(text.ToString());
    }
}
