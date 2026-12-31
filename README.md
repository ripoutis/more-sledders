# More Sledders

A mod menu for [Sledders](https://store.steampowered.com/app/2486740/Sledders/). Fly your sled, change how it rides, teleport around the map, spawn things, race your own ghost, take photos. It opens inside the game and works from the keyboard or a PS4 controller.

It works, but it is not ready for other people yet. There are [32 known problems](docs/fix-list.md), and it has never been run on a real Windows PC.

## Install

There is no download yet. For now you need the `MoreSledders` folder from someone who has [built it](docs/building.md).

Both systems need Doorstop, the small loader that starts the mod with the game. Get [doorstop_win_release_4.5.0.zip](https://github.com/NeighTools/UnityDoorstop/releases/tag/v4.5.0) and use the files in its `x64` folder. Linux uses the Windows file too, since the game runs through Proton.

If you already have BepInEx or MelonLoader in the game folder, stop here. Running two loaders has not been tried.

### Windows

| Status | Not tested on a real PC |
| --- | --- |
| You need | Sledders on Steam, Doorstop 4.5.0, the `MoreSledders` folder |
| Game folder | `C:\Program Files (x86)\Steam\steamapps\common\Sledders`, or right click the game in Steam > Manage > Browse local files |
| Settings | `MoreSledders\Config` in the game folder |
| Log | `MoreSledders\Logs\latest.log` in the game folder |

1. Close the game.
2. Put `winhttp.dll` and `doorstop_config.ini` from the Doorstop zip next to `Sledders.exe`.
3. Put the `MoreSledders` folder next to `Sledders.exe` too.
4. Open `doorstop_config.ini` and change the `target_assembly` line to `target_assembly=MoreSledders\MoreSledders.dll`.
5. Start the game from Steam and press Insert.

To update, replace `MoreSledders.dll` and the `core` folder. Your settings stay.

To remove it, delete `winhttp.dll`, `doorstop_config.ini` and the `MoreSledders` folder.

### Linux

| Status | Runs on CachyOS with Proton Experimental |
| --- | --- |
| You need | Sledders on Steam, Doorstop 4.5.0, this repo |
| Game folder | `~/.local/share/Steam/steamapps/common/Sledders`. Somewhere else? Set `SLEDDERS_DIR` to it |
| Settings | `MoreSledders/Config` in the game folder |
| Log | `MoreSledders/Logs/latest.log` in the game folder |

1. Close the game.
2. Put `winhttp.dll` and `doorstop_config.ini` from the Doorstop zip next to `Sledders.exe`.
3. Run `linux/install.sh`. It copies the mod in and builds it first if there is no build.
4. If it asks you to, add `WINEDLLOVERRIDES="winhttp=n,b" %command%` to the launch options in Steam.
5. Start Sledders (Modded) from your app menu and press Insert in the game.

Sledders (Vanilla) in the app menu starts the game without the mod. Starting from Steam uses whichever you picked last.

To update, pull the repo, run `./build.sh` and then `linux/install.sh`. Your settings stay.

To remove it, run `linux/uninstall.sh`. It puts `doorstop_config.ini` back and leaves your settings in place.

## If the menu does not open

| What you see | What to check |
| --- | --- |
| Nothing happens on Insert and there is no `Logs` folder | Doorstop did not start the mod. Check that `winhttp.dll` is next to `Sledders.exe` and that `target_assembly` is right. On Linux, check the launch options too |
| There is a `latest.log` but no menu | Search it for `Error` |
| It stopped working after a game update | The mod is tied to one version of the game, Steam build 27505697 right now |

## More

- [Using the menu, all keys, resetting](docs/using.md)
- [What each tab does](docs/tabs.md)
- [Console commands](docs/console.md)
- [Writing your own mods for it](docs/writing-mods.md)
- [Building from source](docs/building.md)
- [Fix list](docs/fix-list.md)

More Sledders is not made by or connected to Hanki Games.
