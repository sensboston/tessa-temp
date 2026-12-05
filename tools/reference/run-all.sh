#!/usr/bin/env bash
# Build every native reference: runs tools/reference/[0-9]*.sh in name order.
# A task adds its own NN-name.sh here instead of editing the workflow, so parallel pull
# requests do not conflict. Each script logs to ci-logs/ and publishes into $REF_OUT.
set -euo pipefail
: "${REF_OUT:?REF_OUT must be set}"
: "${TESS_ORACLE_DIR:?}" "${TESS_CORPUS_DIR:?}"
mkdir -p "$REF_OUT" ci-logs
for script in tools/reference/[0-9]*.sh; do
  echo "::group::$script"
  if ! bash "$script"; then
    echo "::endgroup::"
    # The failure report shows this script and its newest log first.
    echo "$script" > ci-logs/FAILED_STEP
    echo "FAILED: $script" >&2
    exit 1
  fi
  echo "::endgroup::"
done
echo "References:"
du -sh "$REF_OUT"/* | sort -k2
