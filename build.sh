#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
game="${SLEDDERS_DIR:-$HOME/.local/share/Steam/steamapps/common/Sledders}"
managed="$game/Sledders_Data/Managed"
csc="${CSC:-/usr/share/wine/mono/wine-mono-11.3.0/lib/mono/msbuild/Current/bin/Roslyn/csc.exe}"
export WINEPREFIX="${WINEPREFIX:-$here/.wine}"
export WINEDEBUG=-all
mkdir -p "$here/dist/MoreSledders/core" "$here/dist/MoreSledders/Mods" "$here/.wine"

refs=()
for dll in mscorlib netstandard System System.Core UnityEngine UnityEngine.CoreModule UnityEngine.IMGUIModule UnityEngine.UIModule \
  UnityEngine.PhysicsModule UnityEngine.ParticleSystemModule UnityEngine.TerrainModule UnityEngine.TerrainPhysicsModule UnityEngine.TextRenderingModule \
  UnityEngine.InputModule Unity.InputSystem Unity.RenderPipelines.Core.Runtime Unity.RenderPipelines.Universal.Runtime; do
  refs+=("-r:$(winepath -w "$managed/$dll.dll")")
done
for dll in 0Harmony Mono.Cecil; do
  refs+=("-r:$(winepath -w "$here/lib/$dll.dll")")
done

sources=()
while IFS= read -r f; do sources+=("$(winepath -w "$f")"); done < <(find "$here/src" -name '*.cs' | sort)

wine "$csc" -nologo -nostdlib -noconfig -langversion:9 -optimize+ -debug:portable -nowarn:1701,1702 -target:library \
  -out:"$(winepath -w "$here/dist/MoreSledders/MoreSledders.dll")" "${refs[@]}" "${sources[@]}"

cp "$here"/lib/*.dll "$here/dist/MoreSledders/core/"

if [ "${1:-}" != "--no-example" ]; then
  wine "$csc" -nologo -nostdlib -noconfig -langversion:9 -optimize+ -target:library -nowarn:1701,1702 \
    -out:"$(winepath -w "$here/dist/ExampleMod.dll")" \
    "-r:$(winepath -w "$here/dist/MoreSledders/MoreSledders.dll")" "${refs[@]}" \
    "$(winepath -w "$here/examples/ExampleMod/ExampleMod.cs")"
fi
echo "built $here/dist/MoreSledders"
