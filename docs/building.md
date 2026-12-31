# Building

You need Linux, Wine with wine-mono 11.3.0, and Sledders installed. The build uses the C# compiler that comes with wine-mono, so there is no .NET SDK to install. It also reads the game's own DLLs, which is why it cannot be built without the game.

```
./build.sh
```

The result is `dist`:

| In `dist` | Goes |
| --- | --- |
| `MoreSledders` | In the game folder, next to `Sledders.exe` |
| `Doorstop` | Both files next to `Sledders.exe`, unless you use MelonLoader |
| `MelonLoader` | Its DLL in the game's `Mods` folder. Only made when you set `MELONLOADER` |
| `ExampleMod.dll` | In `MoreSledders/Mods` if you want to try the example |

| Variable | Set it when |
| --- | --- |
| `SLEDDERS_DIR` | The game is not in `~/.local/share/Steam/steamapps/common/Sledders` |
| `CSC` | `csc.exe` is not in `/usr/share/wine/mono/wine-mono-11.3.0` |
| `MELONLOADER` | You want the MelonLoader version too. Point it at `MelonLoader/net472/MelonLoader.dll` from [their release](https://github.com/LavaGang/MelonLoader/releases) |
| `WINEPREFIX` | You want to reuse a Wine folder instead of making `.wine` here |

## Releasing an update

```
./release.sh 2.1.1 "What changed" "Another thing that changed"
```

That sets the version, adds the lines to `CHANGELOG.md`, builds, shows what is about to go out, and after Enter commits everything, pushes it and makes the release on GitHub. Everyone's game offers it the next time it starts. If you already wrote a section for that version in `CHANGELOG.md`, leave the lines out.

`install.sh` and `install.ps1` are read straight from `main`, so a change to them is live as soon as it is pushed. GitHub runs `install.ps1` in Windows PowerShell against a pretend game folder on every change to it.

## Trying it before you release it

Without a version, `./release.sh` only packs `MoreSledders.tar.gz` for the Linux command and `MoreSledders.zip` for Windows and the updater. It downloads MelonLoader 0.7.5 once, to build against. To install what you just packed:

```
MORESLEDDERS_PACKAGE=file://$PWD/dist/MoreSledders.tar.gz ./install.sh
```

To try the updater without a release, start the game with `MORESLEDDERS_UPDATES` set to the address of a file that looks like [GitHub's list of releases](https://api.github.com/repos/ripoutis/more-sledders/releases).

## Blocking someone

`offend.sh` puts a Steam account on `blocked.txt` or takes it off, and pushes that to `main`. It needs write access to the repo.

```
./offend.sh add https://steamcommunity.com/id/someone "Why, they get to read this"
./offend.sh remove https://steamcommunity.com/id/someone
./offend.sh list
```

It also takes a friend code or a 17 digit Steam ID. `src/Offend.cs` is the part in the game.

## What is where

| Folder | Has |
| --- | --- |
| `src` | The loader, settings and input |
| `src/UI` | The menu, the favourites wheel and all drawing |
| `src/Cheats` | One file or more per tab |
| `src/Console` | The console and its commands |
| `src/Game` | Everything that reaches into the game |
| `lib` | Harmony 2.9.0, Mono.Cecil 0.10.4, MonoMod 22.1.29 |
| `lib/doorstop` | The 64-bit `winhttp.dll` from Doorstop 4.5.0 and the config it starts with |
| `lib/licences` | Licences of everything in `lib`. They are copied into the build |
| `skies` | Sky photos, built into the DLL |
| `melon` | The small MelonLoader mod that starts More Sledders |
| `examples` | A small mod to copy from |

`install.sh` is also the `more-sledders` command it leaves in `~/.local/bin`, with `update`, `remove`, `modded` and `vanilla`. The app menu entries use the last two.

## After a game update

The game's code is scrambled with Beebyte, so the names it uses only fit one version of it, Steam build 27505697 right now. They are checked at startup against the list in `src/Game/GameNames.cs`. What is missing goes in the log as `Game version` and shows in Setup under "Off in this version of Sledders".

## Files it makes in the game folder

Everything is inside `MoreSledders`: `Config` has one settings file per tab plus binds, saved spots and ghost routes, `Logs/latest.log` is the log, `Logs/startup-error.txt` is there if the last start failed, `Shots` has your photos, and `Mods` is for other people's mods. On the first start it copies settings and mods from an older `Sleep` or `MegaCheats` folder and leaves the old folder alone.
