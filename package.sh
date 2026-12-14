#!/bin/bash
# Usage: package.sh <AviassemblyMultiplayer.dll> <unzipped BepInEx 5 win_x64 folder>
set -euo pipefail
dll=$(realpath "$1"); bep=$(realpath "$2"); cd "$(dirname "$0")"
version=$(python3 -c 'import json; print(json.load(open("thunderstore/manifest.json"))["version_number"])')
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
mkdir -p dist "$tmp/ts/BepInEx/plugins" "$tmp/full"; rm -f dist/*.zip
cp thunderstore/* README.md LICENSE "$tmp/ts/"; cp "$dll" "$tmp/ts/BepInEx/plugins/"
cp -a "$bep/." "$tmp/full/"; rm -f "$tmp/full/changelog.txt"; mkdir -p "$tmp/full/BepInEx/plugins"; cp "$dll" "$tmp/full/BepInEx/plugins/"; cp LICENSE "$tmp/full/BepInEx/plugins/AviassemblyMultiplayer-LICENSE.txt"
out=$PWD/dist
(cd "$tmp/ts" && zip -qr "$out/AviassemblyMultiplayer-$version-thunderstore.zip" .)
(cd "$tmp/full" && zip -qr "$out/AviassemblyMultiplayer-full.zip" .)
ls -l dist
