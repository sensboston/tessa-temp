// Port of BuildRecoderDump from oracle/patches/0001-tess-dump.patch, documented in docs/DUMPS.md 3.3.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

/// <summary>The recoder tessdump text format from docs/DUMPS.md 3.3.</summary>
internal static class UnicharCompressDump
{
    /// <summary>BuildRecoderDump from oracle/patches/0001-tess-dump.patch.</summary>
    internal static byte[] Build(UNICHARSET unicharset, UnicharCompress recoder)
    {
        var output = new StringBuilder();
        output.Append("tessdump 1 recoder\n");
        output.Append("builder\t").Append(UpstreamInfo.Version).Append('\n');
        output.Append("code_range\t").Append(recoder.code_range().ToString(CultureInfo.InvariantCulture)).Append('\n');
        output.Append("unicharset_size\t").Append(unicharset.size().ToString(CultureInfo.InvariantCulture)).Append('\n');
        output.Append("columns\tid\tlength\tcode\tdecoded\tdecoded_unichar\n");

        var prefixes = new SortedSet<RecodedCharID>(CodeComparer.Instance);
        for (var id = 0; id < unicharset.size(); id++)
        {
            var code = new RecodedCharID();
            recoder.EncodeUnichar((uint)id, code);
            var decoded = recoder.DecodeUnichar(code);
            var decodedUnichar = decoded >= 0 && decoded < unicharset.size()
                ? EscapeField(unicharset.id_to_unichar(decoded))
                : "-";
            output.Append(id.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(code.length().ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(CodeField(code)).Append('\t')
                .Append(decoded.ToString(CultureInfo.InvariantCulture)).Append('\t')
                .Append(decodedUnichar).Append('\n');
            for (uint length = 1; length < code.length(); length++)
            {
                var prefix = Clone(code);
                prefix.Truncate(length);
                prefixes.Add(prefix);
            }
        }

        output.Append("columns\tprefix\tis_valid_first\tnext_codes\tfinal_codes\n");
        foreach (var prefix in prefixes)
        {
            output.Append("node\t").Append(CodeField(prefix)).Append('\t')
                .Append(recoder.IsValidFirstCode(prefix[0]) ? '1' : '0').Append('\t')
                .Append(CodeListField(recoder.GetNextCodes(prefix))).Append('\t')
                .Append(CodeListField(recoder.GetFinalCodes(prefix))).Append('\n');
        }

        return Encoding.UTF8.GetBytes(output.ToString());
    }

    /// <summary>Escaping from oracle/patches/0001-tess-dump.patch: EscapeField.</summary>
    private static string EscapeField(byte[] data)
    {
        var output = new StringBuilder(data.Length);
        foreach (var value in Encoding.UTF8.GetString(data))
        {
            switch (value)
            {
                case '\\':
                    output.Append("\\\\");
                    break;
                case '\t':
                    output.Append("\\t");
                    break;
                case '\n':
                    output.Append("\\n");
                    break;
                case '\r':
                    output.Append("\\r");
                    break;
                default:
                    if (value < 0x20 || value == 0x7f)
                    {
                        output.Append("\\x").Append(((int)value).ToString("x2", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        output.Append(value);
                    }
                    break;
            }
        }

        return output.ToString();
    }

    /// <summary>CodeField from oracle/patches/0001-tess-dump.patch.</summary>
    private static string CodeField(RecodedCharID code)
    {
        if (code.length() == 0)
        {
            return "-";
        }

        var output = code[0].ToString(CultureInfo.InvariantCulture);
        for (uint index = 1; index < code.length(); index++)
        {
            output += "," + code[index].ToString(CultureInfo.InvariantCulture);
        }

        return output;
    }

    /// <summary>CodeListField from oracle/patches/0001-tess-dump.patch.</summary>
    private static string CodeListField(IReadOnlyList<int>? codes)
    {
        return codes == null || codes.Count == 0
            ? "-"
            : string.Join(",", codes);
    }

    /// <summary>Copy a RecodedCharID for SortedSet prefix keys.</summary>
    private static RecodedCharID Clone(RecodedCharID source)
    {
        var copy = new RecodedCharID();
        for (uint index = 0; index < source.length(); index++)
        {
            copy.Set(index, source[index]);
        }
        return copy;
    }

    /// <summary>CodeLess from oracle/patches/0001-tess-dump.patch.</summary>
    private sealed class CodeComparer : IComparer<RecodedCharID>
    {
        internal static readonly CodeComparer Instance = new();

        /// <summary>operator() from oracle/patches/0001-tess-dump.patch: CodeLess.</summary>
        public int Compare(RecodedCharID? left, RecodedCharID? right)
        {
            if (ReferenceEquals(left, right))
            {
                return 0;
            }
            if (left == null)
            {
                return -1;
            }
            if (right == null)
            {
                return 1;
            }
            if (left.length() != right.length())
            {
                return left.length().CompareTo(right.length());
            }
            for (uint index = 0; index < left.length(); index++)
            {
                var order = left[index].CompareTo(right[index]);
                if (order != 0)
                {
                    return order;
                }
            }
            return 0;
        }
    }
}
