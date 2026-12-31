# More Sledders

A mod menu for [Sledders](https://store.steampowered.com/app/2486740/Sledders/). Fly your sled, change how it rides, teleport around the map, spawn things, race your own ghost, take photos. It opens inside the game and works from the keyboard or a PS4 controller.

It is new. Playing it turned up [32 problems](docs/fix-list.md), most of them have been worked on, and the menu has been redone since. The game with the mod in it has only been run on Linux so far. If you try it on Windows, [say how it went](https://github.com/ripoutis/more-sledders/issues).

## Install

Close Sledders first.

**Windows:** right click the Start button, open Terminal or PowerShell, paste this and press Enter.

```powershell
irm https://raw.githubusercontent.com/ripoutis/more-sledders/main/install.ps1 | iex
```

**Linux:** paste this in a terminal.

```bash
curl -fsSL https://raw.githubusercontent.com/ripoutis/more-sledders/main/install.sh | bash
```

Then start Sledders and press Insert.

The command finds the game in your Steam libraries, puts the mod in its folder and touches none of the game's own files. On Linux it also gives Proton the one setting the mod needs, so there are no launch options to fill in. If you have never started Sledders on that computer, start it once first.

### Update or remove

The mod updates itself. When the game starts it asks GitHub for a newer version, downloads it and tells you. You have it the next time you start Sledders. What changed is under What's new in Setup and in the [changelog](CHANGELOG.md). You can turn this off in Setup and press Look for updates there instead.

Versions before 2.2.0 don't do it by themselves yet. Open the menu, press U and restart Sledders once.

Running the install command again also gets the newest version, and it is how you remove the mod. Your settings survive both.

### Playing without the mod

On Linux you get two entries in your app menu, Sledders (Modded) and Sledders (Vanilla). Starting from Steam uses whichever you picked last.

On Windows, open `doorstop_config.ini` in the game folder and change `enabled = true` to `false`.

### Other mod loaders

With MelonLoader installed, the same command sets More Sledders up as a MelonLoader mod and leaves MelonLoader alone. Tested with MelonLoader 0.7.5 under Proton. The two app menu entries are not made then.

BepInEx is not supported. The command stops without changing anything when it finds BepInEx or a loader it does not know.

### Blocked accounts

I can block a Steam account from the mod. When the game starts, and every two minutes while it runs, the mod downloads [blocked.txt](blocked.txt) and looks for your Steam ID in it on your own computer. If you are on it, or the account your copy of the game is shared from is, you get a message with the reason and a button that removes the mod. Sledders itself keeps working. Without internet the mod still starts for a week after its last look at the list.

### Player count

While you play, the mod tells a small server of mine that you use it: your Steam ID and the mod version, when the game starts and every five minutes. I see who has the mod, how often they started it and when they first and last played. It is on a list only I can open, and I use it to count players and to block people who ruin sessions. Your IP address is not saved. Turn off "Count me as a player" in Setup and it sends nothing. [Ask me](https://github.com/ripoutis/more-sledders/issues) if you want to be taken off the list.

### By hand

Download `MoreSledders.zip` from the [latest release](https://github.com/ripoutis/more-sledders/releases/latest). Put the `MoreSledders` folder and both files from `Doorstop` next to `Sledders.exe`. With MelonLoader, leave `Doorstop` out and put `MelonLoader/MoreSledders.Melon.dll` in the game's `Mods` folder instead. On Linux without the command, the launch options have to be `WINEDLLOVERRIDES="winhttp=n,b" %command%`.

To find the game folder, right click Sledders in Steam > Manage > Browse local files.

## If the menu does not open

| What you see | What to check |
| --- | --- |
| A message that More Sledders could not start | It says what went wrong and where `startup-error.txt` is |
| "Sledders was not found" | The game is not in a Steam library on this computer. Set `SLEDDERS_DIR` to the folder with `Sledders.exe` and run the command again |
| Nothing happens on Insert and there is no `MoreSledders/Logs` folder | The loader did not start. Run the install command again. If `winhttp.dll` keeps disappearing from the game folder, your antivirus takes it |
| There is a `latest.log` in `MoreSledders/Logs` but no menu | Search it for `Error` |
| Some things stopped working after a game update | Setup > Off in this version of Sledders lists what the mod could not find. It is made for Steam build 27505697 |

## Photo

The Galaxy sky is [The Milky Way panorama](https://www.eso.org/public/images/eso0932a/) by ESO/S. Brunier, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). It is turned, made smaller and fades into the haze at the horizon.

## More

- [Using the menu, all keys, resetting](docs/using.md)
- [What each tab does](docs/tabs.md)
- [Console commands](docs/console.md)
- [Writing your own mods for it](docs/writing-mods.md)
- [Building from source](docs/building.md)
- [Fix list](docs/fix-list.md)
- [Changelog](CHANGELOG.md)

More Sledders is not made by or connected to Hanki Games.
