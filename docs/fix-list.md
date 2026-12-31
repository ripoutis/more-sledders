# Issues

32 things wrong with More Sledders, found by playing it on 31 December 2026.

Tested on Sledders (Steam build 27505697) under Proton on Linux, 1920x1080, with real key presses, on the map Hills in single player. The mod was still called Sleep 2.0.0 that day, so the screenshots show the old name.

## Where they stand

Changed on 31 December 2026 and tried on Hills, single player, keyboard and mouse, Proton, 1920x1080. "Tried" means the steps below were done again and the problem did not come back. None of them count as fixed until Xyxes has played it. The descriptions further down are from before the changes.

| Number | State |
| --- | --- |
| 1 to 12, 14 to 23 | Changed and tried |
| 13 | Changed and tried. Gravity still sits in two tabs until the new menu is built |
| 24 | Not changed. Waits for a yes on the new menu |
| 25 | Only the double "Pick under crosshair" is gone. Keyboard and controller rows get one page in the new menu |
| 27 | The dots in the banners are gone. Switches, slider bars and long notes wait for the new menu |
| 26 | Changed and tried. Sliders say "Game" when the game decides, and have a small mark at their default |
| 28 | Changed and tried |
| 29, 30 | Changed and tried on Hills only |
| 31 | Changed and tried with a missing file, a damaged file, broken settings and a read-only folder |
| 32 | One command each for Linux and Windows. The Linux one is tried with the real game. The Windows one is only tried on GitHub's Windows machine with a pretend game folder |

The clock in the map's forecast shows the time on your PC when the game's own clock stands still. The game does that without mods too, so it was left alone.

## Menu and keys

### 1. Insert opens the menu but never closes it

Seen in game. 25 of 25 tries in the garage, 6 of 6 while riding, 5 of 5 with "Hold for the favourites wheel" turned off.

- Do: open the menu with Insert, press Insert again.
- Happens: it closes for the length of the tap, about 0.06 s, and is open again when you let go.

### 2. Menu keys also reach the game

Seen in game. Esc 8 of 8, from the Sled, Console and Settings tabs.

- Do: open the menu while riding and close it with Esc.
- Happens: the menu closes and the game's own pause menu opens. Because of number 1, this means there is no way to close the menu from the keyboard and just keep riding. Insert leaks too: on the title screen it counts as "Press Any Button".
- Picture: `shots/02-esc-opens-pause-menu.jpg`

### 3. The menu opens when you let go of the key

Seen in game. It shows up 0.13 to 0.15 s after the key is released.

- Do: press Insert and hold it a little, as you would when tapping a key without thinking.
- Happens: nothing until you let go. It makes a smooth menu feel late.

### 4. The Console tab traps you and is full of noise

Seen in game.

- Do: go to the Console tab and press E for the next tab, as the header says.
- Happens: it types "e" in the command line, four presses give "eeee", and the text stays there. The output is mostly "[Fonts] Found font ..." and warnings from the game itself, and long lines are cut off at the edge.
- Picture: `shots/04-console-keys.jpg`

## Flying

### 5. Holding W flies you into the ground

Seen in game, with "Fly where you look" on, which is the default.

- Do: turn on Fly high up and hold W. Then try it from the ground.
- Happens: with no mouse movement it settles into a 42 degree dive at 23 m/s down. Holding the right mouse button to look up works for about 1.5 s, then the camera is dragged back into the dive. With Shift (88 m/s) the nose bobs between 4 and 47 degrees. From a standstill the camera looks 62 degrees down, so you push into the snow and stay at 0 m/s for the 7 s it was held.
- Picture: `shots/05-fly-in-the-air.jpg`

### 6. Going straight up or down throws the camera into the sky

Seen in game.

- Do: turn on Fly and hold Space. Then hold Ctrl.
- Happens: within about a second the camera swings from looking 61 degrees down to 71 to 83 degrees up, so you see the sled from below against the sky. Then the heading jumps around at random, for example 46, 212, 41, 139, 356. Ctrl does the same towards the ground.
- Picture: `shots/06-fly-camera.jpg` (last frame)

### 7. S, A and D do not go where they point

Seen in game.

- Do: hold S while flying. Then hold D.
- Happens: S turns the sled around about every 0.7 s and it hangs in place at 3 to 5 m/s. D flies a full circle every 2.2 s, and W with D a circle every 3 s.

### 8. Turning on Fly can throw the rider off the sled

Seen in game with NoBail off.

- Do: stand still on the ground with "Never bail" off, turn on Fly, hold W.
- Happens: the rider is off the sled in about 0.6 s and the game shows "Recover" while the empty sled keeps flying.

### 9. The game's controls stay live while you fly

Seen in game.

- Do: fly with W held and watch the rev counter. Then scroll the mouse wheel.
- Happens: the engine sits at 7900 rpm because W is also the throttle. Scrolling changes the saved Fly speed setting (35 became 20) and it stays like that next time.

## Crashes, tricks and gravity

### 10. NoBail does not stop the rider being thrown

Seen in game. With NoBail on the rider came off in 4 of 5 crashes in one round and 1 of 5 in another.

- Do: turn on "Never bail" and land upside down from 3 m, land on the side from 6 m, or ride into trees at 45 or 60 m/s.
- Happens: the rider comes off. It does work for hard landings on the skis: a 60 m drop, a front tumble and a yeet all kept the rider on, and those threw the rider with it off. Turning it on after you have been thrown does not put you back.
- Picture: `shots/10-nobail-crashes.jpg` (nb1 is on, nb0 is off)

### 11. Flips and rolls end at a random angle

Seen in game. With NoBail on, the rider still came off in 3 of 6 tricks.

- Do: press 7 for a backflip and 8 for a barrel roll on flat ground.
- Happens: backflips ended tilted -170, -159 and 64 degrees, barrel rolls -6, 4 and 95. It looks like a crash that was set off by a key.

### 12. The stunt tracker counts flying as air time

Seen in game. It showed "best 177.2s" and a 128 m jump after a flight.

- Do: turn on the stunt tracker, fly for a while, land.
- Happens: your best air time is now the flight, and no real jump can beat it.

### 13. Zero gravity never lets go

Seen in game.

- Do: set "Gravity on your sled" to 0 and wait without touching anything.
- Happens: the sled drifts off the ground and keeps going, and the camera creeps upwards, from 18 degrees down to 9 up in 9.5 s. The value is saved, so the next session starts the same way with nothing on screen to say why.

## Settings

### 14. One-off toggles are saved as if they were settings

Seen on disk. Whether they switch themselves back on after a restart was not tested.

- Do: turn on Fly, Beyblade or Hide HUD and look in `Config`.
- Happens: `fly`, `beyblade` and `hide_hud` are written as true, so you could start the game spinning, flying or with no HUD.

### 15. "Reset all" wipes the Sled tab with one press

Seen in game. One Enter took power from 3 to 1 and Fly speed from 60 to 35.

- Do: press Enter on "Reset all" on the Sled tab.
- Happens: every slider and toggle is back to default at once. It sits right next to "Back to mark", in the same block as Boost and Hop. "Reset this tab" at the bottom of the same page does nearly the same thing but asks twice.

## Things drawn on top of each other

### 16. Top left: position text over the FPS box

Seen in game.

- Do: turn on "Show position" (Developer) and "Show FPS and frame time" (Performance).
- Happens: the text is printed across the FPS number. Both also cover the game's own titles: the logo in the garage, "Select save slot", "Select location", "PAUSED" and "MAP VIEW".
- Picture: `shots/16-hud-overlaps.jpg`

### 17. Bottom left: the speed box covers the minimap

Seen in game.

- Do: turn on "Speed and airtime readout" (Fun). Bottom left is the default corner.
- Happens: it sits on the minimap and hides the distance and altitude line. It shows the same speed as the game's own gauge, and its second line is too dark to read.
- Picture: `shots/16-hud-overlaps.jpg`

### 18. Bottom right: frame stats over the rev counter

Seen in game.

- Do: turn on "Frame stats" (Developer).
- Happens: the text is printed over the rev counter, and over a key hint on the map screen. With the FPS readout also on, FPS is on screen twice.
- Picture: `shots/16-hud-overlaps.jpg`

### 19. Top middle: banners land on each other

Fly and freecam seen in game. Rewind, frozen and stick-to-rider use the same spot in the code.

- Do: turn on Fly, then press F6 for freecam.
- Happens: "FREECAM" is printed on top of "FLYING 0 / 35 m/s" and neither can be read.
- Picture: `shots/19-banners.jpg`

### 20. Popups cover "Recover"

Seen in game.

- Do: crash, then press a few mod keys.
- Happens: the popups stack in the top right, on top of the game's "Recover" prompt, at the moment you need it. One change can also make two popups: picking a sky shows "Painting the Toxic sky" and then "Sky: Toxic".
- Picture: `shots/20-popups-over-recover.jpg`

### 21. Readouts stay on over the pause menu and the map

Seen in game.

- Do: turn on the readouts and open the pause menu or the full map.
- Happens: all of them are still there, on top of the game's menu and map.
- Picture: `shots/21-map-screen.jpg`, `shots/02-esc-opens-pause-menu.jpg`

### 22. "Hide HUD" hides half of it

Seen in game.

- Do: press F9.
- Happens: the gauges go away. The minimap, the speed box and the frame stats stay. The Camera tab has it as a button and as a toggle right below, and photo mode has a third one of its own.
- Picture: `shots/22-hide-hud.jpg` (frame marked F9)

## How the menu looks and reads

### 23. Grey text is far darker than it was meant to be

Seen in game and measured from the pixels.

- Do: open any tab and read the section names, the notes or the key names on the buttons.
- Happens: the grey picked in the code is 150, on screen it is 77. That is a contrast of 2.2 to 1, and 1.8 to 1 on buttons, where 4.5 to 1 is the usual lowest for text. The darkest grey goes from 110 to 40. The orange warning colour comes out red. The game's own menu text also shows through the drawer behind it.
- Picture: `shots/23-menu-pages.jpg`

### 24. 15 tabs shown as 15 dashes

Seen in game.

- Do: try to get from Teleport to Performance.
- Happens: you press E over and over. The dashes have no names until you point at one with the mouse, so a controller never sees them. Search gets you there faster, but only if you know the name of what you want. On Performance the name of the next tab is missing and on Developer the previous one, because the title leaves no room. Related things are also spread out: gravity is on Sled and Chaos, slow motion on Fun and World, FPS on Performance and Developer.

### 25. The same row shows up twice

Seen in game.

- Do: scroll to the keys on Camera, Chaos or Developer.
- Happens: "Toggle freecam", "Spectate next rider", "Start avalanche", "Punt", "Pull" and "Shockwave" are each listed twice with nothing to say that one is the keyboard and the other the controller. "Pick under crosshair" is there twice too, as a key and as a button.
- Picture: `shots/23-menu-pages.jpg` (second page)

### 26. Sliders show numbers that are not real values

Seen in game.

- Do: look at Bloom on Visuals and Frame rate cap on Performance with nothing changed.
- Happens: Bloom says "-1.00" and the frame cap says "0 fps". Both mean "leave it to the game". A slider at its lowest value is an empty bar and looks switched off, and nothing marks where the default is. On Ride the label "Ground time before a combo ends" is cut off by its own slider.

### 27. Parts of it look like a web template

Seen in game.

- Happens: pill-shaped switches with a round knob and pill-shaped slider bars, straight out of a phone settings page. A coloured dot in front of every banner that never means anything. A paragraph of explanation on almost every tab, 53 in total. The yellow brush stroke, which is the part that does look like Sledders, covers the section name above it.
- Picture: `shots/23-menu-pages.jpg`

## World and props

### 28. Sandbox lists raw file names

Seen in game.

- Do: open Sandbox and scroll the list of 25 props.
- Happens: names like "InWorldRoutePickerPointEditorBeamsGreen" and "FREERIDE146_850_ETEC_LODs Panels&Stickers", each with "Loaded prefab" under it. Several are editor helpers that nobody wants to spawn. In the same way the mod calls the sled "Freeride 146 Mod" where the game says "Freeride 147".
- Picture: `shots/23-menu-pages.jpg` (third page)

### 29. Avalanche looks ready on maps where it cannot work

Seen in game on Hills.

- Do: open Chaos on Hills.
- Happens: a red line says no rocks or snow chunks were found, but the button and more than ten settings below look like they work. Pressing it only gives an error popup. The other maps were not tried.

### 30. Clock and sky do not match the world

Seen in game.

- Do: lock the time of day, then compare the minimap with the forecast on the map. Then pick the Aurora or Toxic sky at noon.
- Happens: the minimap said 12:00, the forecast 13:18 and the environment screen 14:00, all at once. Night skies hang over snow that is still lit by the noon sun. Changing sky takes 1 to 2 s, and once Galaxy had not replaced Aurora after 4 s.
- Picture: `shots/30-skies.jpg`

## Installing and errors

### 31. When something breaks, nobody is told

The silent start was seen in game. The rest is read in code.

- Happens: one test build failed while starting, and the game ran as if no mod was installed. No popup, no log, no `boot-error.txt`. There are also 42 places that catch an error and throw it away. The names the mod uses to find things in the game are scrambled and tied to Steam build 27505697, so the next game update will probably break some features without a word.

### 32. It cannot be installed on a normal PC yet

Tested on an empty game folder.

- Do: run `linux/install.sh`, which was the only installer then, on a computer that has never had a mod loader.
- Happens: it stops because `winhttp.dll` is missing. That file is the loader (Doorstop) and does not come with the mod. There is nothing for Windows at all, nothing to download, and building it needs Linux with Wine. Other Sledders mods use MelonLoader, and nothing checks for that.

## Not tested

- What most toggles actually do. 55 were switched on and off without errors, but only some were checked for doing what their name says.
- Anything with other players: the whole Server tab, spectate, stick to rider, tags, bumper.
- A controller. All of this was keyboard and mouse.
- Windows itself, including graphics drivers and Windows Defender.
- Other maps than Hills.
- Weather buttons, ghost races, garage paint, the wheel with pins in it, changing keys, turning mods on and off.
- Whether power, weight and grip change by the right amount. The runs varied too much to tell.
- What happens after a restart with Fly or Beyblade left on.
