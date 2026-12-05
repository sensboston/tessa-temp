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


if __name__ == '__main__':
    unittest.main()
