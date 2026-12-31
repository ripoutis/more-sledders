#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
repo="$(dirname "$here")"
game="${SLEDDERS_DIR:-$HOME/.local/share/Steam/steamapps/common/Sledders}"
cfg="$game/doorstop_config.ini"
mod="$game/MoreSledders"

[ -f "$game/Sledders.exe" ] || { echo "Sledders is not in $game. Set SLEDDERS_DIR to the folder with Sledders.exe."; exit 1; }
for f in winhttp.dll doorstop_config.ini; do
  [ -f "$game/$f" ] || { echo "$f is missing from $game. The README says where to get it."; exit 1; }
done
[ -f "$repo/dist/MoreSledders/MoreSledders.dll" ] || "$repo/build.sh"

mkdir -p "$mod/core" "$mod/Mods" "$mod/ExampleMod"
put() { cp "$1" "$2.new" && mv -f "$2.new" "$2"; }
put "$repo/dist/MoreSledders/MoreSledders.dll" "$mod/MoreSledders.dll"
[ -f "$repo/dist/MoreSledders/MoreSledders.pdb" ] && put "$repo/dist/MoreSledders/MoreSledders.pdb" "$mod/MoreSledders.pdb"
for f in "$repo/dist/MoreSledders/core/"*.dll; do put "$f" "$mod/core/$(basename "$f")"; done
cp "$repo/examples/ExampleMod/ExampleMod.cs" "$mod/ExampleMod/"
[ -f "$repo/dist/ExampleMod.dll" ] && cp "$repo/dist/ExampleMod.dll" "$mod/ExampleMod/"

[ -f "$cfg.before-moresledders" ] || cp "$cfg" "$cfg.before-moresledders"
sed -i -E 's#^target_assembly *=.*#target_assembly=MoreSledders\\MoreSledders.dll#; s#^enabled *=.*#enabled = true#' "$cfg"

registry="$HOME/.local/share/Steam/steamapps/compatdata/2486740/pfx/user.reg"
if ! grep -qs '"winhttp"="native,builtin"' "$registry"; then
  echo "Add this to the Sledders launch options in Steam: WINEDLLOVERRIDES=\"winhttp=n,b\" %command%"
fi

apps="$HOME/.local/share/applications"
mkdir -p "$HOME/.local/bin" "$apps"
ln -sf "$here/sledders-mode" "$HOME/.local/bin/sledders-mode"
shortcut() {
  printf '[Desktop Entry]\nType=Application\nName=%s\nComment=%s\nExec=%s %s\nIcon=steam_icon_2486740\nTerminal=false\nCategories=Game;\nStartupNotify=false\n' \
    "$2" "$3" "$HOME/.local/bin/sledders-mode" "$1" > "$apps/sledders-$1.desktop"
}
shortcut modded "Sledders (Modded)" "Start Sledders with More Sledders"
shortcut vanilla "Sledders (Vanilla)" "Start Sledders with no mods loaded"
echo "Installed in $mod. Start Sledders (Modded) from the app menu and press Insert in game."
