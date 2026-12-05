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


def files(root):
    return sorted(p.relative_to(root) for p in root.rglob('*') if p.is_file())


def compare(a, b):
    left, right = files(a), files(b)
    if left != right:
        return f'file lists differ: {set(left) ^ set(right)}'
    for name in left:
        if not filecmp.cmp(a / name, b / name, shallow=False):
            with (a / name).open('rb') as left_file, (b / name).open('rb') as right_file:
                offset = 0
                while True:
                    x, y = left_file.read(65536), right_file.read(65536)
                    if x != y:
                        for position, (xb, yb) in enumerate(zip(x, y)):
                            if xb != yb:
                                return f'{name}: byte {offset + position}: {xb:02x} != {yb:02x}'
                        return f'{name}: length differs after byte {offset + min(len(x), len(y))}'
                    if not x:
                        break
                    offset += len(x)
            return str(name)
    return None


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
    args = parser.parse_args()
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
    latin = [row for row in rows if row['language'] in ('eng', 'deu')]
    for lang in ('rus', 'chi_sim'):
        selection[lang] = latin[:3]
    count = 0
    float_differences = 0
    sample = None
    with tempfile.TemporaryDirectory(prefix='lstm-reference-') as temporary, \
            tarfile.open(args.archive, 'w:gz', compresslevel=3) as archive:
        temp = Path(temporary)
        for quality in ('fast', 'best'):
            for lang, all_rows in selection.items():
                # Best models are large and float traces compress less well.
                if quality == 'fast':
                    chosen = all_rows
                else:
                    # Round-robin sources so the cap retains script and font variety.
                    groups = {}
                    for row in all_rows:
                        groups.setdefault(row['source'], []).append(row)
                    chosen = []
                    while groups and len(chosen) < 16:
                        for source in list(groups):
                            chosen.append(groups[source].pop(0))
                            if not groups[source]:
                                del groups[source]
                            if len(chosen) == 16:
                                break
                if not chosen:
                    raise ValueError(f'no lines for {quality}/{lang}')
                print(f'{quality}/{lang}: {len(chosen)} lines', flush=True)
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
                            raise RuntimeError(f'no network trace for {quality}/{lang}/{row["path"]}/{mode}')
                        for index in indexes:
                            text = validate_index(index)
                            if '\nlayer\t' not in text or '\noutput\t' not in text or '\nlabels' not in text:
                                raise RuntimeError(f'incomplete network trace: {index}')
                            if sample is None:
                                sample = text[:3000]
                    difference = compare(temp / 'auto' / 'lstm', temp / 'generic' / 'lstm')
                    if quality == 'fast' and difference:
                        print('auto index for first mismatch:', flush=True)
                        for index in sorted((temp / 'auto' / 'lstm').rglob('index.tsv')):
                            print(index.read_text(encoding='utf-8'), flush=True)
                        print('generic index for first mismatch:', flush=True)
                        for index in sorted((temp / 'generic' / 'lstm').rglob('index.tsv')):
                            print(index.read_text(encoding='utf-8'), flush=True)
                        raise RuntimeError(f'fast auto != generic: {lang}/{row["path"]}: {difference}')
                    if quality == 'best' and difference:
                        float_differences += 1
                    for mode in ('auto', 'generic'):
                        archive.add(temp / mode / 'lstm', arcname=f'{quality}/{lang}/{row["path"]}/{mode}')
                        shutil.rmtree(temp / mode)
                    count += 1
    print(f'PASS: fast auto == generic, {count} total model-line pairs')
    print(f'best pairs with auto/generic differences: {float_differences}')
    print(f'compressed bytes: {args.archive.stat().st_size}')
    print('sample index:\n' + (sample or 'none'))


if __name__ == '__main__':
    main()
