#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"

stop() { echo "$1" >&2; exit 1; }

changes() { V="$1" awk '/^## /{on = index($0, "## " ENVIRON["V"] ",") == 1; next} on' CHANGELOG.md | sed -e '/./,$!d'; }

melonloader() {
  local folder="$HOME/.cache/more-sledders" zip
  [ -z "${MELONLOADER:-}" ] || { echo "$MELONLOADER"; return; }
  if [ ! -f "$folder/MelonLoader.dll" ]; then
    echo "Getting MelonLoader 0.7.5 to build against" >&2
    mkdir -p "$folder"
    zip="$folder/MelonLoader.x64.zip"
    curl -fsSL -o "$zip" https://github.com/LavaGang/MelonLoader/releases/download/v0.7.5/MelonLoader.x64.zip
    echo "d9907a43f57b8301e5564273e06c143b2acff10df1dfa3722f07ef7ad628e9fc  $zip" | sha256sum -c --quiet >&2
    bsdtar -xOf "$zip" MelonLoader/net472/MelonLoader.dll > "$folder/MelonLoader.dll.new"
    mv "$folder/MelonLoader.dll.new" "$folder/MelonLoader.dll"
    rm "$zip"
  fi
  echo "$folder/MelonLoader.dll"
}

pack() {
  local made
  rm -rf dist
  MELONLOADER="$(melonloader)" ./build.sh
  made="$(sed -n -E 's/.*const string Version = "(.*)";.*/\1/p' src/Boot.cs)"
  echo "$made" > dist/MoreSledders/version.txt
  mkdir dist/MoreSledders/ExampleMod
  mv dist/ExampleMod.dll dist/MoreSledders/ExampleMod/
  cp examples/ExampleMod/ExampleMod.cs dist/MoreSledders/ExampleMod/
  cp CHANGELOG.md dist/MoreSledders/
  rmdir dist/MoreSledders/Mods
  cp install.sh dist/
  tar -C dist --owner=0 --group=0 --numeric-owner -czf dist/MoreSledders.tar.gz MoreSledders Doorstop MelonLoader install.sh
  bsdtar -C dist --format zip -cf dist/MoreSledders.zip MoreSledders Doorstop MelonLoader
  echo "Made MoreSledders.tar.gz and MoreSledders.zip for $made"
}

if [ $# = 0 ]; then
  pack
  exit
fi

version="$1"
shift
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || stop "Use it like this: ./release.sh 2.1.1 \"What changed\" \"Another thing that changed\""
[ "$(git branch --show-current)" = main ] || stop "Switch to main first."
git fetch -q origin main --tags
[ -z "$(git log HEAD..origin/main --oneline)" ] || stop "GitHub has changes you don't have. Run git pull first."
[ -z "$(git tag -l "v$version")" ] || stop "$version is already out. Pick a higher number."

if [ $# -gt 0 ]; then
  V="$version" D="$(LC_ALL=C date +'%-d %B %Y')" C="$(printf -- '- %s\n' "$@")" awk '
    /^## / && !done { printf "## %s, %s\n\n%s\n\n", ENVIRON["V"], ENVIRON["D"], ENVIRON["C"]; done = 1 }
    { print }' CHANGELOG.md > CHANGELOG.md.new
  mv CHANGELOG.md.new CHANGELOG.md
fi
[ -n "$(changes "$version")" ] || stop "Say what changed: ./release.sh $version \"What changed\""
sed -i -E "s/(const string Version = \").*(\";)/\1$version\2/" src/Boot.cs
sed -i -E "s/^(\| Last updated \| ).*/\1$(LC_ALL=C date +'%-d %B %Y'), version $version |/" README.md
sed -i -E "s/(MelonInfo\(.*\"More Sledders\", \")[^\"]*/\1$version/" melon/Starter.cs
pack

echo
echo "More Sledders $version"
changes "$version"
echo
git add -A
git status --short
if [ -t 0 ]; then read -rp "Press Enter to publish this, or Ctrl+C to stop. "; fi
git diff --cached --quiet || git commit -qm "More Sledders $version" -m "$(changes "$version")"
git push -q origin main
notes="$(changes "$version")

[How to install](https://github.com/ripoutis/more-sledders#installations)"
for try in 1 2 3; do
  if gh release create "v$version" dist/MoreSledders.tar.gz dist/MoreSledders.zip --target main --title "More Sledders $version" --notes "$notes"; then exit; fi
  sleep 5
done
stop "The code is pushed, but GitHub did not take the release. Run ./release.sh $version again."
