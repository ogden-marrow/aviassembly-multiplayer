#!/bin/bash
# Builds the mod without the game, then packages it. Needs the .NET SDK, curl, unzip, zip and python3.
# The result uses stand-ins for the game's code (ci/stubs), so nothing of the game is in this repository.
set -euo pipefail
cd "$(dirname "$0")/.."
work=$PWD/ci/work; managed=$work/managed
mkdir -p "$managed"

fetch() { # url sha256 file
  [ -f "$3" ] || curl -fsSL -o "$3" "$1"
  echo "$2  $3" | sha256sum -c --quiet
}
fetch https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.6/BepInEx_win_x64_5.4.23.6.zip \
  6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755 "$work/bepinex.zip"
# The same Unity version as the game.
fetch https://nuget.bepinex.dev/v3/package/unityengine.modules/6000.0.69/unityengine.modules.6000.0.69.nupkg \
  502d246e538e1ada25f490681288e0472f60549bf0623697e24533c740646227 "$work/unity.zip"
unzip -qo "$work/bepinex.zip" -d "$work/bepinex"
unzip -qoj "$work/unity.zip" 'lib/netstandard2.0/*.dll' -d "$managed"

for stub in UnityEngine.UI Unity.TextMeshPro Facepunch.Steamworks.Win64 Assembly-CSharp; do
  dotnet build ci/stubs/Stub.csproj -c Release -nologo -v quiet -p:Stub=$stub -p:Managed="$managed" -o "$work/stubs"
  cp "$work/stubs/$stub.dll" "$managed/"
done
dotnet build src/AviassemblyMultiplayer.csproj -c Release -nologo -v quiet -warnaserror \
  -p:Managed="$managed" -p:BepInExCore="$work/bepinex/BepInEx/core" -o "$work/out"
dotnet build updater/AviassemblyMultiplayerUpdater.csproj -c Release -nologo -v quiet -warnaserror \
  -p:BepInExCore="$work/bepinex/BepInEx/core" -o "$work/updater"
./package.sh "$work/out/AviassemblyMultiplayer.dll" "$work/updater/AviassemblyMultiplayerUpdater.dll" "$work/bepinex"
