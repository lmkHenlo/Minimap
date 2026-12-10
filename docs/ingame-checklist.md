# In-game checks

These checks need the game and can only be run on the author's PC. Each task's gate from the implementation
plan is listed here. Tick each one in a play session before release.

Install for testing: build with `pwsh ./build.ps1 -BepInExCore "<r2modman profile>\BepInEx\core"`, then copy
`bin\HenlosMinimap.dll` to `<r2modman profile>\BepInEx\plugins\HenlosMinimap\`.

## Task 1: Loads

- [ ] `LogOutput.log` shows `Henlo's Minimap 0.1.0 loaded.` and no `Not found in this version of the game` lines.
- [ ] `BepInEx/config/com.henlosminimap.cfg` exists with the defaults (EditLayoutKey = F2, Units = Metres, ShowReachFan = true).
