# Installing

The commands are in the [README](../README.md#install).

## Update or remove

The mod updates itself. When the game starts it asks GitHub for a newer version, downloads it and tells you. You have it the next time you start Sledders. What changed is under What's new in Setup and in the [changelog](../CHANGELOG.md). You can turn this off in Setup and press Look for updates there instead.

Versions before 2.2.0 don't do it by themselves yet. Open the menu, press U and restart Sledders once.

Running the install command again also gets the newest version, and it is how you remove the mod. Your settings survive both.

## Playing without the mod

On Linux you get two entries in your app menu, Sledders (Modded) and Sledders (Vanilla). Starting from Steam uses whichever you picked last.

On Windows, open `doorstop_config.ini` in the game folder and change `enabled = true` to `false`.

## Other mod loaders

With MelonLoader installed, the same command sets More Sledders up as a MelonLoader mod and leaves MelonLoader alone. Tested with MelonLoader 0.7.5 under Proton. The two app menu entries are not made then.

BepInEx is not supported. The command stops without changing anything when it finds BepInEx or a loader it does not know.

## By hand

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
