#!/usr/bin/env python3
"""Generate and compare native LSTM traces, streaming them to a compressed archive."""
import argparse
import csv
import filecmp
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tarfile
import tempfile

import numpy as np


def layer_records(root):
    result = {}
    for index in sorted(root.rglob('index.tsv')):
        line = index.parent.relative_to(root).as_posix()
        for row in csv.reader(index.read_text(encoding='utf-8').splitlines(), delimiter='\t'):
            if row and row[0] == 'layer':
                key = (line, row[1], row[2])
                if key in result:
                    raise ValueError(f'duplicate layer path: {key}')
                result[key] = (row, index.parent / row[5])
    return result


def compare_layers(auto, generic, image, summary):
    """Count differences in layer payloads, excluding header and duplicate output rows."""
    left, right = layer_records(auto), layer_records(generic)
    different_line = False
    for key in sorted(left.keys() | right.keys()):
        a, b = left.get(key), right.get(key)
        if a is None or b is None:
            summary['layers'] += 1
            summary['structural'] += 1
            different_line = True
            if len(summary['examples']) < 10:
                summary['examples'].append(f'{image} {key}: layer missing in '
                                           + ('auto' if a is None else 'generic'))
            continue
        ar, af = a
        br, bf = b
        ab, bb = af.read_bytes(), bf.read_bytes()
        if ab == bb and ar[3:5] == br[3:5]:
            continue
        summary['layers'] += 1
        different_line = True
        if ab[:32] != bb[:32] or ar[3:5] != br[3:5]:
            summary['structural'] += 1
            if len(summary['examples']) < 10:
                summary['examples'].append(f'{image} {key}: metadata differs '
                                           f'auto={ar[3:5]} generic={br[3:5]}')
        # Count differing bytes in the common payload plus unmatched tail bytes.
        ap, bp = ab[32:], bb[32:]
        common = min(len(ap), len(bp))
        diffs = np.frombuffer(ap[:common], dtype=np.uint8) != np.frombuffer(bp[:common], dtype=np.uint8)
        summary['bytes'] += int(np.count_nonzero(diffs)) + abs(len(ap) - len(bp))
        remaining = 10 - len(summary['examples'])
        if remaining > 0:
            offsets = np.flatnonzero(diffs)[:remaining]
            for offset in offsets:
                i = int(offset)
                mode, features = ar[6], int(ar[8])
                element_size = 1 if mode == 'int8' else 4
                element = i // element_size
                if ar[6] == br[6] and len(ap) >= (element + 1) * element_size and len(bp) >= (element + 1) * element_size:
                    start = element * element_size
                    if mode == 'int8':
                        av, bv = struct.unpack_from('<b', ap, start)[0], struct.unpack_from('<b', bp, start)[0]
                    else:
                        av, bv = f'0x{struct.unpack_from("<I", ap, start)[0]:08x}', f'0x{struct.unpack_from("<I", bp, start)[0]:08x}'
                    values = f' auto={av} generic={bv}'
                else:
                    values = ''
                summary['examples'].append(f'{image} layer={key[2]} pass={key[1]} '
                    f't={element // features} feature={element % features} byte={i} '
                    f'auto_byte=0x{ap[i]:02x} generic_byte=0x{bp[i]:02x}{values}')
        if len(ap) != len(bp) and len(summary['examples']) < 10:
            summary['examples'].append(f'{image} {key}: payload lengths auto={len(ap)} generic={len(bp)}')
    if different_line:
        summary['lines'] += 1


def validate_index(index):
    rows = [line.split('\t') for line in index.read_text(encoding='utf-8').splitlines()]
    if not rows or rows[0] != ['tessdump', '1', 'lstm']:
        raise ValueError(f'invalid trace header: {index}')
    records = [r for r in rows if r[0] in ('input', 'layer', 'selected_input', 'output')]
    inputs, roots, selected, outputs = [], [], [], []
    for row in records:
        if len(row) != 9:
            raise ValueError(f'invalid tensor index row: {row}')
        kind, _, path, _, _, name, mode, times, features = row
        file = index.parent / name
        with file.open('rb') as f:
            header = f.read(32)
        if len(header) != 32 or header[:8] != b'TSDIO001':
            raise ValueError(f'invalid tensor header: {file}')
        dtype, width, depth, batch, height, stride_width = struct.unpack('<6I', header[8:])
        if dtype not in (1, 2) or mode != ('int8' if dtype == 1 else 'float32'):
            raise ValueError(f'invalid tensor type: {file}')
        if width != int(times) or depth != int(features) or not width or not depth:
            raise ValueError(f'invalid tensor dimensions: {file}')
        if file.stat().st_size != 32 + width * depth * (1 if dtype == 1 else 4):
            raise ValueError(f'invalid tensor payload length: {file}')
        if kind == 'input': inputs.append(file)
        if kind == 'layer' and path == 'root': roots.append(file)
        if kind == 'selected_input': selected.append(file)
        if kind == 'output': outputs.append(file)
    if len(selected) != 1 or len(outputs) != 1 or not inputs or not roots:
        raise ValueError(f'incomplete trace: {index}')
    if not any(filecmp.cmp(selected[0], f, shallow=False) for f in inputs):
        raise ValueError(f'selected input does not match any pass: {index}')
    if not any(filecmp.cmp(outputs[0], f, shallow=False) for f in roots):
        raise ValueError(f'output does not match any root layer: {index}')
    if not any(r[0] == 'labels' for r in rows) or not any(r[0] == 'xcoords' for r in rows):
        raise ValueError(f'missing labels or xcoords: {index}')
    return index.read_text(encoding='utf-8')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--corpus', required=True, type=Path)
    parser.add_argument('--lines', required=True, type=Path)
    parser.add_argument('--manifest', required=True, type=Path)
    parser.add_argument('--tesseract', required=True, type=Path)
    parser.add_argument('--archive', required=True, type=Path)
    parser.add_argument('--limit', type=int, help='round-robin cap per model')
    parser.add_argument('--main-models-only', action='store_true',
                        help='omit the Russian and Chinese loading smoke models')
    args = parser.parse_args()
    if args.limit is not None and args.limit <= 0:
        parser.error('--limit must be positive')
    with args.manifest.open(encoding='utf-8', newline='') as f:
        rows = list(csv.DictReader(f, delimiter='\t'))
    if not rows:
        raise ValueError('empty line manifest')
    languages = sorted({row['language'] for row in rows})
    print(f'lines: {len(rows)}, source languages: {", ".join(languages)}, models: 12', flush=True)
    for language in languages:
        print(f'  {language}: {sum(row["language"] == language for row in rows)}', flush=True)
    # Exercise each of the four main models on the complete set, including
    # out-of-language lines. The two unsupported scripts use Latin smoke lines.
    selection = {lang: rows for lang in ('eng', 'deu', 'ara', 'hin')}
    if not args.main_models_only:
        latin = [row for row in rows if row['language'] in ('eng', 'deu')]
        for lang in ('rus', 'chi_sim'):
            selection[lang] = latin[:3]
    count = 0
    sample = None
    with tempfile.TemporaryDirectory(prefix='lstm-reference-') as temporary, \
            tarfile.open(args.archive, 'w:gz', compresslevel=3) as archive:
        temp = Path(temporary)
        for quality in ('fast', 'best'):
            for lang, all_rows in selection.items():
                # Best models are large and float traces compress less well.
                limit = args.limit if args.limit is not None else (None if quality == 'fast' else 16)
                if limit is None or len(all_rows) <= limit:
                    chosen = all_rows
                else:
                    # Round-robin sources so the cap retains script and font variety.
                    groups = {}
                    for row in all_rows:
                        groups.setdefault(row['source'], []).append(row)
                    chosen = []
                    while groups and len(chosen) < limit:
                        for source in list(groups):
                            chosen.append(groups[source].pop(0))
                            if not groups[source]:
                                del groups[source]
                            if len(chosen) == limit:
                                break
                if not chosen:
                    raise ValueError(f'no lines for {quality}/{lang}')
                print(f'{quality}/{lang}: {len(chosen)} lines', flush=True)
                summary = {'lines': 0, 'layers': 0, 'bytes': 0, 'structural': 0, 'examples': []}
                for row in chosen:
                    for mode in ('auto', 'generic'):
                        target = temp / mode
                        env = os.environ.copy()
                        env.pop('DOTPRODUCT', None)
                        env['OMP_THREAD_LIMIT'] = '1'
                        env['TESS_DUMP_DIR'] = str(target)
                        command = [str(args.tesseract), str(args.lines / row['path']), 'stdout',
                                   '--tessdata-dir', str(args.corpus / 'models' / f'tessdata_{quality}'),
                                   '-l', lang, '--oem', '1', '--psm', '13']
                        if mode == 'generic':
                            command += ['-c', 'dotproduct=generic']
                        result = subprocess.run(command, env=env, stdout=subprocess.PIPE,
                                                stderr=subprocess.PIPE, check=False)
                        if mode == 'auto' and row is chosen[0]:
                            clean_env = env.copy()
                            clean_env.pop('TESS_DUMP_DIR')
                            undumped = subprocess.run(command, env=clean_env, stdout=subprocess.PIPE,
                                                      stderr=subprocess.PIPE, check=True)
                            if undumped.stdout != result.stdout:
                                raise RuntimeError(f'OCR output changed with dumps enabled: {quality}/{lang}')
                        if result.returncode or b'tessdump: failed' in result.stderr:
                            raise RuntimeError(f'{quality}/{lang}/{row["path"]}/{mode}: '
                                               f'rc={result.returncode}\n{result.stderr.decode(errors="replace")}')
                        trace = target / 'lstm'
                        indexes = list(trace.rglob('index.tsv')) if trace.exists() else []
                        if not indexes:
                            raise RuntimeError(f'no network trace for {quality}/{lang}/{row["path"]}/{mode}\n'
                                               f'{result.stderr.decode(errors="replace")}')
                        for index in indexes:
                            try:
                                text = validate_index(index)
                            except ValueError as error:
                                raise ValueError(f'{quality}/{lang}/{row["path"]}/{mode}: {error}\n'
                                                 f'{index.read_text()}\nstderr: '
                                                 f'{result.stderr.decode(errors="replace")}') from error
                            if '\nlayer\t' not in text or '\noutput\t' not in text or '\nlabels' not in text:
                                raise RuntimeError(f'incomplete network trace: {index}')
                            if mode == 'generic' and row is chosen[0]:
                                network = subprocess.run(
                                    [str(args.tesseract.with_name('tessdump')), 'network',
                                     str(args.corpus / 'models' / f'tessdata_{quality}'), lang],
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, check=True).stdout.decode()
                                summary_lines = [line for line in text.splitlines()
                                                 if line.startswith(('model_spec\t', 'weights\t'))]
                                if network.splitlines() != ['tessdump 1 network'] + summary_lines:
                                    raise ValueError(f'tessdump network and index disagree: {quality}/{lang}')
                            if mode == 'generic' and sample is None:
                                sample = text[:3000]
                    compare_layers(temp / 'auto' / 'lstm', temp / 'generic' / 'lstm', row['path'], summary)
                    archive.add(temp / 'generic' / 'lstm', arcname=f'{quality}/{lang}/{row["path"]}/generic')
                    shutil.rmtree(temp / 'auto')
                    shutil.rmtree(temp / 'generic')
                    count += 1
                print(f"{quality}/{lang} differences: lines={summary['lines']}/{len(chosen)}, "
                      f"layer executions={summary['layers']}, payload bytes={summary['bytes']}, "
                      f"structural={summary['structural']}", flush=True)
                for example in summary['examples']:
                    print(f'  {example}', flush=True)
    print(f'Generic reference: {count} model-line pairs')
    print(f'compressed bytes: {args.archive.stat().st_size}')
    print('sample index:\n' + (sample or 'none'))


if __name__ == '__main__':
    main()
