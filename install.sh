#!/usr/bin/env bash
set -euo pipefail

app=2486740
package="${MORESLEDDERS_PACKAGE:-https://github.com/ripoutis/more-sledders/releases/latest/download/MoreSledders.tar.gz}"
command="$HOME/.local/bin/more-sledders"
shortcuts="$HOME/.local/share/applications"
section='[Software\\Wine\\AppDefaults\\Sledders.exe\\DllOverrides]'
quiet=1
work=
staged=()

message() {
  echo "$1"
  if [ "$quiet" = 0 ] && command -v notify-send >/dev/null; then notify-send -i "steam_icon_$app" Sledders "$1" || true; fi
}

stop() {
  message "$1" >&2
  exit 1
}

short() { echo "${1/#"$HOME"/\~}"; }

find_game() {
  if [ -n "${SLEDDERS_DIR:-}" ]; then
    [ -f "$SLEDDERS_DIR/Sledders.exe" ] || stop "Sledders.exe is not in $SLEDDERS_DIR."
    game="$(cd "$SLEDDERS_DIR" && pwd)"
    library="$(dirname "$(dirname "$(dirname "$game")")")"
    return
  fi
  local steam folder
  for steam in "$HOME/.local/share/Steam" "$HOME/.steam/steam" "$HOME/.steam/root" \
    "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" "$HOME/snap/steam/common/.local/share/Steam"; do
    [ -f "$steam/steamapps/libraryfolders.vdf" ] || continue
    while IFS= read -r library; do
      [ -f "$library/steamapps/appmanifest_$app.acf" ] || continue
      folder="$(sed -n -E 's/^[[:space:]]*"installdir"[[:space:]]*"(.*)".*/\1/p' "$library/steamapps/appmanifest_$app.acf")"
      game="$library/steamapps/common/$folder"
      [ ! -f "$game/Sledders.exe" ] || return 0
    done < <(echo "$steam"; sed -n -E 's/^[[:space:]]*"path"[[:space:]]*"(.*)".*/\1/p' "$steam/steamapps/libraryfolders.vdf")
  done
  stop "Sledders was not found in your Steam libraries. Install it from Steam first. If it is somewhere else, set SLEDDERS_DIR to the folder with Sledders.exe."
}

target() {
  [ ! -f "$cfg" ] || sed -n -E 's/^target_assembly *= *//p' "$cfg" | tr -d '\r' | head -n 1
}

loader() {
  local dll starts
  for dll in version.dll winhttp.dll; do
    if [ -f "$game/$dll" ] && grep -qa MelonLoader "$game/$dll"; then
      echo MelonLoader
      return
    fi
  done
  starts="$(target)"
  if [ ! -f "$game/winhttp.dll" ]; then
    echo none
  elif ! grep -qa Doorstop.Entrypoint "$game/winhttp.dll"; then
    echo unknown
  elif [[ "$starts" == MoreSledders\\* ]]; then
    echo ours
  elif [[ "$starts" == Sleep\\* || "$starts" == MegaCheats\\* ]]; then
    echo older
  elif [ -n "$starts" ] && [ -f "$game/${starts//\\//}" ]; then
    echo other
  else
    echo none
  fi
}

installed() {
  [ -f "$mod/MoreSledders.dll" ] || return 0
  if [ -f "$mod/version.txt" ]; then cat "$mod/version.txt"; else echo "(old build)"; fi
}

game_pids() {
  local pid
  for pid in $(pgrep -f 'Sledders\.exe' || true); do
    [[ "$(cat "/proc/$pid/comm" 2>/dev/null)" != Sledders* ]] || echo "$pid"
  done
}

proton_busy() {
  local pid
  for pid in $(pgrep -x wineserver || true); do
    ! grep -qaF "compatdata/$app/pfx" "/proc/$pid/environ" 2>/dev/null || return 0
  done
  return 1
}

closed() {
  [ -z "$(game_pids)" ] || stop "Sledders is running. Close it and run this again."
  proton_busy || return 0
  echo "Waiting for Proton to finish closing Sledders"
  local i
  for i in {1..40}; do
    sleep 0.5
    proton_busy || return 0
  done
  stop "Proton is still busy with Sledders. Wait until Steam says the game has stopped, then run this again."
}

override() {
  [ -f "$registry" ] || return 1
  section="$section" line="$1" now="$(date +%s)" LC_ALL=C awk '
    function add() { if (waiting && ENVIRON["line"] != "") print ENVIRON["line"]; waiting = 0 }
    /^\[/ { add(); inside = index($0, ENVIRON["section"]) == 1; if (inside) waiting = found = 1; print; next }
    inside && index($0, "\"winhttp\"=") == 1 { next }
    inside && /^#/ { print; next }
    { add(); print }
    END { add(); if (!found && ENVIRON["line"] != "") printf "\n%s %s\n%s\n", ENVIRON["section"], ENVIRON["now"], ENVIRON["line"] }
  ' "$registry" > "$registry.new"
  chmod --reference="$registry" "$registry.new"
  mv "$registry.new" "$registry"
}

leave() {
  local file
  [ -z "$work" ] || rm -rf "$work"
  [ ${#staged[@]} -gt 0 ] || return 0
  for file in "${staged[@]}"; do rm -f "$file.new"; done
  echo "The new files could not be copied to $game. The reason is above. What was there before is untouched." >&2
}

stage() {
  mkdir -p "$(dirname "$2")"
  staged+=("$2")
  cp "$1" "$2.new"
}

shortcut() {
  printf '[Desktop Entry]\nType=Application\nName=%s\nComment=%s\nExec="%s" %s\nIcon=steam_icon_%s\nTerminal=false\nCategories=Game;\nStartupNotify=false\n' \
    "$2" "$3" "$command" "$1" "$app" > "$shortcuts/sledders-$1.desktop"
}

install() {
  local found before version file
  found="$(loader)"
  case "$found" in
    other) stop "Another mod loader is installed: doorstop_config.ini in the game folder starts $(target). Nothing was changed. Remove that loader first if you want More Sledders instead." ;;
    unknown) stop "There is already a winhttp.dll in $(short "$game") that belongs to something else. Nothing was changed." ;;
  esac
  closed
  before="$(installed)"
  trap leave EXIT
  work="$(mktemp -d)"
  echo "Downloading More Sledders"
  curl -fsSL --retry 2 -o "$work/package.tar.gz" "$package" || stop "The download did not work. Check your internet connection and run this again."
  tar -xzf "$work/package.tar.gz" -C "$work" 2>/dev/null || stop "The download arrived damaged. Run this again."
  version="$(cat "$work/MoreSledders/version.txt")"

  while IFS= read -r file; do stage "$work/MoreSledders/$file" "$mod/$file"; done < <(cd "$work/MoreSledders" && find . -type f -printf '%P\n')
  if [ "$found" = MelonLoader ]; then
    stage "$work/MelonLoader/MoreSledders.Melon.dll" "$starter"
  else
    stage "$work/Doorstop/winhttp.dll" "$game/winhttp.dll"
    stage "$work/Doorstop/doorstop_config.ini" "$cfg"
  fi
  mkdir -p "$mod/Mods" "$(dirname "$command")" "$shortcuts"
  for file in "${staged[@]}"; do mv -f "$file.new" "$file"; done
  staged=()
  cp "$work/install.sh" "$command.new"
  chmod +x "$command.new"
  mv -f "$command.new" "$command"

  if [ -z "$before" ]; then
    echo "Installed More Sledders $version in $(short "$game")."
  elif [ "$before" = "$version" ]; then
    echo "You already had $version, so it was installed again. Your settings are untouched."
  else
    echo "More Sledders is now $version, it was $before. Your settings are untouched."
  fi
  if [ "$found" = MelonLoader ]; then
    echo "It runs through the MelonLoader you already have."
  else
    shortcut modded "Sledders (Modded)" "Start Sledders with More Sledders"
    shortcut vanilla "Sledders (Vanilla)" "Start Sledders with no mods"
    if ! override '"winhttp"="native,builtin"'; then
      echo "One more step: start Sledders once from Steam, close it, and run this again. Proton makes its files on the first start, and the mod needs a setting in them."
      return
    fi
  fi
  echo "Start Sledders and press Insert."
}

remove() {
  [ -n "$(installed)" ] || [ -f "$starter" ] || [ -f "$command" ] || stop "More Sledders is not installed in $(short "$game")."
  closed
  case "$(loader)" in
    ours)
      rm -f "$game/winhttp.dll" "$cfg"
      override "" || true
      ;;
    none) override "" || true ;;
  esac
  rm -f "$starter" "$command" "$shortcuts/sledders-modded.desktop" "$shortcuts/sledders-vanilla.desktop"
  rm -rf "$mod"/{core,licences,ExampleMod,Logs} "$mod"/{MoreSledders.dll,MoreSledders.pdb,version.txt,CHANGELOG.md} "$mod"/*.old
  rmdir "$mod/Mods" "$mod" 2>/dev/null || true
  echo "More Sledders is gone."
  [ ! -d "$mod" ] || echo "Your settings, photos and other mods are still in $(short "$mod"). Delete that folder if you don't want them."
}

launch() {
  local on=true mode="with More Sledders" log="$mod/Logs/latest.log" start i
  quiet=0
  [ "$1" = modded ] || { on=false; mode="without mods"; }
  [ "$(loader)" = ours ] || stop "More Sledders is not set up in the game folder. Run the install command again."
  if [ -n "$(game_pids)" ]; then
    if grep -qE "^enabled *= *$on" "$cfg"; then
      message "Sledders is already running $mode."
      return
    fi
    message "Closing Sledders to start it $mode."
    kill $(game_pids) 2>/dev/null || true
    for i in {1..100}; do
      [ -n "$(game_pids)" ] || break
      sleep 0.1
    done
    [ -z "$(game_pids)" ] || kill -KILL $(game_pids) 2>/dev/null || true
    sleep 2
  fi
  sed -i -E "s/^enabled *=.*/enabled = $on/" "$cfg"
  start="$(date +%s)"
  if command -v steam >/dev/null; then
    steam -applaunch "$app" >/dev/null 2>&1 &
  else
    xdg-open "steam://rungameid/$app" >/dev/null 2>&1 &
  fi
  [ "$on" = true ] || return 0
  for i in {1..240}; do
    sleep 0.5
    if [ ! -f "$log" ] || [ "$(stat -c %Y "$log")" -lt "$start" ]; then continue; fi
    if grep -q 'Ready\.' "$log"; then
      message "More Sledders is loaded. Press Insert in the game."
      return
    fi
    ! grep -q 'Stopped while' "$log" || stop "More Sledders could not start. The reason is in $log"
  done
  stop "Sledders started, but More Sledders did not. Run the install command again."
}

main() {
  [ "$(uname)" = Linux ] || stop "This command is for Linux. The one for Windows is on https://github.com/ripoutis/more-sledders"
  [ -z "${SUDO_USER:-}" ] || stop "Run this without sudo. The game belongs to your own account."
  find_game
  mod="$game/MoreSledders"
  cfg="$game/doorstop_config.ini"
  starter="$game/Mods/MoreSledders.Melon.dll"
  registry="$library/steamapps/compatdata/$app/pfx/user.reg"
  local answer=
  case "${1:-}" in
    modded | vanilla) launch "$1" ;;
    remove) remove ;;
    update) install ;;
    "")
      if [ -n "$(installed)" ] && (: < /dev/tty) 2>/dev/null; then
        printf 'More Sledders %s is installed. Press Enter to get the newest version, or type r to remove it: ' "$(installed)"
        read -r answer < /dev/tty
      fi
      if [[ "$answer" == [rR]* ]]; then remove; else install; fi
      ;;
    *) stop "Use it with nothing after it, or with update, remove, modded or vanilla." ;;
  esac
}

main "$@"
