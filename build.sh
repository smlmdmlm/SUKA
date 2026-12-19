#!/usr/bin/env bash
# Place next to runtime/ and blender/. Close Apocalypter before installing.
set -euo pipefail

if [[ ${1:-} == --help || ${1:-} == -h ]]; then
    echo 'Usage: bash build.sh [Apocalypter-folder [plugin-output-folder]]'
    echo 'Defaults to the Steam install and BepInEx/plugins/Apocars.'
    echo 'Release ZIPs are written to dist/ beside this script.'
    exit 0
fi
fail() { printf 'SUKA build failed: %s\n' "$*" >&2; exit 1; }
(( $# <= 2 )) || fail 'Too many arguments. Quote paths containing spaces.'
HERE="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
GAME="${1:-$HOME/.steam/steam/steamapps/common/Apocalypter}"
OUT="${2:-$GAME/BepInEx/plugins/Apocars}"
command -v python3 >/dev/null || fail 'Install Python 3 to package the mod.'
exec python3 "$HERE/scripts/make_release.py" "$GAME" --install "$OUT"
