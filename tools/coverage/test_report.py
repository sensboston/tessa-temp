#!/usr/bin/env python3
"""Small end-to-end check of GCC function ranges and the report."""
import json
import subprocess
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent


class ReportTest(unittest.TestCase):
    def test_report_uses_gcc_ranges_and_config_values(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            source = root / 'source'
            build = root / 'build'
            data = root / 'data'
            for path in (source / 'cmake', source / 'src/api', build / 'CMakeFiles/libtesseract.dir', data / 'params'):
                path.mkdir(parents=True)
            (source / 'cmake/SourceLists.cmake').write_text('''
set(TESSERACT_SRC_API src/api/example.cpp src/api/legacy.cpp)
set(TESSERACT_SRC_LEGACY src/api/legacy.cpp)
set(TESSERACT_HDR_INTERNAL src/api/example.h)
''')
            (source / 'src/api/example.cpp').write_text('''int not_called() {
  return 7;
}
int main() {
  return 0;
}
''')
            binary = build / 'CMakeFiles/libtesseract.dir/example'
            subprocess.run(['g++', '--coverage', '-O0', str(source / 'src/api/example.cpp'), '-o', str(binary)], cwd=build, check=True)
            subprocess.run([str(binary)], cwd=build, check=True)
            trace = {'files': [{'file': 'src/api/example.cpp', 'lines': [
                {'line_number': 1, 'count': 0, 'branches': [{'count': 0}, {'count': 1}]},
                {'line_number': 2, 'count': 0}, {'line_number': 4, 'count': 1},
                {'line_number': 5, 'count': 1}]}]}
            (data / 'gcovr.json').write_text(json.dumps(trace))
            (data / 'params/default.txt').write_text('Tesseract parameters:\nfoo\t0\tdescription\n\tcontinuation\n')
            (data / 'params/digits.txt').write_text('Tesseract parameters:\nfoo\t1\tdescription\n\tcontinuation\n')
            (data / 'summary.txt').write_text('attempted: 1\nsuccessful: 1\n')
            (data / 'runs.tsv').write_text('image\tmodel\tlanguage\tpsm\tvariant\tstatus\tseconds\na\tfast\teng\t3\tmatrix\tok\t1\n')
            output = root / 'coverage.md'
            subprocess.run(['python3', str(HERE / 'report.py'), '--source', str(source), '--build', str(build), '--data', str(data), '--output', str(output)], check=True)
            text = output.read_text()
            self.assertIn('`not_called()`', text)
            self.assertIn('| 1-3 |', text)
            self.assertIn('1: 1/2', text)
            self.assertIn('`foo` | `0` | `digits: 1`', text)
            self.assertIn('1 of 1 parameters changed.', text)
            self.assertIn('`src/api/example.h`', text)
            self.assertNotIn('`src/api/legacy.cpp`', text)
            self.assertIn('| src/api | 2 | 1 | 1 | 4 | 2 | 2 |', text)


if __name__ == '__main__':
    unittest.main()
