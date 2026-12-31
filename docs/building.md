# Building

You need Linux, Wine with wine-mono 11.3.0, and Sledders installed. The build uses the C# compiler that comes with wine-mono, so there is no .NET SDK to install. It also reads the game's own DLLs, which is why it cannot be built without the game.

```
./build.sh
```

The result is `dist/MoreSledders`. That folder goes in the game folder, next to `Sledders.exe`.

| Variable | Set it when |
| --- | --- |
| `SLEDDERS_DIR` | The game is not in `~/.local/share/Steam/steamapps/common/Sledders` |
| `CSC` | `csc.exe` is not in `/usr/share/wine/mono/wine-mono-11.3.0` |
| `WINEPREFIX` | You want to reuse a Wine folder instead of making `.wine` here |

## What is where

| Folder | Has |
| --- | --- |
| `src` | The loader, settings and input |
| `src/UI` | The menu, the favourites wheel and all drawing |
| `src/Cheats` | One file or more per tab |
| `src/Console` | The console and its commands |
| `src/Game` | Everything that reaches into the game |
| `lib` | Harmony 2.9.0, Mono.Cecil 0.10.4, MonoMod 22.1.29 |
| `examples` | A small mod to copy from |
| `linux` | Install, uninstall and the modded / vanilla switch |

## After a game update

The game's code is scrambled with Beebyte, so the names in `src/Game` and `src/Cheats/ServerNet.cs` only fit one version of it, Steam build 27505697 right now. When something stops working after an update, look there first.

## Files it makes in the game folder

Everything is inside `MoreSledders`: `Config` has one settings file per tab plus binds, saved spots and ghost routes, `Logs/latest.log` is the log, `Shots` has your photos, and `Mods` is for other people's mods. On the first start it copies settings and mods from an older `Sleep` or `MegaCheats` folder and leaves the old folder alone.
