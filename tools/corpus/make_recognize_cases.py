#!/usr/bin/env python3
"""Select line images and make edge-case images for the M1.8 recognition reference.

The lines are cropped from the corpus pages with the boxes of corpus/lines.tsv, the same
crop as tools/corpus/make_lines.py makes (grayscale, the box of the native textline).
The output directory gets images/*.png and cases.tsv (id, quality, lang, image), read by the
native harness tests/native/recognize/harness.cpp and by the managed test
RecognizeReferenceTests. The selection is deterministic.
"""
import argparse
import csv
from pathlib import Path

import numpy as np
from PIL import Image, ImageOps

MODELS = (("fast", "eng"), ("fast", "deu"), ("fast", "ara"), ("fast", "hin"),
          ("best", "eng"), ("best", "deu"), ("best", "ara"), ("best", "hin"))
# Lines per model: half in the language of the model, half out of it.
LINES_PER_MODEL = {"fast": 24, "best": 6}
# Edge-case images are run with these models only.
EDGE_MODELS = (("fast", "eng"), ("fast", "ara"), ("fast", "hin"), ("best", "eng"))


def spread(rows, count):
    """Deterministic, evenly spread choice of count rows (all of them when fewer)."""
    if count <= 0 or not rows:
        return []
    if len(rows) <= count:
        return list(rows)
    step = len(rows) / count
    return [rows[int(i * step)] for i in range(count)]


def crop_lines(corpus, rows, output):
    cache = {}
    for row in rows:
        source = row["source"]
        if source not in cache:
            with Image.open(corpus / source) as image:
                cache[source] = image.convert("L")
        left, top = int(row["left"]), int(row["top"])
        width, height = int(row["width"]), int(row["height"])
        crop = cache[source].crop((left, top, left + width, top + height))
        crop.save(output / row["path"], format="PNG", compress_level=9)


def edge_images(base, output):
    """Edge-case images made from one real line (an English one)."""
    gray = base.convert("L")
    rng = np.random.RandomState(20261205)
    images = {}
    images["edge_inverted"] = ImageOps.invert(gray)
    red = gray.point(lambda v: min(255, int(v * 1.0)))
    green = gray.point(lambda v: int(v * 0.85))
    blue = gray.point(lambda v: min(255, int(v * 0.9) + 20))
    images["edge_rgb"] = Image.merge("RGB", (red, green, blue))
    images["edge_1bit"] = gray.point(lambda v: 255 if v >= 128 else 0).convert("1")
    images["edge_1bit_inverted"] = ImageOps.invert(gray).point(lambda v: 255 if v >= 128 else 0).convert("1")
    # Very small and narrow lines, narrower than the minimum width of the network.
    for width, height in ((1, 40), (2, 36), (3, 12), (6, 30), (40, 1), (30, 2), (2, 2), (1, 1)):
        values = rng.randint(0, 256, size=(height, width)).astype(np.uint8)
        images["edge_%dx%d" % (width, height)] = Image.fromarray(values, "L")
    # A few pixels of text-like data: dark columns on white, one pixel wide.
    stripes = np.full((20, 12), 255, dtype=np.uint8)
    stripes[:, ::3] = 0
    images["edge_stripes_12x20"] = Image.fromarray(stripes, "L")
    # Flat images: no minima and no maxima in the middle row (ComputeBlackWhite defaults).
    images["edge_white"] = Image.new("L", (120, 40), 255)
    images["edge_black"] = Image.new("L", (120, 40), 0)
    images["edge_grey"] = Image.new("L", (100, 30), 128)
    # A ramp: every pixel differs from its neighbours, one long monotone run.
    ramp = np.tile(np.linspace(0, 255, 90).astype(np.uint8), (30, 1))
    images["edge_ramp"] = Image.fromarray(ramp, "L")
    # A wide line, to cross several time steps of the network.
    wide = np.tile(np.asarray(gray, dtype=np.uint8), (1, 3))
    images["edge_wide"] = Image.fromarray(wide, "L")
    names = []
    for name, image in images.items():
        image.save(output / (name + ".png"), format="PNG", compress_level=9)
        names.append(name + ".png")
    return names


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--corpus", type=Path, required=True)
    parser.add_argument("--lines-tsv", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    images = args.output / "images"
    images.mkdir(parents=True, exist_ok=True)
    with args.lines_tsv.open(newline="", encoding="utf-8") as f:
        rows = [dict(r, path=r["path"]) for r in csv.DictReader(f, delimiter="\t")]
    rows.sort(key=lambda r: r["path"])
    cases = []
    used = {}
    for quality, lang in MODELS:
        count = LINES_PER_MODEL[quality]
        own = [r for r in rows if r["language"] == lang]
        other = [r for r in rows if r["language"] != lang]
        chosen = spread(own, count // 2)
        chosen += spread(other, count - len(chosen))
        for row in chosen:
            used[row["path"]] = row
            cases.append((quality, lang, row["path"]))
    crop_lines(args.corpus, used.values(), images)
    base_path = images / "blocks_HelloGoogle.tif.0001.png"
    if not base_path.exists():
        crop_lines(args.corpus, [r for r in rows if r["path"] == "blocks_HelloGoogle.tif.0001.png"], images)
    with Image.open(base_path) as base:
        edge = edge_images(base.copy(), images)
    for quality, lang in EDGE_MODELS:
        for name in edge:
            cases.append((quality, lang, name))
    with (args.output / "cases.tsv").open("w", newline="", encoding="utf-8") as f:
        writer = csv.writer(f, delimiter="\t", lineterminator="\n")
        writer.writerow(("id", "quality", "lang", "image"))
        for index, (quality, lang, name) in enumerate(cases, 1):
            writer.writerow(("c%04d" % index, quality, lang, name))
    print("cases: %d, images: %d" % (len(cases), len(list(images.glob("*.png")))))


if __name__ == "__main__":
    main()
