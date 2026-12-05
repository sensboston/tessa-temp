// Managed copy of the native unicharset dump builder:
// BuildUnicharsetDump, BuildScriptTable, EscapeField and FloatField from
// oracle/patches/0001-tess-dump.patch (docs/DUMPS.md section 3.2). The
// output is built as bytes so the comparison with the native dump is
// byte for byte.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Tesseract.CCUtil;

namespace Tesseract.Tests.CCUtil;

internal static class UnicharsetDump
{
    // BuildUnicharsetDump from tessdump.cpp.
    public static byte[] Build(UNICHARSET unicharset)
    {
        var output = new List<byte>();
        AppendAscii(output, "tessdump 1 unicharset\n");
        AppendAscii(output, "builder\t" + UpstreamInfo.Version + "\n");
        AppendAscii(output, "size\t" + unicharset.size().ToString(CultureInfo.InvariantCulture) + "\n");
        AppendScriptTable(output, unicharset);
        AppendAscii(output, "script_has_upper_lower\t" + Flag(unicharset.script_has_upper_lower()) + "\n");
        AppendAscii(output, "script_has_xheight\t" + Flag(unicharset.script_has_xheight()) + "\n");
        AppendAscii(output, "top_bottom_useful\t" + Flag(unicharset.top_bottom_useful()) + "\n");
        AppendAscii(output, "has_special_codes\t" + Flag(unicharset.has_special_codes()) + "\n");
        AppendAscii(output, "any_repeated_unicodes\t" + Flag(unicharset.AnyRepeatedUnicodes()) + "\n");
        AppendAscii(output, "major_right_to_left\t" + Flag(unicharset.major_right_to_left()) + "\n");
        AppendAscii(output, "columns\tid\tunichar\tnormed\tnormed_ids\tproperties\tisalpha\tislower\tisupper\tisdigit\tispunctuation\tisngram\tenabled\tisprivate\tchartype\tscript_id\tscript\tother_case\tmirror\tdirection\tmin_bottom\tmax_bottom\tmin_top\tmax_top\twidth\twidth_sd\tbearing\tbearing_sd\tadvance\tadvance_sd\tfragment\n");
        for (var id = 0; id < unicharset.size(); id++)
        {
            var mask = unicharset.get_properties(id);
            var scriptId = unicharset.get_script(id);
            unicharset.get_top_bottom(id, out var minBottom, out var maxBottom, out var minTop, out var maxTop);
            unicharset.get_width_stats(id, out var width, out var widthSd);
            unicharset.get_bearing_stats(id, out var bearing, out var bearingSd);
            unicharset.get_advance_stats(id, out var advance, out var advanceSd);
            var normedIds = new List<string>();
            foreach (var normedId in unicharset.normed_ids(id))
            {
                normedIds.Add(normedId.ToString(CultureInfo.InvariantCulture));
            }
            AppendAscii(output, id.ToString(CultureInfo.InvariantCulture));
            output.Add((byte)'\t');
            AppendEscaped(output, unicharset.id_to_unichar(id).AsSpan());
            output.Add((byte)'\t');
            AppendEscaped(output, unicharset.get_normed_unichar(id).AsSpan());
            output.Add((byte)'\t');
            AppendAscii(output, normedIds.Count == 0 ? "-" : string.Join(",", normedIds));
            AppendAscii(output, "\t" + mask.ToString(CultureInfo.InvariantCulture));
            AppendAscii(output, "\t" + Flag(unicharset.get_isalpha(id)));
            AppendAscii(output, "\t" + Flag(unicharset.get_islower(id)));
            AppendAscii(output, "\t" + Flag(unicharset.get_isupper(id)));
            AppendAscii(output, "\t" + Flag(unicharset.get_isdigit(id)));
            AppendAscii(output, "\t" + Flag(unicharset.get_ispunctuation(id)));
            AppendAscii(output, "\t" + Flag(unicharset.get_isngram(id)));
            AppendAscii(output, "\t" + Flag(unicharset.get_enabled(id)));
            AppendAscii(output, "\t" + Flag(unicharset.get_isprivate(id)));
            var chartype = unicharset.get_chartype(id);
            AppendAscii(output, chartype == 0 ? "\t-" : "\t" + ((char)chartype).ToString());
            AppendAscii(output, "\t" + scriptId.ToString(CultureInfo.InvariantCulture));
            output.Add((byte)'\t');
            AppendEscaped(output, Encoding.UTF8.GetBytes(unicharset.get_script_from_script_id(scriptId)).AsSpan());
            AppendAscii(output, "\t" + unicharset.get_other_case(id).ToString(CultureInfo.InvariantCulture));
            AppendAscii(output, "\t" + unicharset.get_mirror(id).ToString(CultureInfo.InvariantCulture));
            AppendAscii(output, "\t" + ((int)unicharset.get_direction(id)).ToString(CultureInfo.InvariantCulture));
            AppendAscii(output, "\t" + minBottom.ToString(CultureInfo.InvariantCulture));
            AppendAscii(output, "\t" + maxBottom.ToString(CultureInfo.InvariantCulture));
            AppendAscii(output, "\t" + minTop.ToString(CultureInfo.InvariantCulture));
            AppendAscii(output, "\t" + maxTop.ToString(CultureInfo.InvariantCulture));
            AppendAscii(output, "\t" + GlibcPrintf.FormatG9(width));
            AppendAscii(output, "\t" + GlibcPrintf.FormatG9(widthSd));
            AppendAscii(output, "\t" + GlibcPrintf.FormatG9(bearing));
            AppendAscii(output, "\t" + GlibcPrintf.FormatG9(bearingSd));
            AppendAscii(output, "\t" + GlibcPrintf.FormatG9(advance));
            AppendAscii(output, "\t" + GlibcPrintf.FormatG9(advanceSd));
            output.Add((byte)'\t');
            var fragment = unicharset.get_fragment(id);
            if (fragment == null)
            {
                AppendAscii(output, "-");
            }
            else
            {
                AppendEscaped(output, fragment.to_string().AsSpan());
            }
            output.Add((byte)'\n');
        }
        return output.ToArray();
    }

    // BuildScriptTable from tessdump.cpp.
    private static void AppendScriptTable(List<byte> output, UNICHARSET unicharset)
    {
        var size = unicharset.get_script_table_size();
        AppendAscii(output, "scripts\t" + size.ToString(CultureInfo.InvariantCulture) + "\n");
        for (var i = 0; i < size; i++)
        {
            AppendAscii(output, "script\t" + i.ToString(CultureInfo.InvariantCulture) + "\t");
            AppendEscaped(output, Encoding.UTF8.GetBytes(unicharset.get_script_from_script_id(i)).AsSpan());
            output.Add((byte)'\n');
        }
        AppendAscii(output, "sids");
        AppendAscii(output, "\tnull=" + unicharset.null_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\tcommon=" + unicharset.common_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\tlatin=" + unicharset.latin_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\tcyrillic=" + unicharset.cyrillic_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\tgreek=" + unicharset.greek_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\than=" + unicharset.han_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\thiragana=" + unicharset.hiragana_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\tkatakana=" + unicharset.katakana_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\tthai=" + unicharset.thai_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\thangul=" + unicharset.hangul_sid().ToString(CultureInfo.InvariantCulture));
        AppendAscii(output, "\tdefault=" + unicharset.default_sid().ToString(CultureInfo.InvariantCulture));
        output.Add((byte)'\n');
    }

    // EscapeField from tessdump.cpp.
    private static void AppendEscaped(List<byte> output, ReadOnlySpan<byte> data)
    {
        foreach (var c in data)
        {
            switch (c)
            {
                case (byte)'\\':
                    AppendAscii(output, "\\\\");
                    break;
                case (byte)'\t':
                    AppendAscii(output, "\\t");
                    break;
                case (byte)'\n':
                    AppendAscii(output, "\\n");
                    break;
                case (byte)'\r':
                    AppendAscii(output, "\\r");
                    break;
                default:
                    if (c < 0x20 || c == 0x7f)
                    {
                        AppendAscii(output, "\\x" + c.ToString("x2", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        output.Add(c);
                    }
                    break;
            }
        }
    }

    // Appends an ASCII string to the dump bytes.
    private static void AppendAscii(List<byte> output, string text)
    {
        output.AddRange(Encoding.ASCII.GetBytes(text));
    }

    // One or zero for a boolean flag column.
    private static string Flag(bool value)
    {
        return value ? "1" : "0";
    }
}
