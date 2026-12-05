import importlib.util
import struct
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('lstm_reference', ROOT / 'tools/oracle/lstm_reference.py')
reference = importlib.util.module_from_spec(spec)
spec.loader.exec_module(reference)


class ReferenceTests(unittest.TestCase):
    def test_index_checks_header_lengths_and_selected_pass(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            header = b'TSDIO001' + struct.pack('<6I', 1, 2, 1, 1, 1, 2)
            for name in ('input.bin', 'layer.bin', 'selected.bin', 'output.bin'):
                (root / name).write_bytes(header + b'\x01\x02')
            index = root / 'index.tsv'
            index.write_text('tessdump\t1\tlstm\n' + ''.join(
                f'{kind}\t1\troot\t-1\t-\t{name}\tint8\t2\t1\n'
                for kind, name in [('input', 'input.bin'), ('layer', 'layer.bin'),
                                   ('selected_input', 'selected.bin'), ('output', 'output.bin')]) +
                'labels\t1\nxcoords\t0\t2\n')
            reference.validate_index(index)
            (root / 'output.bin').write_bytes(header + b'\x01')
            with self.assertRaisesRegex(ValueError, 'payload length'):
                reference.validate_index(index)

    def test_layer_diff_reports_byte_counts_and_values(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for mode, payload in [('auto', b'\x01\xfe\x03'), ('generic', b'\x01\x02\x04')]:
                path = root / mode / 'line-000000'
                path.mkdir(parents=True)
                header = b'TSDIO001' + struct.pack('<6I', 1, 1, 3, 1, 1, 1)
                (path / 'layer.bin').write_bytes(header + payload)
                (path / 'index.tsv').write_text(
                    'tessdump\t1\tlstm\nlayer\t1\troot/1\t19\tFt16\tlayer.bin\tint8\t1\t3\n')
            summary = {'lines': 0, 'layers': 0, 'bytes': 0, 'structural': 0, 'examples': []}
            reference.compare_layers(root / 'auto', root / 'generic', 'x.png', summary)
            self.assertEqual((summary['lines'], summary['layers'], summary['bytes']), (1, 1, 2))
            self.assertIn('feature=1', summary['examples'][0])
            self.assertIn('auto=-2 generic=2', summary['examples'][0])


if __name__ == '__main__':
    unittest.main()
