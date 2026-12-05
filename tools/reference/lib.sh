#!/usr/bin/env bash
# Helpers for tools/reference/*.sh.

# publish NAME PATH: copy a reference file or directory into $REF_OUT/NAME/, where the CI
# reference job collects every reference into one artifact. The test jobs download it to
# refs/ and export TESS_<NAME>_REFERENCE=refs/NAME and TESS_<NAME>_EXPECTED=refs/NAME/<base>-expected.txt
# (NAME without the -reference suffix, upper case, dashes to underscores).
publish() {
  local name="$1" path="$2"
  mkdir -p "$REF_OUT/$name"
  if [ -d "$path" ]; then
    cp -r "$path/." "$REF_OUT/$name/"
  else
    cp "$path" "$REF_OUT/$name/"
  fi
}
