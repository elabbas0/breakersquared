#!/bin/sh
# Build + compare loop (guide section 5). Usage: ./run_check.sh [extra compare args]
set -e
HERE=$(cd "$(dirname "$0")" && pwd)
PY=${PY:-/opt/bl/venv/bin/python}
REF=${REF:-$HOME/refs/kamaz_4310/reference_43114.json}
OUT=${OUT:-$HERE/out}
CMP=${CMP:-/tmp/kamaz_cmp}
$PY "$HERE/build_kamaz_43114.py" "$OUT" 2>&1 | grep -E "Error|error|assert|Traceback|length_m|height_m|objects|bones|triangles" || true
$PY "$HERE/compare_reference.py" "$REF" "$OUT/kamaz_43114.blend" "$CMP" "$@" 2>&1 | grep -E "IoU|Error|Traceback|ref |mdl |profiles" || true
