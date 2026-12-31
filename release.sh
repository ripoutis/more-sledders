#!/usr/bin/env bash
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
dist="$here/dist"
[ -n "${MELONLOADER:-}" ] || { echo "Set MELONLOADER to MelonLoader.dll first. The download has to work with MelonLoader too."; exit 1; }
rm -rf "$dist"
"$here/build.sh"

sed -n -E 's/.*const string Version = "(.*)";.*/\1/p' "$here/src/Boot.cs" > "$dist/MoreSledders/version.txt"
mkdir "$dist/MoreSledders/ExampleMod"
mv "$dist/ExampleMod.dll" "$dist/MoreSledders/ExampleMod/"
cp "$here/examples/ExampleMod/ExampleMod.cs" "$dist/MoreSledders/ExampleMod/"
rmdir "$dist/MoreSledders/Mods"
cp "$here/install.sh" "$dist/"
cd "$dist"
tar --owner=0 --group=0 --numeric-owner -czf MoreSledders.tar.gz MoreSledders Doorstop MelonLoader install.sh
bsdtar --format zip -cf MoreSledders.zip MoreSledders Doorstop MelonLoader
echo "Made MoreSledders.tar.gz and MoreSledders.zip for $(cat MoreSledders/version.txt)"
