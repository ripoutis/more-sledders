# Fix list

32 things to fix in More Sledders, found by playing it on 31 December 2026. Nothing on this list has been fixed yet.

How it was tested: the Windows build of Sledders (Steam build 27505697, Unity 6000.0.60f1) under Proton on Linux, 1920x1080, keyboard and mouse sent as real key presses, map Hills, single player. The mod was still called Sleep 2.0.0 that day, so the screenshots show the old name. The code is the same apart from names.

"Seen in game" means it was watched happening. "Read in code" means nobody has seen it happen yet. The cause under each item comes from reading the code and has not been proven by a fix. Line numbers match the first commit of this repo.

If you only have time for a few, take 1, 2, 5, 6, 10 and 23. They are what people will hit in the first five minutes.

## Menu and keys

### 1. Insert opens the menu but never closes it

Seen in game. 25 of 25 tries in the garage, 6 of 6 while riding, 5 of 5 with "Hold for the favourites wheel" turned off.

- Do: open the menu with Insert, press Insert again.
- Happens: it closes for the length of the tap, about 0.06 s, and is open again when you let go.
- Cause: two places react to the same press. `HandleKeys` closes the menu from the GUI event, then `Update` sees the same press on a menu that is now closed and opens it. `Toggle` has a 0.25 s guard against this, but `Update` calls `Flip`, which skips it.
- Code: `src/UI/Menu.cs:233`, `:239`, `:387`, `:395-420`, `:787-792`
- Fixed when: one press opens, one press closes, 50 times in a row, with the wheel setting on and off.

### 2. Menu keys also reach the game

Seen in game. Esc 8 of 8, from the Sled, Console and Settings tabs.

- Do: open the menu while riding and close it with Esc.
- Happens: the menu closes and the game's own pause menu opens. Because of number 1, this means there is no way to close the menu from the keyboard and just keep riding. Insert leaks too: on the title screen it counts as "Press Any Button".
- Cause: the game's controls are switched back on in the same frame the menu closes, while Esc is still down, so the game sees a new press.
- Code: `src/InputBlock.cs:45-60`, `src/UI/Menu.cs:245`
- Fixed when: Esc closes the menu and nothing else happens until you press Esc again.
- Picture: `shots/02-esc-opens-pause-menu.jpg`

### 3. The menu opens when you let go of the key

Seen in game. It shows up 0.13 to 0.15 s after the key is released.

- Do: press Insert and hold it a little, as you would when tapping a key without thinking.
- Happens: nothing until you let go. It makes a smooth menu feel late.
- Cause: a tap and a hold for the favourites wheel share one key, so the code waits for the release to know which it was.
- Code: `src/UI/Menu.cs:395-420`
- Fixed when: the menu starts moving on the press, and holding still gives you the wheel.

### 4. The Console tab traps you and is full of noise

Seen in game.

- Do: go to the Console tab and press E for the next tab, as the header says.
- Happens: it types "e" in the command line, four presses give "eeee", and the text stays there. The output is mostly "[Fonts] Found font ..." and warnings from the game itself, and long lines are cut off at the edge.
- Cause: Q and E go to the command line instead of the tabs while it has focus. The font lines are logged one per font, and "Capture game log" is on by default.
- Code: `src/UI/Menu.cs:500-501`, `src/Console/DevConsole.cs:188-200`, `src/UI/Fonts.cs:43`, `src/Host.cs:40`
- Fixed when: you can step past the Console tab with Q and E, and a first look at it shows things a player would care about.
- Picture: `shots/04-console-keys.jpg`

## Flying

### 5. Holding W flies you into the ground

Seen in game, with "Fly where you look" on, which is the default.

- Do: turn on Fly high up and hold W. Then try it from the ground.
- Happens: with no mouse movement it settles into a 42 degree dive at 23 m/s down. Holding the right mouse button to look up works for about 1.5 s, then the camera is dragged back into the dive. With Shift (88 m/s) the nose bobs between 4 and 47 degrees. From a standstill the camera looks 62 degrees down, so you push into the snow and stay at 0 m/s for the 7 s it was held.
- Cause: a loop. You fly where the game's chase camera points, and the chase camera points where you fly. With the option off it goes dead straight, so it is not drag.
- Code: `src/Cheats/SledCheats.cs:461-470`
- Fixed when: W with no mouse input keeps your height within a few metres over 10 s, and looking up keeps going up for as long as you look up.
- Picture: `shots/05-fly-in-the-air.jpg`

### 6. Going straight up or down throws the camera into the sky

Seen in game.

- Do: turn on Fly and hold Space. Then hold Ctrl.
- Happens: within about a second the camera swings from looking 61 degrees down to 71 to 83 degrees up, so you see the sled from below against the sky. Then the heading jumps around at random, for example 46, 212, 41, 139, 356. Ctrl does the same towards the ground.
- Cause: the same loop as number 5. When you move straight up there is no forward direction left, so the heading comes from whatever is left over.
- Code: `src/Cheats/SledCheats.cs:463-465`, `:483-490`
- Fixed when: Space and Ctrl move you up and down and the camera keeps the heading and tilt it had.
- Picture: `shots/06-fly-camera.jpg` (last frame)

### 7. S, A and D do not go where they point

Seen in game.

- Do: hold S while flying. Then hold D.
- Happens: S turns the sled around about every 0.7 s and it hangs in place at 3 to 5 m/s. D flies a full circle every 2.2 s, and W with D a circle every 3 s.
- Cause: the sled turns to face the way it moves, the camera follows the sled, and the next step is worked out from the new camera direction.
- Code: `src/Cheats/SledCheats.cs:466-470`, `:483-490`
- Fixed when: S backs up without turning around, and A and D slide sideways in a straight line.

### 8. Turning on Fly can throw the rider off the sled

Seen in game with NoBail off.

- Do: stand still on the ground with "Never bail" off, turn on Fly, hold W.
- Happens: the rider is off the sled in about 0.6 s and the game shows "Recover" while the empty sled keeps flying.
- Cause: fly sets the speed of every part directly, and the game reads the jolt as a crash.
- Code: `src/Cheats/SledCheats.cs:473-478`
- Fixed when: the rider stays on for as long as Fly is on, whatever NoBail is set to.

### 9. The game's controls stay live while you fly

Seen in game.

- Do: fly with W held and watch the rev counter. Then scroll the mouse wheel.
- Happens: the engine sits at 7900 rpm because W is also the throttle. Scrolling changes the saved Fly speed setting (35 became 20) and it stays like that next time.
- Cause: nothing blocks the game's riding controls during flight, and the wheel writes straight to the saved value.
- Code: `src/Cheats/SledCheats.cs:349-353`, `:417-448`
- Fixed when: the engine idles while you fly, and scrolling changes the speed for this flight only.

## Crashes, tricks and gravity

### 10. NoBail does not stop the rider being thrown

Seen in game. With NoBail on the rider came off in 4 of 5 crashes in one round and 1 of 5 in another.

- Do: turn on "Never bail" and land upside down from 3 m, land on the side from 6 m, or ride into trees at 45 or 60 m/s.
- Happens: the rider comes off. It does work for hard landings on the skis: a 60 m drop, a front tumble and a yeet all kept the rider on, and those threw the rider with it off. Turning it on after you have been thrown does not put you back.
- Cause: the game has two ways to throw you. NoBail raises the limit for one of them (`ragdollTreshold`). The other, `RagdollTrigger.OnTriggerEnter`, fires when the rider's body touches something and calls `RagDollManager.SetRagdoll(true)` without looking at any limit. A logger caught that call during the crashes.
- Code: `src/Cheats/SledCheats.cs:266`, `:289-293`
- Fixed when: 20 crashes of every kind above with NoBail on, rider still on every time.
- Picture: `shots/10-nobail-crashes.jpg` (nb1 is on, nb0 is off)

### 11. Flips and rolls end at a random angle

Seen in game. With NoBail on, the rider still came off in 3 of 6 tricks.

- Do: press 7 for a backflip and 8 for a barrel roll on flat ground.
- Happens: backflips ended tilted -170, -159 and 64 degrees, barrel rolls -6, 4 and 95. It looks like a crash that was set off by a key.
- Cause: the trick stops the spin when the turn is counted as done, but never levels the sled or looks at where the ground is.
- Code: `src/Cheats/FunCheats.cs:234`, `:610-636`
- Fixed when: a trick from flat ground lands on the skis 9 times out of 10.

### 12. The stunt tracker counts flying as air time

Seen in game. It showed "best 177.2s" and a 128 m jump after a flight.

- Do: turn on the stunt tracker, fly for a while, land.
- Happens: your best air time is now the flight, and no real jump can beat it.
- Cause: stunts are counted before the check for flying. Rewind and the physgun should be looked at too.
- Code: `src/Cheats/FunCheats.cs:581`, `:589`
- Fixed when: flying never changes the best air time or distance.

### 13. Zero gravity never lets go

Seen in game.

- Do: set "Gravity on your sled" to 0 and wait without touching anything.
- Happens: the sled drifts off the ground and keeps going, and the camera creeps upwards, from 18 degrees down to 9 up in 9.5 s. The value is saved, so the next session starts the same way with nothing on screen to say why.
- Cause: 0 is on the slider and nothing holds the sled or shows that gravity is changed.
- Code: `src/Cheats/SledCheats.cs:126`
- Fixed when: low gravity floats and settles, and you can tell from the screen that gravity is changed.

## Settings

### 14. One-off toggles are saved as if they were settings

Seen on disk. Whether they switch themselves back on after a restart was not tested.

- Do: turn on Fly, Beyblade or Hide HUD and look in `Config`.
- Happens: `fly`, `beyblade` and `hide_hud` are written as true, so you could start the game spinning, flying or with no HUD.
- Cause: they use the same saved toggle as real settings.
- Code: `src/Cheats/SledCheats.cs:130`, `src/Cheats/FunCheats.cs:91`, `src/Cheats/CameraCheats.cs:54`
- Fixed when: a new session always starts with those off.

### 15. "Reset all" wipes the Sled tab with one press

Seen in game. One Enter took power from 3 to 1 and Fly speed from 60 to 35.

- Do: press Enter on "Reset all" on the Sled tab.
- Happens: every slider and toggle is back to default at once. It sits right next to "Back to mark", in the same block as Boost and Hop. "Reset this tab" at the bottom of the same page does nearly the same thing but asks twice.
- Code: `src/Cheats/SledCheats.cs:634`, `:658-660`, `src/UI/Menu.cs:1197`
- Fixed when: there is one reset on the page and it asks first.

## Things drawn on top of each other

### 16. Top left: position text over the FPS box

Seen in game.

- Do: turn on "Show position" (Developer) and "Show FPS and frame time" (Performance).
- Happens: the text is printed across the FPS number. Both also cover the game's own titles: the logo in the garage, "Select save slot", "Select location", "PAUSED" and "MAP VIEW".
- Code: `src/Cheats/DevTools.cs:131-143`, `src/Cheats/PerfCheats.cs:302`
- Fixed when: any mix of readouts can be on without touching each other or the game's text.
- Picture: `shots/16-hud-overlaps.jpg`

### 17. Bottom left: the speed box covers the minimap

Seen in game.

- Do: turn on "Speed and airtime readout" (Fun). Bottom left is the default corner.
- Happens: it sits on the minimap and hides the distance and altitude line. It shows the same speed as the game's own gauge, and its second line is too dark to read.
- Code: `src/Cheats/FunCheats.cs:124`, `:785-808`
- Fixed when: the default spot is empty screen, and the box shows something the gauge does not.
- Picture: `shots/16-hud-overlaps.jpg`

### 18. Bottom right: frame stats over the rev counter

Seen in game.

- Do: turn on "Frame stats" (Developer).
- Happens: the text is printed over the rev counter, and over a key hint on the map screen. With the FPS readout also on, FPS is on screen twice.
- Code: `src/Cheats/DevTools.cs:177-200`
- Fixed when: there is one place for FPS, away from the gauges.
- Picture: `shots/16-hud-overlaps.jpg`

### 19. Top middle: banners land on each other

Fly and freecam seen in game. Rewind, frozen and stick-to-rider use the same spot in the code.

- Do: turn on Fly, then press F6 for freecam.
- Happens: "FREECAM" is printed on top of "FLYING 0 / 35 m/s" and neither can be read.
- Cause: five banners each draw themselves at the same place without knowing about the others.
- Code: `src/Cheats/SledCheats.cs:560`, `src/Cheats/CameraCheats.cs:343`, `src/Cheats/FunCheats.cs:758-778`
- Fixed when: two modes at once show as two readable lines, or one line that names both.
- Picture: `shots/19-banners.jpg`

### 20. Popups cover "Recover"

Seen in game.

- Do: crash, then press a few mod keys.
- Happens: the popups stack in the top right, on top of the game's "Recover" prompt, at the moment you need it. One change can also make two popups: picking a sky shows "Painting the Toxic sky" and then "Sky: Toxic".
- Code: `src/UI/Draw.cs:448-466`, `src/Cheats/VisualCheats.cs:201`, `:246`
- Fixed when: the prompt is always readable, and one action makes one popup.
- Picture: `shots/20-popups-over-recover.jpg`

### 21. Readouts stay on over the pause menu and the map

Seen in game.

- Do: turn on the readouts and open the pause menu or the full map.
- Happens: all of them are still there, on top of the game's menu and map.
- Cause: they check for the mod's own menu and photo mode, never for the game's screens.
- Code: `src/Cheats/FunCheats.cs:749-759`, `src/Cheats/DevTools.cs:118-122`, `src/Cheats/PerfCheats.cs:295-297`
- Fixed when: only the riding view has readouts.
- Picture: `shots/21-map-screen.jpg`, `shots/02-esc-opens-pause-menu.jpg`

### 22. "Hide HUD" hides half of it

Seen in game.

- Do: press F9.
- Happens: the gauges go away. The minimap, the speed box and the frame stats stay. The Camera tab has it as a button and as a toggle right below, and photo mode has a third one of its own.
- Cause: F9 only turns off the old kind of canvas. Photo mode also asks the game to hide its HUD and hides the newer UI documents, and that one works.
- Code: `src/Cheats/CameraCheats.cs:312-331`, `:357`, compared with `src/Cheats/RidePhoto.cs:479-525`
- Fixed when: F9 leaves an empty screen, the same as photo mode, and there is one control for it.
- Picture: `shots/22-hide-hud.jpg` (frame marked F9)

## How the menu looks and reads

### 23. Grey text is far darker than it was meant to be

Seen in game and measured from the pixels.

- Do: open any tab and read the section names, the notes or the key names on the buttons.
- Happens: the grey picked in the code is 150, on screen it is 77. That is a contrast of 2.2 to 1, and 1.8 to 1 on buttons, where 4.5 to 1 is the usual lowest for text. The darkest grey goes from 110 to 40. The orange warning colour comes out red. The game's own menu text also shows through the drawer behind it.
- Cause: text colours are converted for the game's linear lighting once and never back. Boxes and icons go through another path and are right.
- Code: `src/UI/Draw.cs:243-248`, colours at `:9-31`
- Fixed when: a grey set to 150 measures 150 in a screenshot, and every line can be read at arm's length.
- Picture: `shots/23-menu-pages.jpg`

### 24. 15 tabs shown as 15 dashes

Seen in game.

- Do: try to get from Teleport to Performance.
- Happens: you press E over and over. The dashes have no names until you point at one with the mouse, so a controller never sees them. Search gets you there faster, but only if you know the name of what you want. On Performance the name of the next tab is missing and on Developer the previous one, because the title leaves no room. Related things are also spread out: gravity is on Sled and Chaos, slow motion on Fun and World, FPS on Performance and Developer.
- Code: `src/UI/Menu.cs:906-985`, names dropped at `:940-943`
- Fixed when: you can see every tab name at once and reach any of them in a few presses, on a controller too.

### 25. The same row shows up twice

Seen in game.

- Do: scroll to the keys on Camera, Chaos or Developer.
- Happens: "Toggle freecam", "Spectate next rider", "Start avalanche", "Punt", "Pull" and "Shockwave" are each listed twice with nothing to say that one is the keyboard and the other the controller. "Pick under crosshair" is there twice too, as a key and as a button.
- Code: `src/Cheats/CameraCheats.cs:394-400`, `src/Cheats/ChaosCheats.cs:331-355`, `src/Cheats/DevTools.cs:326-327`
- Fixed when: each action is one row that shows its key and its controller button.
- Picture: `shots/23-menu-pages.jpg` (second page)

### 26. Sliders show numbers that are not real values

Seen in game.

- Do: look at Bloom on Visuals and Frame rate cap on Performance with nothing changed.
- Happens: Bloom says "-1.00" and the frame cap says "0 fps". Both mean "leave it to the game". A slider at its lowest value is an empty bar and looks switched off, and nothing marks where the default is. On Ride the label "Ground time before a combo ends" is cut off by its own slider.
- Code: `src/Cheats/VisualCheats.cs:67`, `src/Cheats/PerfCheats.cs:106`, `src/Cheats/RideCheats.cs:53`, `src/UI/Page.cs:495-503`
- Fixed when: untouched rows say something like "Game setting", every label fits, and you can see the default on the bar.

### 27. Parts of it look like a web template

Seen in game. This one is about taste, so treat it as a direction.

- Happens: pill-shaped switches with a round knob and pill-shaped slider bars, straight out of a phone settings page. A coloured dot in front of every banner that never means anything. A paragraph of explanation on almost every tab, 53 in total. The yellow brush stroke, which is the part that does look like Sledders, covers the section name above it.
- Not the problem: the boxes. The code asks for corners of 10 to 14 px but `Draw.Box` caps them at 4, so they are nearly square on screen.
- Code: switches `src/UI/Page.cs:415-433`, bars `:501-502`, dots `src/Cheats/SledCheats.cs:562`, `src/Cheats/CameraCheats.cs:345`, `src/Cheats/FunCheats.cs:769`, `:780`
- Fixed when: switches and sliders look like they came from the game's own options screen, and a row explains itself without a paragraph.
- Picture: `shots/23-menu-pages.jpg`

## World and props

### 28. Sandbox lists raw file names

Seen in game.

- Do: open Sandbox and scroll the list of 25 props.
- Happens: names like "InWorldRoutePickerPointEditorBeamsGreen" and "FREERIDE146_850_ETEC_LODs Panels&Stickers", each with "Loaded prefab" under it. Several are editor helpers that nobody wants to spawn. In the same way the mod calls the sled "Freeride 146 Mod" where the game says "Freeride 147".
- Code: `src/Cheats/SandboxCheats.cs:692-693`, `src/Game/Game.cs:82-90`
- Fixed when: the list has only things worth spawning, with names a person would use.
- Picture: `shots/23-menu-pages.jpg` (third page)

### 29. Avalanche looks ready on maps where it cannot work

Seen in game on Hills.

- Do: open Chaos on Hills.
- Happens: a red line says no rocks or snow chunks were found, but the button and more than ten settings below look like they work. Pressing it only gives an error popup. The other maps were not tried.
- Code: `src/Cheats/ChaosCheats.cs:309-332`, `src/Cheats/ChaosAvalanche.cs:170-175`
- Fixed when: it works on Hills with something else as the material, or the whole block is replaced by one line that says why it is off.

### 30. Clock and sky do not match the world

Seen in game.

- Do: lock the time of day, then compare the minimap with the forecast on the map. Then pick the Aurora or Toxic sky at noon.
- Happens: the minimap said 12:00, the forecast 13:18 and the environment screen 14:00, all at once. Night skies hang over snow that is still lit by the noon sun. Changing sky takes 1 to 2 s, and once Galaxy had not replaced Aurora after 4 s.
- Code: `src/Cheats/WorldCheats.cs:66-91`, `src/Cheats/VisualCheats.cs:196-250`
- Fixed when: all three clocks agree, and a night sky makes the ground look like night.
- Picture: `shots/30-skies.jpg`

## Installing and errors

### 31. When something breaks, nobody is told

The silent start was seen in game. The rest is read in code.

- Happens: one test build failed while starting, and the game ran as if no mod was installed. No popup, no log, no `boot-error.txt`. There are also 42 places that catch an error and throw it away. The names the mod uses to find things in the game are scrambled and tied to Steam build 27505697, so the next game update will probably break some features without a word.
- Code: `src/Boot.cs:33-72`, `:168-179`. To find the empty ones, search `src` for `catch` followed by an empty block. Most are in `RidePhoto.cs`, `CameraCheats.cs`, `PerfCheats.cs`, `R.cs` and `ModLoader.cs`.
- Fixed when: a failed start leaves a file that says what failed, and a feature that cannot find its part of the game says so on its own row.

### 32. It cannot be installed on a normal PC yet

Tested on an empty game folder.

- Do: run `linux/install.sh` on a computer that has never had a mod loader.
- Happens: it stops because `winhttp.dll` is missing. That file is the loader (Doorstop) and does not come with the mod. There is nothing for Windows at all, nothing to download, and building it needs Linux with Wine. Other Sledders mods use MelonLoader, and nothing checks for that.
- Code: `linux/install.sh`
- Fixed when: one command on a clean Windows PC and one on a clean Linux PC gets you to the menu, updates itself later, and says in plain words what went wrong if it could not.

## What worked

- 55 toggles switched on and off with Enter across 12 tabs, no errors in the log. This shows that the switches work, not that every feature does what it says.
- The menu itself is smooth: no frame over 33 ms while opening, scrolling or changing tab.
- 26 default keys checked against the game's own, no clashes.
- These did something you can see: map teleport, search, F10 console, photo mode, the empty favourites wheel, rewind, slow motion, freecam, orbit camera, spawning, physgun, shockwave, planets, time of day.
- The game's font and the yellow brush stroke fit the game.

## Not tested

- Anything with other players: the whole Server tab, spectate, stick to rider, tags, bumper.
- A controller. All of this was keyboard and mouse.
- Windows itself, including graphics drivers and Windows Defender.
- Other maps than Hills.
- Weather buttons, ghost races, garage paint, the wheel with pins in it, changing keys, turning mods on and off.
- Whether power, weight and grip change by the right amount. The runs varied too much to tell.
- What happens after a restart with Fly or Beyblade left on.
