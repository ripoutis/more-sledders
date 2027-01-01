# Console

F10 opens it, or use the Console tab in the menu.

I made it work like the Source console. Every setting in every tab is a cvar named `<tab>_<setting>`, for example `sled_top_speed`, `world_speed` or `chaos_planet`. Type the name to see its value and default, add a value to set it. Tab completes, Up and Down walk the history, Page Up and Page Down scroll, Esc closes. Lines split on `;`, and `//` starts a comment.

It only shows what the mod says. Type `console_game_log 1`, or press R or Square in the Console tab, to see the game's own messages too.

Console:
- `help [name]`, `find <text>`, `cvarlist [filter]`, `differences`, `echo <text>`, `clear`
- `revert <cvar> [more]`, `reset <cvar> [more]`, `revert_group <tab>`, `revert_all`, `undo_reset`
- `toggle <cvar> [values...]`, `incrementvar <cvar> <min> <max> <delta>`
- `bind <key> "<commands>"`, `unbind <key>`, `unbindall`, `binds`
- `alias <name> "<commands>"`, `exec <file>`, `writecfg [name]`, `toggleconsole`

Game:
- `noclip` (Sled fly, `sled_fly_noclip 1` to also pass through things), `god` (never bail)
- `sv_gravity [v]` (800 is normal, 0 to 2400), `host_timescale [v]` (0.1 to 2, same as `world_speed`)
- `getpos`, `setpos <x> <y> <z> [yaw]`, `kill` (back to your last checkpoint), `fps_max [v]`

Server:
- `status`, `adminlog`, `sv_rules`, `say <text>`, `mute <name|#id>`
- `kick <name|#id>`, `sv_time [0-23]`, `sv_weather [name|dynamic]`, `sv_snow [name]`, `sv_fuel [0|1]`, `mp_freeride` (admin only)
- `sv_password [text]`, `maxplayers [n]`, `mp_endrace` (host only)

Ride:
- `ghost_start`, `ghost_finish [marker]`, `ghost_restart`, `ghost_reset [best]`, `ghost_routes`
- `photo_mode`, `photo_shot`, `combo_best`

Sandbox:
- `ent_create <name>`, `ent_remove`, `ent_remove_all`, `undo`, `ent_list [filter]`

Chaos:
- `avalanche [count|clear]`, `planet [earth|moon|mars|jupiter|zerog]`, `punt`, `pull`, `shockwave`

Developer:
- `ent_text`, `ent_fire <name> <enable|disable|destroy>`, `report_entities`

Binds save to `MoreSledders/Config/binds.cfg`. `autoexec.cfg` runs once all mods are loaded, so put aliases there, they are not saved on their own. Binds don't fire while the menu, the wheel, the console or photo mode is open.
