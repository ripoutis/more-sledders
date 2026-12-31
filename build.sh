#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
game="${SLEDDERS_DIR:-$HOME/.local/share/Steam/steamapps/common/Sledders}"
managed="$game/Sledders_Data/Managed"
csc="${CSC:-/usr/share/wine/mono/wine-mono-11.3.0/lib/mono/msbuild/Current/bin/Roslyn/csc.exe}"
melon="${MELONLOADER:-}"
dist="$here/dist"
export WINEPREFIX="${WINEPREFIX:-$here/.wine}"
export WINEDEBUG=-all

[ -d "$managed" ] || { echo "The game's DLLs are not in $managed. Set SLEDDERS_DIR to the folder with Sledders.exe."; exit 1; }
[ -f "$csc" ] || { echo "The C# compiler is not at $csc. Set CSC to csc.exe from wine-mono."; exit 1; }
[ -z "$melon" ] || [ -f "$melon" ] || { echo "MELONLOADER should point at MelonLoader.dll, and $melon does not exist."; exit 1; }
mkdir -p "$dist/MoreSledders/core" "$dist/MoreSledders/Mods" "$dist/MoreSledders/licences" "$dist/Doorstop" "$WINEPREFIX"

references=(mscorlib netstandard System System.Core System.IO.Compression Newtonsoft.Json Facepunch.Steamworks.Win64
  UnityEngine UnityEngine.CoreModule UnityEngine.IMGUIModule UnityEngine.UIModule UnityEngine.UIElementsModule UnityEngine.AudioModule
  UnityEngine.PhysicsModule UnityEngine.ParticleSystemModule UnityEngine.TerrainModule UnityEngine.TerrainPhysicsModule
  UnityEngine.TextRenderingModule UnityEngine.InputModule UnityEngine.ImageConversionModule UnityEngine.UnityWebRequestModule Unity.InputSystem Unity.Addressables Unity.ResourceManager
  Unity.RenderPipelines.Core.Runtime Unity.RenderPipelines.Universal.Runtime)
flags=(-nologo -nostdlib -noconfig -langversion:9 -optimize+ -target:library -nowarn:1701,1702 -pathmap:"$(winepath -w "$here" | tr -d '\r')=MoreSledders")

mapfile -t refs < <(winepath -w "${references[@]/#/$managed/}" | tr -d '\r' | sed 's/^/-r:/; s/$/.dll/')
mapfile -t libs < <(winepath -w "$here/lib/0Harmony.dll" "$here/lib/Mono.Cecil.dll" | tr -d '\r' | sed 's/^/-r:/')
mapfile -t sources < <(find "$here/src" -name '*.cs' -print0 | sort -z | xargs -0 winepath -w | tr -d '\r')

compile() {
  local out="$1"
  shift
  wine "$csc" "${flags[@]}" -out:"$(winepath -w "$out")" "${refs[@]}" "$@"
}

photos=()
for photo in "$here"/skies/*.jpg; do photos+=("-resource:$(winepath -w "$photo" | tr -d '\r'),$(basename "$photo")"); done

compile "$dist/MoreSledders/MoreSledders.dll" -debug:portable "${libs[@]}" "${photos[@]}" "${sources[@]}"
cp "$here"/lib/*.dll "$dist/MoreSledders/core/"
cp "$here"/lib/licences/*.txt "$dist/MoreSledders/licences/"
cp "$here"/lib/doorstop/* "$dist/Doorstop/"

if [ -n "$melon" ]; then
  mkdir -p "$dist/MelonLoader"
  compile "$dist/MelonLoader/MoreSledders.Melon.dll" -r:"$(winepath -w "$melon")" "$(winepath -w "$here/melon/Starter.cs")"
else
  echo "Left out the MelonLoader version. Set MELONLOADER to MelonLoader.dll to build it."
fi

if [ "${1:-}" != "--no-example" ]; then
  compile "$dist/ExampleMod.dll" -r:"$(winepath -w "$dist/MoreSledders/MoreSledders.dll")" "$(winepath -w "$here/examples/ExampleMod/ExampleMod.cs")"
fi
echo "built $dist"
