# In-game checks

These checks need the game and can only be run on the author's PC. Each task's gate from the implementation
plan is listed here. Tick each one in a play session before release.

Install for testing: build with `pwsh ./build.ps1 -BepInExCore "<r2modman profile>\BepInEx\core"`, then copy
`bin\HenlosMinimap.dll` to `<r2modman profile>\BepInEx\plugins\HenlosMinimap\`.

## Task 1: Loads

- [ ] `LogOutput.log` shows `Henlo's Minimap 0.1.0 loaded.` and no `Not found in this version of the game` lines.
- [ ] `BepInEx/config/com.henlosminimap.cfg` exists with the defaults (EditLayoutKey = F2, Units = Metres, ShowReachFan = true).

## Task 4: Hole map bake

Set `Advanced > DebugDumpKey` (for example `F9`) before the session.

- [ ] Play every hole of every course once. Press the dump key on each: every `BepInEx/HenlosMinimap_dump_<scene>.png` shows recognisable fairway, green, sand, water and the boundary.
- [ ] The log shows `Map built in N s` per hole, and every first-visit bake finishes before tee-off. Record the times in `docs/perf.md`.
- [ ] A second visit to a hole logs `map from cache`.
- [ ] Quitting to the menu while a map is building logs no exception.
- [ ] On a hole with rising water or lava, the map's water area follows the level.
