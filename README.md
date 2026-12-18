# Minimap

[![standard-readme compliant](https://img.shields.io/badge/readme%20style-standard-brightgreen.svg?style=flat-square)](https://github.com/RichardLitt/standard-readme)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://github.com/lmkHenlo/Minimap/blob/main/LICENSE)

See the whole hole at a glance: a Super Battle Golf minimap with every player, your ball and where your shot lands.

Minimap is a BepInEx 5 mod for Super Battle Golf 1.5.0-850. It runs only on your own game. It sends nothing over the network, and it works in any lobby, whether or not anyone else has it. Drag it anywhere, resize it, or hold a key for a full map of the hole.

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

- **The hole.** A flat, stylised map of the current hole: fairway, green, rough, sand, paths, roads, ice and snow, plus water or lava at its current level, with hill shading and the edge of the playable area. Each hole's map is built from the game's own terrain data the first time you play it, a little each frame, and saved so it loads at once next time.
- **You.** A white notched arrow that points where you are looking.
- **Other players.** Teammates appear as red or blue triangles and stay on the map's edge when far away. Opponents appear as smaller grey triangles that fade with distance. Other players' balls can be switched on.
- **Your ball.** A ring that pulses while the ball is moving, and stays on the map's edge when it is off the map.
- **The flag and tee.** The hole is a white disc with a flag on it; the tee is a tee peg.
- **The shot line (optional, off by default: `ShowRibbon`).** While you are lined up at your ball, a line shows where the ball lands at every power from none to full, coloured by the ground it lands on. Water, lava and out of bounds have their own colours. The line comes from the same prediction the game uses for the coloured bands on its power bar, so it updates at once when you change club, pitch, aim or form. While you charge, a dot shows where the current power lands, and a tick marks the power that reaches the flag.
- **The reach area (optional, off by default: `ShowReachFan`).** When you are away from your ball and it has stopped, a shaded area shows how far it can go at full power in every direction, tinted by where it would land.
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
[ShotRange]
ShowRibbon = true

[General]
FullMapMode = Toggle
```

- **F7** turns layout editing on and off. While editing:
  - the cursor is free and your golfer stops, as in the game's own menus, so clicks and keys don't reach the game;
  - drag the map to move it;
  - drag the yellow dot at its top-right corner to resize it;
  - use the mouse wheel over the map to zoom;
  - right-click the map for **Reset position**.

  When you let go, the map snaps to the screen edges and to a 1% grid. Press F7 again to play on.
- **ToggleKey** (no key by default) hides and shows the minimap.
- None of these keys, buttons or zoom controls do anything while you type in the chat, the dev console or a text box, so typing a word with a C in it never opens the full map.
- **Hold C** (`FullMapKey`), or **L3** on a gamepad (`FullMapButton`), for a full map of the whole hole on the left of the screen (`FullMapPosition` can put it in the middle or on the right), turned so the tee is straight below the pin. Let go to return to the minimap. Set `FullMapMode = Toggle` to tap once to open and again to close instead. While it is up, the mouse wheel (or the right stick up and down) zooms toward you, down to 40 m across; it opens at the whole hole each time. The wheel does not change your swing pitch while the full map is up, and on a gamepad the right stick does not turn the camera.
- **Spectating**: the map follows the player you watch (the arrow), with their ball. Watching the hole instead, it follows the camera. While they line up a shot, a dashed line runs from their ball the way they aim (direction only: the game does not share other players' shot distances). It shows when your shot line (`ShowRibbon`) is on.
- Opponents hidden by a smoke bomb are never shown unless you are spectating them. Teammates stay on the map while smoke-bombed.
- The minimap fades out with the game's HUD.

## Configuration

Settings are in `BepInEx/config/com.lmkhenlo.minimap.cfg`. They can also be changed in-game with any BepInEx config editor.

| Section | Setting | Default | What it does |
|---|---|---|---|
| General | Enabled | true | Show the minimap. |
| General | ToggleKey | (none) | Key that hides or shows the minimap, for example `M`. |
| General | FullMapKey | C | Hold to show the full map of the hole (tee below the pin). Empty means no key. |
| General | FullMapButton | LeftStickPress | Gamepad button for the full map: LeftStickPress, RightStickPress, or an Input System button name (South, Select, DpadUp...). Empty means no button. |
| General | FullMapPosition | Left | Where the full map sits: `Left` (clear of your golfer in the middle of the screen), `Centre` or `Right`. |
| General | FullMapMode | Hold | Hold: shown while held. Toggle: a press opens, the next press closes. |
| General | EditLayoutKey | F7 | Key for layout editing. (The game uses F1 and F2 for vote-kick votes.) |
| Layout | AnchorX, AnchorY | 0.02, 0.32 | Bottom-left corner, as fractions of the screen (default: middle of the left edge, clear of the game's HUD). |
| Layout | HeightPercent | 22 | Height as a percentage of the screen (10–60). |
| Layout | Aspect | 1.3333 | Width divided by height. |
| Layout | Opacity | 0.9 | How opaque the minimap is. |
| Layout | ResetLayout | false | Set to true to put the minimap back in its default place; it turns itself off. |
| Map | RotateWithCamera | true | Turn the map with the camera; off is north-up. |
| Map | ZoomMeters | 160 | Metres of the hole shown from top to bottom (60–600). |
| Map | AutoZoomWhileAiming | true | Zoom out while lined up so the whole shot line fits. Needs `ShowRibbon`. |
| Map | Hillshade | true | Shade slopes. Applies from the next hole. |
| Map | ShowBoundary | true | Shade the ground just inside the edge of the playable area (a soft shadow, about 2 m). Applies from the next hole. |
| Markers | ShowOtherPlayers | true | Show other players. |
| Markers | TeammatesOnly | false | In team matches, show only teammates. |
| Markers | ShowOtherBalls | false | Show other players' balls. |
| Markers | ShowOwnBall | true | Show your ball. |
| Markers | ShowItemBoxes | true | Show item boxes as small crates in the game's colours: blue-violet regular, salmon-orange mobility, yellow-orange jump; dimmed while refilling. |
| Markers | ShowCheckpoints | true | Show checkpoints; yours is green. |
| Markers | ShowJumpPads | true | Show jump pads as the game's amber five-sided pad with a chevron, pointing the way they launch you; a rounded square with a ring for pads that launch straight up. |
| Markers | EdgePointers | true | Keep the flag, your ball and teammates on the edge when they are off the map. |
| Markers | RedTeamColour | (empty) | Hex colour for the red team's markers and balls, for example `#E8483E`. Empty uses the usual red. |
| Markers | BlueTeamColour | (empty) | Hex colour for the blue team's markers and balls, for example `#3E8EEC`. Empty uses the usual blue. |
| ShotRange | ShowRibbon | false | Show the shot line while lined up. CARRY under the map works either way. |
| ShotRange | ShowReachFan | false | Show the reach area when away from your ball. |
| ShotRange | ShowFlagTick | true | Mark the power that reaches the flag. |
| ShotRange | FanDirections | 32 | Directions the reach area is worked out in (8–64). |
| InfoStrip | ShowDistanceToPin, ShowWind, ShowCarry | true | What the strip shows. |
| InfoStrip | Units | Metres | `Metres` or `Yards`. |
| Advanced | MapDetailOverride | 0 | Map detail in metres per map pixel. 0 = automatic (matched to the screen height; changing the zoom or minimap size never rebuilds saved maps). Applies from the next hole. |
| Advanced | MapBudgetMs | 2 | Milliseconds per frame spent building a new hole's map. Detail tiles use at most a quarter of each frame, up to this. |
| Advanced | WaterStepMetres | 0.05 | How far water and lava move before the map is recoloured (0.01–1 m). Smaller follows the shoreline more closely. |
| Advanced | ClearMapCache | false | Set to true to delete the saved maps; it turns itself off. |
| Advanced | DebugDumpKey | (none) | Key that saves the current map as a PNG and logs a shot-line check. |
| Advanced | LogTimings | false | Write timing lines to the log (slow steps, long frames, map uploads, following the water), for troubleshooting stutter. |

Saved maps are kept in `BepInEx/cache/lmkHenlo-Minimap/`. When the minimap is large or zoomed in close, sharp detail
tiles are built for the area in view over the whole-hole map (nearest first, after the whole-hole map is done); they are
saved in `BepInEx/cache/lmkHenlo-Minimap/tiles/`, which is kept under 256 MB by deleting the least recently used tiles.

## Limitations

- **Wind is not included.** The shot line and the reach area use the game's own prediction, which, like the power bar, leaves out wind. Use the wind badge to judge it.
- **Full swings show where the ball first lands, not where it stops.** Bounces and roll after landing are not predicted. Putts show where the ball stops.
- **Only the ground is tested along the flight.** Trees, props and buildings in the ball's path are not, so a shot can clip something the line passes over.
- **Free-standing props and trees are not on the map.** The map is built from terrain data. Roads, paths and building footprints the terrain marks are shown; other objects are not.
- **The reach area goes beyond what the base game shows.** The game itself never shows how far your ball can go in every direction. It is off by default; switch it on with `ShowReachFan`.
- Not supported: VR, dragging with a gamepad (set the position in the config instead), and the effect of items on shots.

## Maintainers

[@lmkHenlo](https://github.com/lmkHenlo)

## Contributing

Ask questions and report bugs in [GitHub Issues](https://github.com/lmkHenlo/Minimap/issues). Pull requests are welcome. Before opening one, make sure the unit tests pass and the member check below finds everything. The mod must stay client-only: it may never send anything over the network.

### Building

- Install the game and BepInEx 5.
- Build with PowerShell 7: `pwsh ./build.ps1 -BepInExCore "<r2modman profile>\BepInEx\core"`. The DLL is written to `bin/`.
- Package for Thunderstore with `pwsh ./package.ps1` (after building). The zip is written to `dist/`.
- Alternatively, build with the .NET SDK: `dotnet build Minimap.csproj -c Release -p:GameDir="<game folder>" -p:BepInExDir="<BepInEx folder>"`.

### Checks

`tools/Dev` is a small developer tool:

- `dotnet run --project tools/Dev -- test` runs the unit tests. They need no game.
- `dotnet run --project tools/Dev -- check "<game>\Super Battle Golf_Data\Managed"` confirms that the game still has every member the mod declares and, once the plugin is built (`bin/Release`), every game member the built plugin uses. Run it after each game update.
- `docs/ingame-checklist.md` lists the checks that need the game. Timing lines in the log need `Advanced > LogTimings = true`.

## License

[MIT](https://github.com/lmkHenlo/Minimap/blob/main/LICENSE) © 2026 lmkHenlo
