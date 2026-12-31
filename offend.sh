#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
list=blocked.txt

stop() { echo "$1" >&2; exit 1; }

usage() {
  stop 'Use it like this:
  ./offend.sh add <who> "why, they get to read this"
  ./offend.sh remove <who>
  ./offend.sh list
<who> is a link to a Steam profile, a friend code or a 17 digit Steam ID.'
}

profile() { curl -fsSL --max-time 20 "https://steamcommunity.com/$1?xml=1"; }

account() {
  local who="${1%%\?*}" id=
  who="${who%/}"
  case "$who" in
    *steamcommunity.com/profiles/*) id="${who##*/profiles/}"; id="${id%%/*}" ;;
    *steamcommunity.com/id/*)
      who="${who##*/id/}"
      who="${who%%/*}"
      [[ "$who" =~ ^[A-Za-z0-9_-]+$ ]] || stop "$1 is not a Steam profile."
      id="$(profile "id/$who" | sed -n -E 's:.*<steamID64>([0-9]+)</steamID64>.*:\1:p')" || stop "Steam did not answer. Try again in a moment."
      ;;
    *) id="$who" ;;
  esac
  if [[ "$id" =~ ^[1-9][0-9]{0,9}$ ]]; then id=$((76561197960265728 + id)); fi
  [[ "$id" =~ ^7656119[0-9]{10}$ ]] || stop "$1 is not a Steam profile, friend code or Steam ID."
  echo "$id"
}

name() {
  local found
  found="$(profile "profiles/$1" 2>/dev/null | sed -n -E 's:.*<steamID><!\[CDATA\[(.*)\]\]></steamID>.*:\1:p' | tr -d '[:cntrl:]')" || true
  echo "${found:-no name found}"
}

fresh() {
  [ "$(git branch --show-current)" = main ] || stop "Switch to main first."
  git fetch -q origin main
  git merge -q --ff-only origin/main || stop "Your copy and GitHub have both changed. Run git pull first."
  [ -z "$(git log origin/main..HEAD --oneline)" ] || stop "You have commits that are not on GitHub yet. Push them first."
}

publish() {
  if [ -t 0 ]; then read -rp "Press Enter to do it, or Ctrl+C to stop. "; fi
  mv "$list.new" "$list"
  git add "$list"
  git commit -qm "Update the block list" -- "$list"
  git push -q origin main && return
  git reset -q --soft HEAD~1
  git restore --staged --worktree "$list"
  stop "GitHub did not take it, so nothing changed. Try again in a moment."
}

others() { ID="$1" awk '$1 != ENVIRON["ID"]' "$list" > "$list.new"; }

trap 'rm -f "$list.new"' EXIT

case "${1:-}" in
  add)
    [ $# = 3 ] || usage
    why="$(tr -s '[:space:]' ' ' <<< "$3" | sed 's/^ //; s/ $//')"
    [ "${#why}" -le 120 ] || stop "Keep the reason under 120 characters. This one has ${#why}."
    id="$(account "$2")"
    ! grep -qs "\"$id\"" "$HOME/.local/share/Steam/config/loginusers.vdf" || stop "$id is your own account."
    fresh
    others "$id"
    echo "$id $why" >> "$list.new"
    if cmp -s "$list" "$list.new"; then echo "$id is already blocked for that."; exit; fi
    echo "Block $(name "$id"), $id: $why"
    publish
    echo "Blocked. Someone who is playing right now notices within about 7 minutes, everyone else the next time they start Sledders."
    ;;
  remove)
    [ $# = 2 ] || usage
    id="$(account "$2")"
    fresh
    grep -q "^$id " "$list" || stop "$id is not on the list."
    others "$id"
    echo "Unblock $(name "$id"), $id"
    publish
    echo "Unblocked. It can take 5 minutes before GitHub hands out the new list."
    ;;
  list)
    [ -s "$list" ] || { echo "Nobody is blocked."; exit; }
    while read -r id why; do echo "$id  $(name "$id"): $why"; done < "$list"
    ;;
  *) usage ;;
esac
