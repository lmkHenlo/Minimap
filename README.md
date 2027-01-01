# Minimap

[![license](https://img.shields.io/badge/license-MIT--0-blue.svg?style=flat-square)](https://github.com/lmkHenlo/Minimap/blob/main/LICENSE)
[![standard-readme compliant](https://img.shields.io/badge/readme%20style-standard-brightgreen.svg?style=flat-square)](https://github.com/RichardLitt/standard-readme)

See the whole hole at a glance: a Super Battle Golf minimap with every player, your ball and where your shot lands.

Minimap is a BepInEx 5 mod for Super Battle Golf 1.5.1-868. It runs only on your own game. It sends nothing over the network, and it works in any lobby, whether or not anyone else has it. (One optional feature, saving every hole's map ahead of time, uses the game's own host controls, and only in a lobby with nobody else in it.) Drag it anywhere, resize it, or hold a key for a full map of the hole.

## Table of Contents

- [Background](#background)
- [Install](#install)
- [Usage](#usage)
- [Configuration](#configuration)
- [Limitations](#limitations)
- [Maintainers](#maintainers)
- [Contributing](#contributing)
- [License](#license)

## Background

Knowing where the green, your teammates and your ball are, without swinging the camera around, makes a hole much easier to read. This mod adds a small rotating minimap, in the style of the minimaps found in open-world and racing games, that reads everything from the game itself.

It is a [BepInEx 5](https://github.com/BepInEx/BepInEx) plugin and patches the game with HarmonyX, which ships with BepInEx. The hole map is built from the game's own terrain data, and the shot line uses the game's own shot prediction.

The minimap shows:

- **The hole.** A flat, stylised map of the current hole: fairway, green, rough, sand, paths, roads, ice and snow, plus water or lava at its current level, with hill shading and the edge of the playable area. Each hole's map is built from the game's own terrain data the first time you play it, in the background, and saved so it loads at once next time. The first time takes a few seconds (up to about 10 on the biggest holes), usually less than the hole's fly-over and countdown; until then only the markers show.
- **Three map styles.** Press **F6** (`MapStyleKey`) to step through them (the style's name shows in the chat box, on your screen only), or set `MapStyle` in `4. Map`:
  - **Drawn** (the default): the drawn map with the game's own trees and structures seen from above, with their shadows, laid over it.
  - **Satellite**: the hole as it looks from above, scenery, water and the land beyond the playable area included.
  - **Plain**: the drawn map alone, as in 0.1.0.

  The overhead views are rendered with the game's own models under a fixed light (turned down a little on bright snow), so the map looks the same whatever the time of day or weather. On a night hole Drawn darkens the trees and structures to match the map, and Satellite stays daylit. Players, balls, carts, item boxes, effects and the hole's beam are left out. If rendering isn't available, the map falls back to the plain drawn map and the log says so once. `ShowTreeShapes` and `ShowStructureShapes` add a simpler drawing of trees and structures from sampled shapes; they are off by default, and the map styles are the usual way to see them. Inside the playable area, roofs, ceilings and high overhangs are cut away so you see the ground below them; bridges and platforms you can walk onto stay, and so do domes, towers and anything else that covers little ground. Where giant trees hide much of a hole, they are cut off below their leaves over the playable area, and a soft shade shows how far they reach. Rising and falling lava is drawn at its real level every frame, in every style and zoomed in close.
- **You.** A white notched arrow that points where you are looking.
- **Other players.** Teammates appear as red or blue triangles and stay on the map's edge when far away. Opponents appear as smaller grey triangles that fade with distance. Other players' balls can be switched on.
- **Your ball.** A ring that pulses while the ball is moving, and stays on the map's edge when it is off the map.
- **The flag and tee.** The hole is a white disc with a flag on it; the tee is a tee peg.
- **The shot line (optional, off by default: `ShowShotLine`).** While you are lined up at your ball, a line shows where the ball lands at every power from none to full, coloured by the ground it lands on. Water, lava and out of bounds have their own colours. The line comes from the same prediction the game uses for the coloured bands on its power bar, so it updates at once when you change club, pitch, aim or form. A tick marks the power that reaches the flag.
- **The reach area (optional, off by default: `ShowReachArea`).** Once your ball has stopped and you are not lined up at it, a shaded area shows how far it can go at full power in every direction, tinted by where it would land.
- **An info strip.** It shows the distance to the pin, the wind's direction and speed, and the carry (or, for putts, the roll) of the shot you are lining up. It uses the game's own HUD font, and the wind is a small copy of the game's wind badge (same colours, turned to match the map).

By default the map turns with the camera, so the way you look is always up. It can be switched to north-up. With the shot line switched on, the map zooms out while you are lined up so the whole line fits, then eases back.

## Install

With r2modman or Thunderstore Mod Manager, install **Minimap** by lmkHenlo. The mod manager installs BepInExPack 5 with it.

To install by hand, put the DLL here in your game folder:

```text
BepInEx/plugins/lmkHenlo-Minimap/Minimap.dll
```

### Dependencies

- [BepInExPack 5](https://thunderstore.io/c/super-battle-golf/p/BepInEx/BepInExPack/) (5.4.2305 or later). Install it first when installing by hand.

## Usage

Start a round and the minimap appears at the middle of the left edge. To switch on the shot line and open the full map with a tap instead of a hold, set these in `BepInEx/config/com.lmkhenlo.minimap.cfg`:

```ini
[2. Full Map]
FullMapMode = Toggle

[6. Shot Line]
ShowShotLine = true
```

- **F7** turns layout editing on and off. While editing:
  - the cursor is free and your golfer stops, as in the game's own menus, so clicks and keys don't reach the game;
  - drag the map to move it;
  - drag the yellow dot at its top-right corner to resize it;
  - use the mouse wheel over the map to zoom;
  - right-click the map for **Reset position**.

  These are also listed in the chat box while you edit, on your screen only. When you let go, the map snaps to the screen edges and to a 1% grid. Press F7 again to play on.
- **ToggleKey** (no key by default) hides and shows the minimap.
- None of these keys, buttons or zoom controls do anything while you type in the chat, the dev console or a text box, so typing a word with a C in it never opens the full map.
- **Hold C** (`FullMapKey`), or **L3** on a gamepad (`FullMapButton`), for a full map of the whole hole on the left of the screen (`FullMapPosition` can put it in the middle or on the right), turned so the tee is straight below the pin. Let go to return to the minimap. Set `FullMapMode = Toggle` to tap once to open and again to close instead. While it is up, the mouse wheel (or the right stick up and down) zooms toward you, down to 40 m across; it opens at the whole hole each time. The wheel does not change your swing pitch while the full map is up, and on a gamepad the right stick does not turn the camera.
- **Spectating**: the map follows the player you watch (the arrow), with their ball. Watching the hole instead, it follows the camera. While they line up a shot, a dashed line runs from their ball the way they aim (direction only: the game does not share other players' shot distances). It shows when your shot line (`ShowShotLine`) is on.
- Opponents hidden by a smoke bomb are never shown unless you are spectating them. Teammates stay on the map while smoke-bombed.
- The minimap fades out with the game's HUD, and it and the full map hide while the scoreboard or the loading screen is up, or while the quick chat is open where they are.

## Configuration

Settings are in `BepInEx/config/com.lmkhenlo.minimap.cfg`, in numbered sections from the everyday ones to troubleshooting. They can also be changed in-game with any BepInEx config editor; editors that support it show a colour picker for the team colours.

Updating from 0.1.0 keeps your settings: they move to their new sections and names the first time the game starts, and the old file is kept next to it as `com.lmkhenlo.minimap.cfg.bak`. Maps saved by 0.1.0 are not used any more, so each hole is built and saved once again.

| Section | Setting | Default | What it does |
|---|---|---|---|
| 1. General | Enabled | true | Show the minimap. Off also turns off the full map. |
| 1. General | ToggleKey | (none) | Key that hides or shows the minimap, for example `M`. |
| 1. General | EditLayoutKey | F7 | Key for layout editing. (The game uses F1 and F2 for vote-kick votes.) |
| 2. Full Map | FullMapKey | C | Key for the full map of the hole (tee below the pin). Empty means no key. |
| 2. Full Map | FullMapButton | LeftStickPress | Gamepad button for the full map: LeftStickPress, RightStickPress, South, East, West, North, Select, Start, the shoulders, the triggers or a Dpad direction (`DpadUp`...). Empty means no button. Select also opens the game's scoreboard, which hides the map. |
| 2. Full Map | FullMapMode | Hold | Hold: shown while held. Toggle: one press opens, the next closes. |
| 2. Full Map | FullMapPosition | Left | Where the full map sits: `Left` (clear of your golfer in the middle of the screen), `Centre` or `Right`. |
| 3. Layout | AnchorX, AnchorY | 0.02, 0.32 | Bottom-left corner, as fractions of the screen (default: middle of the left edge, clear of the game's HUD). Easier to set by dragging in layout editing. |
| 3. Layout | HeightPercent | 22 | Height in percent of the screen height (10–60). |
| 3. Layout | Aspect | 1.3333 | Width divided by height: 1.33 is 4:3, 1 is square, 0.75 is taller than wide. |
| 3. Layout | Opacity | 0.9 | How solid the minimap is: 1 is fully solid, 0.2 is faint. |
| 3. Layout | ResetLayout | false | Set to true to put the minimap back in its default place and height; it turns itself off. |
| 4. Map | MapStyle | Drawn | `Drawn`: the drawn map (ground colours, water, hillshade) with the game's real trees and structures seen from above. `Satellite`: the hole as seen from above. `Plain`: the drawn map only. Changes at once. |
| 4. Map | MapStyleKey | F6 | Key that steps the map style Drawn, Satellite, Plain. Empty means no key. |
| 4. Map | RotateWithCamera | true | Turn the map with the camera; off keeps north up. |
| 4. Map | ZoomMetres | 160 | Metres of the hole shown from top to bottom (60–600), whatever `Units` is set to. |
| 4. Map | AutoZoomWhileAiming | true | Zoom out while lined up so the whole shot line fits. Needs `ShowShotLine`. |
| 4. Map | Hillshade | true | Shade slopes so hills and dips show. Drawn and Plain only; Satellite ignores it. Applies from the next hole. |
| 4. Map | ShowBoundary | true | Shade a narrow band (about 2 m) just inside the edge of the playable area. Shows in all three styles. Applies from the next hole. |
| 4. Map | ShowTreeShapes | false | Simpler drawing of trees, bushes and plants from sampled shapes; MapStyle is the usual way to see them (Drawn already shows the real ones). Shows in Drawn and Plain. Applies from the next hole. |
| 4. Map | ShowStructureShapes | false | Simpler drawing of buildings, rocks, tree trunks and bridges from sampled shapes; MapStyle is the usual way to see them (Drawn already shows the real ones). Shows in Drawn and Plain. Applies from the next hole. |
| 5. Markers | ShowOwnBall | true | Show your ball. |
| 5. Markers | ShowOtherPlayers | true | Show other players. Off also hides their balls. |
| 5. Markers | TeammatesOnly | false | In team matches, show only teammates and their balls; other matches show everyone. Needs `ShowOtherPlayers`. |
| 5. Markers | ShowOtherBalls | false | Show other players' balls. Needs `ShowOtherPlayers`. |
| 5. Markers | EdgePointers | true | Keep the flag, your ball and teammates on the edge when they are off the map. |
| 5. Markers | ShowItemBoxes | true | Show item boxes as small crates in the game's colours: blue-violet regular, salmon-orange mobility, yellow-orange jump; dimmed while refilling. |
| 5. Markers | ShowCheckpoints | true | Show checkpoints; yours is green. |
| 5. Markers | ShowJumpPads | true | Show jump pads as the game's amber five-sided pad with a chevron, pointing the way they launch you; a rounded square with a ring for pads that launch straight up. |
| 5. Markers | RedTeamColour | E8483EFF | Colour of the red team's markers and balls (RRGGBBAA; transparency is ignored). |
| 5. Markers | BlueTeamColour | 3E8EECFF | Colour of the blue team's markers and balls (RRGGBBAA; transparency is ignored). |
| 6. Shot Line | ShowShotLine | false | Show the shot line while lined up. The carry readout under the map works either way. |
| 6. Shot Line | ShowFlagTick | true | Mark the power that reaches the flag on the shot line. Needs `ShowShotLine`. |
| 6. Shot Line | ShowReachArea | false | Show the reach area once your ball has stopped and you are not lined up at it. |
| 6. Shot Line | ReachAreaDirections | 32 | Directions the reach area is worked out in (8–64). More is smoother but takes more work. |
| 7. Info Strip | ShowDistanceToPin, ShowWind, ShowCarry | true | What the strip under the map shows. |
| 7. Info Strip | Units | Game | `Game` (the units chosen in the game's own settings), `Metres` (wind in km/h) or `Yards` (wind in mph). |
| 8. Map Building | MapDetailOverride | 0 | Map sharpness in metres of ground per map pixel. 0 = automatic (matched to the screen height; changing the zoom or minimap size never rebuilds saved maps). 0.1–2 fixes it. Applies from the next hole. |
| 8. Map Building | MapBudgetMs | 2 | The most milliseconds per frame spent on a new hole's map; most of it is made in the background and needs none. Higher can finish it sooner but may stutter. Detail tiles use at most a quarter of each frame, up to this. |
| 8. Map Building | CacheAllHoles | false | Set to true to save every hole's map ahead of time (see [Saving every hole ahead of time](#saving-every-hole-ahead-of-time)). It turns itself off again. |
| 8. Map Building | WaterStepMetres | 0.05 | How far water and lava move before the map is recoloured (0.01–1 m), on holes where they can't be drawn live. Smaller follows the shoreline more closely. |
| 9. Troubleshooting | ClearMapCache | false | Set to true to delete the saved maps and overhead renders; it turns itself off. |
| 9. Troubleshooting | DebugDumpKey | (none) | Key that saves the current map as a PNG and logs a shot-line check. |
| 9. Troubleshooting | LogTimings | false | Write timing lines to the log (slow steps, long frames, map uploads, following the water), for troubleshooting stutter. |

Saved maps are kept in `BepInEx/cache/lmkHenlo-Minimap/`. When the minimap is large or zoomed in close, sharp detail
tiles are built for the area in view over the whole-hole map (nearest first, after the whole-hole map is done); they are
saved in `BepInEx/cache/lmkHenlo-Minimap/tiles/`, which is kept under 256 MB by deleting the least recently used tiles.

The overhead renders for Drawn and Satellite are saved too, so a hole you have played loads at once: whole-hole renders (for the first water level the hole gets renders at, and where lava rises and falls also without it) in `BepInEx/cache/lmkHenlo-Minimap/renders/` (kept under 1 GB) and tile renders with the tiles. `ClearMapCache` deletes them with the saved maps. Maps saved for an older game version or with other settings are not used, but stay in the folder until then.

### Saving every hole ahead of time

Each hole's map is built and saved the first time you play it. To have them all ready instead:

1. Set `CacheAllHoles` to true.
2. Host a lobby by yourself, set to invite only so nobody can join partway, and stay on the driving range.

After a 10-second countdown the game goes through every hole that isn't saved yet, moves on as soon as each is saved, and comes back to the driving range. A line at the top of the screen shows how far it is and about how long is left. No hole is finished, so nothing is scored or won, and your course choices stay as they were.

**Backspace** stops it, and so does going back to the driving range from the menu. If someone joins the lobby it stops and brings everyone back to the range. Holes saved so far are kept, and the next run skips them. Saved maps belong to one game version, map detail and set of map settings; after a change to any of those, run it again. All 99 holes together take about 11 minutes on a fast PC and roughly 450 MB (at 1440p).

## Limitations

- **Wind is not included.** The shot line and the reach area use the game's own prediction, which, like the power bar, leaves out wind. Use the wind badge to judge it.
- **Full swings show where the ball first lands, not where it stops.** Bounces and roll after landing are not predicted. Putts show where the ball stops.
- **Only the ground is tested along the flight.** Trees, props and buildings in the ball's path are not, so a shot can clip something the line passes over.
- **Some objects are not on the map.** Trees and solid structures are drawn (see above), but networked or moving things (traffic, carts, item boxes, jump pads, checkpoints, swinging hazards) are not part of the overhead view; item boxes, jump pads and checkpoints have their own markers.
- **The reach area goes beyond what the base game shows.** The game itself never shows how far your ball can go in every direction. It is off by default; switch it on with `ShowReachArea`.
- Not supported: VR, dragging with a gamepad (set the position in the config instead), and the effect of items on shots.

## Maintainers

[@lmkHenlo](https://github.com/lmkHenlo)

## Contributing

Ask questions and report bugs in [GitHub Issues](https://github.com/lmkHenlo/Minimap/issues). Pull requests are welcome. Before opening one, make sure the unit tests pass and the member check below finds everything. The mod must stay client-only: it may never send anything over the network. The one exception is `CacheAllHoles`, which uses the game's own host controls and only with nobody else in the lobby.

### Building

- Install the game and BepInEx 5.
- Build with PowerShell 7: `pwsh ./build.ps1 -BepInExCore "<r2modman profile>\BepInEx\core"`. The DLL is written to `bin/`.
- Package for Thunderstore with `pwsh ./package.ps1` (after building). The zip is written to `dist/`.
- Alternatively, build with the .NET SDK: `dotnet build Minimap.csproj -c Release -p:GameDir="<game folder>" -p:BepInExDir="<BepInEx folder>"`.

### Checks

`tools/Dev` is a small developer tool:

- `dotnet run --project tools/Dev -- test` runs the unit tests. They need no game.
- `dotnet run --project tools/Dev -- check "<game>\Super Battle Golf_Data\Managed"` confirms that the game still has every member the mod declares and, once the plugin is built (`bin/Release`), every game member the built plugin uses. Run it after each game update.
- `docs/ingame-checklist.md` lists the checks that need the game. Timing lines in the log need `9. Troubleshooting > LogTimings = true`.

## License

[MIT-0](https://github.com/lmkHenlo/Minimap/blob/main/LICENSE) © 2026 lmkHenlo
