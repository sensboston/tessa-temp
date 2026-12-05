// Port of Tesseract 5.5.5 src/ccstruct/fontinfo.h: struct FontInfo, the part that the result
// iterators read.
//
// Not ported: FontSpacingInfo, the spacing vector (init_spacing, add_spacing, get_spacing),
// operator==, Serialize / DeSerialize and the FontInfoTable. The LSTM build never makes a FontInfo
// (the font classifier is part of the legacy engine and font_style_pass of lstm_font_attributes
// is not ported), so WERD_RES::fontinfo stays null; the class exists so that
// LTRResultIterator::WordFontAttributes keeps the code path of upstream.

namespace Tesseract.CCStruct;

/// <summary>Properties of a font: boldness, italicness, fixed pitch, serif, fraktur (fontinfo.h: FontInfo).</summary>
internal sealed class FontInfo
{
    // fontinfo.h: FontInfo::name. A null name is a font without a name.
    internal string? name;

    // fontinfo.h: FontInfo::properties.
    internal uint properties;

    // fontinfo.h: FontInfo::universal_id. A field reserved for the initialization process.
    internal int universal_id;

    // fontinfo.h: FontInfo::FontInfo.
    internal FontInfo()
    {
        name = null;
        properties = 0;
        universal_id = 0;
    }

    // fontinfo.h: FontInfo::is_italic.
    internal bool is_italic()
    {
        return (properties & 1) != 0;
    }

    // fontinfo.h: FontInfo::is_bold.
    internal bool is_bold()
    {
        return (properties & 2) != 0;
    }

    // fontinfo.h: FontInfo::is_fixed_pitch.
    internal bool is_fixed_pitch()
    {
        return (properties & 4) != 0;
    }

    // fontinfo.h: FontInfo::is_serif.
    internal bool is_serif()
    {
        return (properties & 8) != 0;
    }

    // fontinfo.h: FontInfo::is_fraktur.
    internal bool is_fraktur()
    {
        return (properties & 16) != 0;
    }
}
