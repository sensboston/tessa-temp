#!/usr/bin/env bash
# Prove that three paragraph-detector regressions are independently killed by their focused tests.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root"
tmp="$(mktemp -d)"
geometry="src/Tesseract.Managed/CCMain/Paragraphs.Geometry.cs"
core="src/Tesseract.Managed/CCMain/Paragraphs.Core.cs"
markers="src/Tesseract.Managed/CCMain/Paragraphs.cs"
cp "$geometry" "$tmp/Paragraphs.Geometry.cs"
cp "$core" "$tmp/Paragraphs.Core.cs"
cp "$markers" "$tmp/Paragraphs.cs"
restore() {
  cp "$tmp/Paragraphs.Geometry.cs" "$geometry"
  cp "$tmp/Paragraphs.Core.cs" "$core"
  cp "$tmp/Paragraphs.cs" "$markers"
  rm -rf "$tmp"
}
trap restore EXIT

inject_noop() {
  python3 - "$1" "$2" <<'PY'
from pathlib import Path
import sys
path = Path(sys.argv[1])
method = sys.argv[2]
source = path.read_text()
start = source.index(method)
brace = source.index('{', start)
source = source[:brace + 1] + '\n        return; // intentional mutation for the focused test\n' + source[brace + 1:]
path.write_text(source)
PY
}
replace_method_return() {
  python3 - "$1" "$2" "$3" <<'PY'
from pathlib import Path
import sys
path = Path(sys.argv[1])
method = sys.argv[2]
return_line = sys.argv[3]
source = path.read_text()
start = source.index(method)
brace = source.index('{', start)
end = source.index('}', brace)
source = source[:brace + 1] + '\n        ' + return_line + '\n    ' + source[end:]
path.write_text(source)
PY
}
run_kill_check() {
  local test_name="$1" filter="$2" log="$tmp/$1.log"
  if dotnet test tests/Tesseract.Managed.Tests -c Release -f net8.0 \
      --filter "$filter" --logger "console;verbosity=normal" > "$log" 2>&1; then
    cat "$log"
    echo "Mutation survived: $test_name" >&2
    return 1
  fi
  if ! grep -q "Failed: 1" "$log" || ! grep -q "$test_name" "$log"; then
    cat "$log"
    echo "Mutation did not produce the expected focused test failure: $test_name" >&2
    return 1
  fi
  echo "KILLED\t$test_name"
  grep "Failed: 1" "$log" | tail -n 1
}

inject_noop "$geometry" 'internal static void GeometricClassify('
run_kill_check GeometricClassifyFindsFirstLineIndent \
  'FullyQualifiedName~Tesseract.Tests.CCMain.ParagraphsTests.GeometricClassifyFindsFirstLineIndent'

cp "$tmp/Paragraphs.Geometry.cs" "$geometry"
cp "$tmp/Paragraphs.Core.cs" "$core"
replace_method_return "$core" 'internal static bool ValidFirstLine(' 'return false;'
run_kill_check ParagraphModelMatchesExpectedLeftIndents \
  'FullyQualifiedName~Tesseract.Tests.CCMain.ParagraphsTests.ParagraphModelMatchesExpectedLeftIndents'

cp "$tmp/Paragraphs.Geometry.cs" "$geometry"
cp "$tmp/Paragraphs.Core.cs" "$core"
cp "$tmp/Paragraphs.cs" "$markers"
python3 - "$markers" <<'PY'
from pathlib import Path
import sys
path = Path(sys.argv[1])
source = path.read_text()
method = 'internal static bool AsciiLikelyListItem('
start = source.index(method)
brace = source.index('{', start)
end = source.index('}', brace)
source = source[:brace + 1] + '\n        ArgumentNullException.ThrowIfNull(word);\n        return false; // intentional mutation for the focused test\n    ' + source[end:]
path.write_text(source)
PY
run_kill_check ListItemsIdentified \
  'FullyQualifiedName~Tesseract.Tests.CCMain.ParagraphsTests.ListItemsIdentified'
