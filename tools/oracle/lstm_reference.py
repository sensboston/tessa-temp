#!/usr/bin/env python3
"""Generate and compare native LSTM traces, streaming them to a compressed archive."""
import argparse
import csv
import filecmp
import os
from pathlib import Path
import shutil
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
            return str(name)
    return None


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
                        if result.returncode or b'tessdump: failed' in result.stderr:
                            raise RuntimeError(f'{quality}/{lang}/{row["path"]}/{mode}: '
                                               f'rc={result.returncode}\n{result.stderr.decode(errors="replace")}')
                        trace = target / 'lstm'
                        indexes = list(trace.rglob('index.tsv')) if trace.exists() else []
                        if not indexes:
                            raise RuntimeError(f'no network trace for {quality}/{lang}/{row["path"]}/{mode}')
                        for index in indexes:
                            text = index.read_text()
                            if '\nlayer\t' not in text or '\noutput\t' not in text or '\nlabels' not in text:
                                raise RuntimeError(f'incomplete network trace: {index}')
                            if sample is None:
                                sample = text[:3000]
                    difference = compare(temp / 'auto' / 'lstm', temp / 'generic' / 'lstm')
                    if quality == 'fast' and difference:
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
