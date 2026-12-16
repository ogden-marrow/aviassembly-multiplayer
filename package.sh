#!/bin/bash
# Usage: package.sh <AviassemblyMultiplayer.dll> <AviassemblyMultiplayerUpdater.dll> <unzipped BepInEx 5 win_x64 folder>
set -euo pipefail
dll=$(realpath "$1"); updater=$(realpath "$2"); bep=$(realpath "$3"); cd "$(dirname "$0")"
version=$(python3 -c 'import json; print(json.load(open("thunderstore/manifest.json"))["version_number"])')
tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
mkdir -p dist "$tmp/ts/BepInEx/plugins" "$tmp/ts/BepInEx/patchers" "$tmp/full/BepInEx/patchers"; rm -f dist/*.zip dist/*.dll
cp thunderstore/* README.md LICENSE "$tmp/ts/"; cp "$dll" "$tmp/ts/BepInEx/plugins/"; cp "$updater" "$tmp/ts/BepInEx/patchers/"
cp -a "$bep/." "$tmp/full/"; rm -f "$tmp/full/changelog.txt"; mkdir -p "$tmp/full/BepInEx/plugins"; cp "$dll" "$tmp/full/BepInEx/plugins/"; cp "$updater" "$tmp/full/BepInEx/patchers/"; cp LICENSE "$tmp/full/BepInEx/plugins/AviassemblyMultiplayer-LICENSE.txt"
out=$PWD/dist
(cd "$tmp/ts" && zip -qr "$out/AviassemblyMultiplayer-$version-thunderstore.zip" .)
(cd "$tmp/full" && zip -qr "$out/AviassemblyMultiplayer-full.zip" .)
cp "$dll" "$out/AviassemblyMultiplayer.dll" # what the mod downloads to update itself
ls -l dist
