#!/usr/bin/env python3
"""Create the M0.12 map from gcovr, GCC function data, and tessdump params."""
import argparse
import collections
import gzip
import json
import re
import subprocess
import tempfile
from pathlib import Path


def scope(source):
    text = (source / 'cmake/SourceLists.cmake').read_text()
    groups = {}
    for name, body in re.findall(r'set\((TESSERACT_(?:SRC|HDR)_[A-Z0-9_]+)\s+(.*?)\)', text, re.S):
        groups[name] = set(re.findall(r'(?:src|include)/[\w./+-]+\.(?:cpp|h)', body))
    legacy = groups['TESSERACT_SRC_LEGACY']
    sources = set().union(*(v for k, v in groups.items() if k.startswith('TESSERACT_SRC_') and k not in ('TESSERACT_SRC_LEGACY', 'TESSERACT_SRC_CORE', 'TESSERACT_SRC_VIEWER')))
    headers = set().union(*(v for k, v in groups.items() if k.startswith('TESSERACT_HDR_')))
    return {p for p in (sources - legacy) | headers if not p.startswith('src/viewer/') and '/training/' not in p}


def gcc_functions(source, build, allowed):
    # GCC's JSON has end_line and per-function line ownership, unlike gcovr's
    # trace format. Merge repeated header/template instances across objects.
    result = {}
    notes = sorted((build / 'CMakeFiles/libtesseract.dir').rglob('*.gcno'))
    if not notes:
        raise ValueError('no libtesseract gcno files found in ' + str(build))
    with tempfile.TemporaryDirectory() as tmp:
        tmp = Path(tmp)
        for i, note in enumerate(notes, 1):
            proc = subprocess.run(['gcov', '--json-format', str(note)], cwd=tmp, capture_output=True, text=True)
            files = list(tmp.glob('*.gcov.json.gz'))
            if proc.returncode or len(files) != 1:
                raise RuntimeError(f'gcov failed for {note}: {proc.stderr} {proc.stdout}')
            with gzip.open(files[0], 'rt') as f:
                data = json.load(f)
            files[0].unlink()
            for file in data['files']:
                path = Path(file['file'])
                if not path.is_absolute():
                    path = Path(data['current_working_directory']) / path
                try:
                    rel = path.resolve().relative_to(source).as_posix()
                except ValueError:
                    continue
                if rel not in allowed:
                    continue
                byname = collections.defaultdict(dict)
                for line in file['lines']:
                    if 'function_name' in line:
                        byname[line['function_name']][line['line_number']] = line['count']
                for fun in file['functions']:
                    key = (rel, fun['name'], fun['start_line'], fun['end_line'])
                    item = result.setdefault(key, {'name': fun.get('demangled_name', fun['name']), 'count': 0, 'lines': {}})
                    item['count'] += fun['execution_count']
                    for line, count in byname[fun['name']].items():
                        item['lines'][line] = item['lines'].get(line, 0) + count
            if i % 100 == 0:
                print(f'GCC function data: {i}/{len(notes)} objects', flush=True)
    return result


def params(data):
    def read(path):
        values = {}
        for line in path.read_text(errors='replace').splitlines():
            cols = line.split('\t', 2)
            if len(cols) >= 2 and re.fullmatch(r'[A-Za-z_][A-Za-z0-9_]*', cols[0]):
                values[cols[0]] = cols[1]
        return values
    directory = data / 'params'
    default = read(directory / 'default.txt')
    if not default:
        raise ValueError('empty tessdump parameter baseline')
    changes = collections.defaultdict(list)
    for path in sorted(directory.glob('*.txt')):
        if path.name == 'default.txt':
            continue
        values = read(path)
        if set(values) != set(default):
            raise ValueError(f'parameter keys differ in {path}')
        for name, value in values.items():
            if value != default[name]:
                changes[name].append((path.stem, value))
    return default, changes


def safe(value):
    return str(value).replace('\\', '\\\\').replace('|', '\\|').replace('`', "'").replace('\n', ' ')


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--source', required=True, type=Path)
    ap.add_argument('--build', type=Path, help='shared build (default: sibling tesseract-build)')
    ap.add_argument('--data', required=True, type=Path)
    ap.add_argument('--output', required=True, type=Path)
    args = ap.parse_args()
    source = args.source.resolve()
    build = (args.build or source.parent / 'tesseract-build').resolve()
    allowed = scope(source)
    trace = json.loads((args.data / 'gcovr.json').read_text())
    files = {f['file']: f for f in trace['files'] if f['file'] in allowed}
    if not files:
        raise ValueError('no LSTM source files in gcovr report')
    functions = gcc_functions(source, build, allowed)
    default, changes = params(args.data)
    byfile = collections.defaultdict(list)
    for (path, mangled, start, end), val in functions.items():
        if path not in files:
            continue
        lines = val['lines']
        total = len(lines)
        hit = sum(count > 0 for count in lines.values())
        byfile[path].append((start, end, val['name'], val['count'], hit, total))
    groups = collections.defaultdict(lambda: [0, 0, 0, 0])
    for path, file in files.items():
        group = '/'.join(path.split('/')[:2])
        bucket = groups[group]
        bucket[0] += len(byfile[path]); bucket[1] += sum(f[3] > 0 for f in byfile[path])
        bucket[2] += len(file['lines']); bucket[3] += sum(line['count'] > 0 for line in file['lines'])
    out = []
    def emit(s=''): out.append(s)
    emit('# Native LSTM coverage map')
    emit('\nThis is a thin corpus: it has no table, Cyrillic, Chinese, or vertical-text pages. "Not executed on the corpus" is a candidate for exclusion, not proof of dead code. The lead decides for each file.\n')
    emit('Tesseract 5.5.5, pinned oracle patch, LSTM only, GCC coverage. See `oracle/versions.env` and `tests/corpus.md`. This is evidence for the compiled Linux x64 build, not all CPUs or inputs. All engine code, including `arch/dotproduct.cpp`, is built with `--coverage -O0`.')
    emit('\n## Runs and limitations\n')
    emit('```\n' + (args.data / 'summary.txt').read_text().strip() + '\n```')
    emit('\nThe matrix is pages and blocks x fast/best x eng plus deu for Latin, ara for Arabic, hin for Devanagari x PSM 3, 4, 6, 7, 8, 10, 11, 13. PSM 1 and 12, threshold methods, font attributes, and whitelist/blacklist use one English page. Each matrix run requests txt, tsv, hocr, alto, page, pdf and one box renderer. The box renderers both write .box, so they alternate in the matrix and each is also exercised separately on one English page. There are no Cyrillic or Chinese images, so rus and chi_sim models are not exercised. Timeout is 120 seconds per process and 9000 seconds overall. Killed processes do not flush coverage counters. See `runs.tsv` in the artifact for every attempt and budget skip.')
    runlines = (args.data / 'runs.tsv').read_text().splitlines()[1:]
    issues = [r.split('\t') for r in runlines if r.split('\t')[5] not in ('ok', 'skipped-budget')]
    emit(f'\nFailed or timed-out runs: {len(issues)}; budget-skipped runs: {sum(r.split(chr(9))[5] == "skipped-budget" for r in runlines)}. ' + ('See `runs.tsv` for the exact cases.' if issues else 'No individual run failed.'))
    emit('\n## Directory summary\n')
    emit('| Directory | Functions total | Hit | Unhit | Lines total | Hit | Unhit |')
    emit('|---|---:|---:|---:|---:|---:|---:|')
    for name, (ft, fh, lt, lh) in sorted(groups.items()):
        emit(f'| {name} | {ft} | {fh} | {ft-fh} | {lt} | {lh} | {lt-lh} |')
    ft, fh, lt, lh = [sum(g[i] for g in groups.values()) for i in range(4)]
    emit(f'| **Total** | **{ft}** | **{fh}** | **{ft-fh}** | **{lt}** | **{lh}** | **{lt-lh}** |')
    summary_start = out.index('| Directory | Functions total | Hit | Unhit | Lines total | Hit | Unhit |')
    summary_table = '\n'.join(out[summary_start:])
    emit('\nFunction counts use GCC mangled names and source ranges, merging the same instantiation across objects. Line counts are gcovr executable lines, merged per source file. The suspicious-hit threshold is disabled because matrix kernels can exceed 32-bit hit counts across the corpus; other parse errors are not ignored. GCC function line ownership supplies the partial-function ratio; lines without function attribution do not enter that ratio. Function ranges are GCC source start and end lines, inclusive. Compiler-generated and template functions may share ranges. Unexecuted branch counts per source line are listed below; these include compiler-generated branches. Full branch data are retained in `gcovr.json`.')
    missing = sorted(allowed - set(files))
    emit('\n### Listed but not instrumented in this build\n')
    emit('These files have no gcovr record; they are not counted as zero coverage (for example non-x64 kernels and unused headers).\n')
    emit(', '.join(f'`{safe(p)}`' for p in missing) or 'None.')
    unhit = []
    partial = []
    for path, funcs in sorted(byfile.items()):
        for start, end, name, count, hit, total in funcs:
            record = (path, start, end, name, hit, total)
            if not count: unhit.append(record)
            elif total and hit * 2 < total: partial.append(record)
    top = sorted(unhit, key=lambda f: (-(f[2]-f[1]+1), f[0], f[1], f[3]))[:20]
    emit('\n## Top 20 unexecuted functions by source span\n')
    emit('| File | Lines | Span | Function |\n|---|---:|---:|---|')
    for path, start, end, name, hit, total in top:
        emit(f'| `{safe(path)}` | {start}-{end} | {end-start+1} | `{safe(name)}` |')
    top_table = '\n'.join(out[-(len(top)+2):])
    emit('\n## Partially executed functions (less than 50% of attributed lines)\n')
    emit('| File | Lines | Hit / attributed | Function |\n|---|---:|---:|---|')
    for path, start, end, name, hit, total in sorted(partial):
        emit(f'| `{safe(path)}` | {start}-{end} | {hit}/{total} | `{safe(name)}` |')
    emit('\n## Files and unexecuted functions\n')
    for path, file in sorted(files.items()):
        lines = file['lines']; hit = sum(line['count'] > 0 for line in lines)
        emit(f'### `{safe(path)}`\n')
        emit(f'Lines: {hit}/{len(lines)} ({100*hit/len(lines) if lines else 0:.1f}%).')
        branches = [(line['line_number'], sum(b['count'] == 0 for b in line.get('branches', [])), len(line.get('branches', []))) for line in lines]
        missing_branches = [(n, misses, total) for n, misses, total in branches if misses]
        emit('\nUnexecuted branches (line: unhit/total): ' + (', '.join(f'{n}: {misses}/{total}' for n, misses, total in missing_branches) or 'None.') + '\n')
        emit('Unexecuted functions:')
        misses = sorted((f for f in byfile[path] if not f[3]), key=lambda f: (f[0], f[1], f[2]))
        if not misses: emit('\nNone.\n'); continue
        emit('\n| Lines | Function |\n|---:|---|')
        for start, end, name, count, h, t in misses:
            emit(f'| {start}-{end} | `{safe(name)}` |')
        emit()
    emit('\n## Parameters changed by upstream configs\n')
    emit('Each config in `share/tessdata/configs` was loaded independently by `tessdump params` with fast English; values are compared with the initialized fast-English baseline, not with the text of config files. This measures changed values, not whether a parameter was read. Other models, CLI options and combinations can change additional values, so unchanged parameters are only candidates for constants.\n')
    emit(f'{len(changes)} of {len(default)} parameters changed.\n')
    emit('| Parameter | Baseline | Config: value |\n|---|---|---|')
    for name, vals in sorted(changes.items()):
        emit(f'| `{safe(name)}` | `{safe(default[name])}` | ' + ', '.join(f'`{safe(c)}: {safe(v)}`' for c, v in vals) + ' |')
    emit('\n### Not changed by any tested config\n')
    emit(', '.join(f'`{safe(k)}`' for k in sorted(set(default) - set(changes))) or 'None.')
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text('\n'.join(out) + '\n')
    (args.data / 'pr-summary.md').write_text('\n#### Directory summary\n\n' + summary_table + '\n\n#### Top 20 unexecuted functions\n\n' + top_table + f'\n\nFailed or timed out: {len(issues)}; budget-skipped: {sum(r.split(chr(9))[5] == "skipped-budget" for r in runlines)}. See the artifact for details. Box renderers alternate in the matrix; rus/chi_sim have no matching images.\n')
    print(f'{len(files)} instrumented files, {ft} functions, {lt} lines, {len(changes)} changed parameters')


if __name__ == '__main__':
    main()
