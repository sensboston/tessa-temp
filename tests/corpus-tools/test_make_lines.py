import csv
import importlib.util
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("make_lines", ROOT / "tools/corpus/make_lines.py")
lines = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lines)


class MakeLinesTests(unittest.TestCase):
    def test_crops_and_manifest_are_deterministic(self):
        with tempfile.TemporaryDirectory() as tmp:
            base = Path(tmp)
            corpus = base / "corpus"
            with (ROOT / "corpus/manifest.tsv").open(newline="") as f:
                sources = [row["path"] for row in csv.DictReader(f, delimiter="\t")
                           if row["set"] in ("pages", "blocks")
                           and row["path"] != "pages/phototestrot.tif"]
            for source in sources:
                path = corpus / source
                path.parent.mkdir(parents=True, exist_ok=True)
                Image.new("RGB", (30, 20), "white").save(path)

            class Result:
                stdout = (b"level\tleft\ttop\twidth\theight\n"
                          b"4\t10\t6\t7\t4\n4\t1\t2\t4\t3\n")

            with patch.object(lines.subprocess, "run", return_value=Result()) as run:
                count = lines.make_lines(corpus, Path("tesseract"), base / "one", base / "one.tsv")
                lines.make_lines(corpus, Path("tesseract"), base / "two", base / "two.tsv")
            self.assertEqual(count, len(sources) * 2)
            self.assertEqual((base / "one.tsv").read_bytes(), (base / "two.tsv").read_bytes())
            self.assertEqual(run.call_count, len(sources) * 2)
            self.assertIn("tessedit_create_tsv=1", run.call_args.args[0])
            with (base / "one.tsv").open(newline="") as f:
                rows = list(csv.DictReader(f, delimiter="\t"))
            self.assertEqual((rows[0]["left"], rows[0]["top"]), ("0", "0"))
            self.assertEqual((base / "one" / rows[0]["path"]).read_bytes(),
                             (base / "two" / rows[0]["path"]).read_bytes())
            with Image.open(base / "one" / rows[0]["path"]) as image:
                self.assertEqual(image.mode, "L")


if __name__ == "__main__":
    unittest.main()
