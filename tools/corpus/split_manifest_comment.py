#!/usr/bin/env python3
"""Split a generated manifest into PR comments, each below GitHub's size limit."""
import sys
from pathlib import Path

manifest = Path(sys.argv[1])
out = Path(sys.argv[2])
lines = manifest.read_text(encoding='utf-8').splitlines(keepends=True)
parts = []
chunk = ''
for line in lines:
    if len(line.encode('utf-8')) > 40000:
        raise ValueError('manifest row too long')
    if len((chunk + line).encode('utf-8')) > 40000:
        parts.append(chunk)
        chunk = ''
    chunk += line
if chunk:
    parts.append(chunk)
if not parts:
    raise ValueError('empty manifest')
for i, text in enumerate(parts, 1):
    (out / f'line-manifest-{i:04}.md').write_text(
        f'### Generated line manifest ({i}/{len(parts)})\n\n```tsv\n{text}```\n', encoding='utf-8')
