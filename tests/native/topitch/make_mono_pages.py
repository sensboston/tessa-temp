#!/usr/bin/env python3
"""Render binary pages with lines of a monospaced font for the topitch reference.

Usage: make_mono_pages.py OUT_DIR [FONT_PATH]

Writes OUT_DIR/mono__<name>.pnm (P4, black text on white, 1 bit per pixel). The fixed pitch
branches of compute_fixed_pitch need monospaced glyphs; the text is plain ASCII written for this
test. DejaVu Sans Mono is on the Ubuntu runners of CI.
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

DEFAULT_FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSansMono.ttf"

CODE = [
    "int main(int argc, char **argv) {",
    "    unsigned total = 0;",
    "    for (int i = 0; i < argc; ++i) {",
    "        total += strlen(argv[i]);",
    "    }",
    "    printf(\"%u arguments, %u bytes\\n\", argc, total);",
    "    return total > 1000 ? 1 : 0;",
    "}",
    "",
    "The quick brown fox jumps over the lazy dog.",
    "Pack my box with five dozen liquor jugs 0123456789",
    "MMMMMMMMMMMMMMMMMMMM iiiiiiiiiiiiiiiiiiii llllllllllllllllllll",
]

TABLE = [
    "ITEM        QTY    PRICE     TOTAL",
    "----------------------------------",
    "bolt          10     0.25      2.50",
    "washer       200     0.02      4.00",
    "gasket         3    12.75     38.25",
    "spring        45     0.80     36.00",
    "bearing        2   105.00    210.00",
    "----------------------------------",
    "TOTAL                        290.75",
]

TEXT = [
    "It was a bright cold day in April, and the clocks",
    "were striking thirteen. Winston Smith slipped",
    "quickly through the glass doors of the building,",
    "though not quickly enough to prevent a swirl of",
    "gritty dust from entering along with him.",
    "",
    "Short line.",
    "A line with        wide gaps        inside it.",
    "THIS LINE IS WRITTEN IN CAPITAL LETTERS ONLY.",
    "digits 3141592653589793238462643383279502884197",
]


def render(lines, size, font_path, path, margin=24):
    font = ImageFont.truetype(font_path, size)
    ascent, descent = font.getmetrics()
    line_height = ascent + descent + max(4, size // 4)
    width = max(int(font.getlength(line)) for line in lines) + 2 * margin
    height = line_height * len(lines) + 2 * margin
    image = Image.new("L", (width, height), 255)
    draw = ImageDraw.Draw(image)
    for index, line in enumerate(lines):
        draw.text((margin, margin + index * line_height), line, font=font, fill=0)
    binary = image.point(lambda v: 255 if v >= 128 else 0).convert("1")
    binary.save(path, format="PPM")


def main():
    out = Path(sys.argv[1])
    font_path = sys.argv[2] if len(sys.argv) > 2 else DEFAULT_FONT
    out.mkdir(parents=True, exist_ok=True)
    render(CODE, 14, font_path, out / "mono__code14.pnm")
    render(CODE, 22, font_path, out / "mono__code22.pnm")
    render(TABLE, 18, font_path, out / "mono__table18.pnm")
    render(TEXT, 12, font_path, out / "mono__text12.pnm")
    render(TEXT, 30, font_path, out / "mono__text30.pnm")


if __name__ == "__main__":
    main()
