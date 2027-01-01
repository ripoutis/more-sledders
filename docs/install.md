# Installing

The commands are in the [README](../README.md#installations). This is the rest.

## Update or remove

The mod updates itself. When you start the game it checks GitHub, downloads the new version and tells you. You get it the next time you start Sledders. I write down what changed in the [changelog](../CHANGELOG.md), and it's in the menu too, under Setup > What's new. Don't want that? Turn it off in Setup and press Look for updates whenever you feel like it.

Anything older than 2.2.0 doesn't do that yet. Open the menu, press U and restart Sledders once.

Running the install command again also gets you the newest version, and it's how you remove the mod. You keep your settings either way.

## Playing without the mod

On Linux you get two entries in your app menu, Sledders (Modded) and Sledders (Vanilla). Starting from Steam uses whichever you picked last.

On Windows, open `doorstop_config.ini` in the game folder and change `enabled = true` to `false`.

## Other mod loaders

If you have MelonLoader, the same command installs More Sledders as a MelonLoader mod. Tested with MelonLoader 0.7.5 under Proton. You don't get the two app menu entries then.

It doesn't work with BepInEx. If the command finds BepInEx or a loader it doesn't know, it stops and doesn't change anything.

## By hand

Download `MoreSledders.zip` from the [latest release](https://github.com/ripoutis/more-sledders/releases/latest). Put the `MoreSledders` folder and both files from `Doorstop` next to `Sledders.exe`. With MelonLoader, leave `Doorstop` out and put `MelonLoader/MoreSledders.Melon.dll` in the game's `Mods` folder instead. On Linux without the command, the launch options have to be `WINEDLLOVERRIDES="winhttp=n,b" %command%`.

To find the game folder, right click Sledders in Steam > Manage > Browse local files.

## If the menu doesn't open

| What you see | What to check |
| --- | --- |
| A message that More Sledders could not start | Read it, it says what went wrong and where `startup-error.txt` is. Send me that file if you're stuck |
| "Sledders isn't in your Steam libraries" | The game isn't in a Steam library on this computer. Set `SLEDDERS_DIR` to the folder with `Sledders.exe` and run the command again |
| Nothing happens on Insert and there is no `MoreSledders/Logs` folder | The mod never started. Run the install command again. If `winhttp.dll` keeps disappearing from the game folder, your antivirus is eating it |
| There is a `latest.log` in `MoreSledders/Logs` but no menu | Search it for `Error`, or [send it to me](https://github.com/ripoutis/more-sledders/issues/new/choose) |
| Some things stopped working after a game update | Setup > Off in this version of Sledders shows what broke. I made this for Steam build 27505697 |
