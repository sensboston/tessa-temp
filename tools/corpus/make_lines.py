#!/usr/bin/env python3
"""Extract textline crops using the pinned native oracle and corpus."""
import argparse
import csv
import hashlib
import io
import os
import subprocess
from pathlib import Path

from PIL import Image

# Explicit language assignments: the source corpus has no Russian or Chinese pages.
LANGUAGES = {
    "blocks/arabic.tif": "ara",
    "blocks/devatest.png": "hin",
    "blocks/raaj.tif": "hin",
    "pages/eurotext.tif": "deu",
}


def make_lines(corpus, tesseract, output, manifest):
    output.mkdir(parents=True, exist_ok=True)
    models = corpus / "models" / "tessdata_fast"
    rows = []
    # Use the committed source manifest, not a filesystem glob: extra files must
    # not change the dataset. Sorting makes the order independent of manifest order.
    source_manifest = Path(__file__).resolve().parents[2] / "corpus/manifest.tsv"
    with source_manifest.open(newline="", encoding="utf-8") as f:
        sources = sorted(row["path"] for row in csv.DictReader(f, delimiter="\t")
                         if row["set"] in ("blocks", "pages")
                         and row["path"] != "pages/phototestrot.tif")
    for source in sources:
        lang = LANGUAGES.get(source, "eng")
        psm = 3 if source.startswith("pages/") else 6
        command = [str(tesseract), str(corpus / source), "stdout", "--tessdata-dir",
                   str(models), "-l", lang, "--oem", "1", "--psm", str(psm),
                   "-c", "tessedit_create_tsv=1"]
        env = os.environ.copy()
        env["OMP_THREAD_LIMIT"] = "1"
        env.pop("TESS_DUMP_DIR", None)
        env.pop("DOTPRODUCT", None)
        result = subprocess.run(command, check=True, stdout=subprocess.PIPE, env=env)
        tsv = csv.DictReader(io.StringIO(result.stdout.decode("utf-8")), delimiter="\t")
        boxes = []
        for row in tsv:
            if row["level"] == "4":
                x, y, w, h = (int(row[k]) for k in ("left", "top", "width", "height"))
                if w > 0 and h > 0:
                    boxes.append((y, x, w, h))
        boxes.sort()
        with Image.open(corpus / source) as image:
            # A fresh grayscale image avoids carrying source metadata into PNG.
            gray = image.convert("L")
            for index, (y, x, w, h) in enumerate(boxes, 1):
                left, top = max(0, x - 5), max(0, y - 5)
                right, bottom = min(gray.width, x + w + 5), min(gray.height, y + h + 5)
                if right <= left or bottom <= top:
                    raise ValueError(f"invalid textline box in {source}: {(x, y, w, h)}")
                name = f"{source.replace('/', '_')}.{index:04d}.png"
                path = output / name
                gray.crop((left, top, right, bottom)).save(path, format="PNG", compress_level=9)
                digest = hashlib.sha256(path.read_bytes()).hexdigest()
                rows.append((name, source, lang, psm, left, top, right - left, bottom - top, digest))
    expected = {row[0] for row in rows}
    extra = sorted(path.name for path in output.glob("*.png") if path.name not in expected)
    if extra:
        raise ValueError(f"unexpected PNG files in output directory: {extra}; use an empty directory")
    manifest.parent.mkdir(parents=True, exist_ok=True)
    with manifest.open("w", newline="", encoding="utf-8") as f:
        writer = csv.writer(f, delimiter="\t", lineterminator="\n")
        writer.writerow(("path", "source", "language", "psm", "left", "top", "width", "height", "sha256"))
        writer.writerows(rows)
    return len(rows)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--corpus", type=Path, required=True)
    parser.add_argument("--tesseract", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--manifest", type=Path, required=True)
    args = parser.parse_args()
    print(f"Generated {make_lines(args.corpus, args.tesseract, args.output, args.manifest)} lines")


if __name__ == "__main__":
    main()
