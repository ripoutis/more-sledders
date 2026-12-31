#!/usr/bin/env bash
set -euo pipefail
game="${SLEDDERS_DIR:-$HOME/.local/share/Steam/steamapps/common/Sledders}"
cfg="$game/doorstop_config.ini"
if [ -f "$cfg.before-moresledders" ]; then
  mv "$cfg.before-moresledders" "$cfg"
  echo "doorstop_config.ini is back to what it was before More Sledders."
else
  sed -i -E 's#^enabled *=.*#enabled = false#' "$cfg"
  echo "Doorstop is turned off."
fi
echo "Your settings, mods and photos are still in $game/MoreSledders. Delete that folder if you don't want them."
