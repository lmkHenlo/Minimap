# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.2.0] - 2027-01-01

### Added

- Three map styles, switched with **F6** (`MapStyleKey`, empty turns the key off) or `MapStyle` in `4. Map`: **Drawn** (the default) lays the game's own trees and structures, seen from above with their shadows, over the drawn map; **Satellite** shows the hole as seen from above, scenery, water and the land beyond the playable area included; **Plain** is the drawn map alone, as in 0.1.0. The key shows the style's name in the chat box, on your screen only.
- The overhead views use a fixed light, so the map looks the same at any time of day and in any weather; on bright snow it is turned down so the snow keeps its detail. On night holes Drawn darkens trees and structures to match the map; Satellite stays daylit. Players, balls, carts, item boxes, effects and the hole's beam are left out.
- Inside the playable area, roofs, ceilings and high overhangs are cut away in the overhead views, so the ground below them shows; everything in the open stays as it is, shadows included. Bridges and platforms you can walk onto stay, and so do domes, towers and anything else that covers little ground. Where giant trees hide much of a hole (Timber, Tree House), they are cut off below their leaves over the playable area, and a soft shade shows how far they reach.
- Rising and falling lava moves smoothly in every style, and zoomed in close: the graphics card draws it at its real level every frame, so nothing is rendered, recoloured or uploaded again while it moves.
- On a hole's first visit the overhead views show a few seconds after it loads (up to about 10 on the biggest holes), usually before you tee off, and at once when the hole is saved. Satellite doesn't wait for the drawn map. Until a style is ready only the markers show, never another style; after 15 seconds the plain map fills in.
- Overhead renders are saved with the maps (whole-hole renders for a hole's first water level, and where lava rises and falls also the view without it, kept under 1 GB; tile renders with the tiles) and cleared by `ClearMapCache`. Zoomed in close, sharp tiles are rendered too. The render time is logged once per hole.
- `CacheAllHoles` in `8. Map Building` saves every hole's map ahead of time: host an invite-only lobby by yourself, and the game goes through the holes that aren't saved yet, one by one, and comes back to the driving range. Backspace stops it.
- If rendering isn't available, the map falls back to the plain drawn map and the log says so once.
- Optional simpler drawing of trees, bushes and plants (`ShowTreeShapes`) and of structures, trunks, poles and raised pieces (`ShowStructureShapes`) from sampled shapes, both off by default. On a hole's first visit the ground map appears first and these are added a moment later. Saved maps from 0.1.0 are rebuilt once, and changing either setting applies from the next hole.

### Changed

- A new hole's map is made in the background: its ground is read and its pictures are put together off the game's main thread, so it is ready sooner and the game stays smooth meanwhile.
- Distances and wind are shown in the units chosen in the game's own settings. Set `Units` to `Metres` or `Yards` to use others; `Yards` set in 0.1.0 is kept.
- While you edit the layout (F7), the chat box lists what you can do and how to finish, on your screen only.
- The minimap and the full map hide while the scoreboard is open, instead of covering part of it, and while the game's loading screen is up. They also hide while the quick chat is open, if they would lie over it.
- The settings file is easier to read: numbered sections in reading order (General, Full Map, Layout, Map, Markers, Shot Line, Info Strip, Map Building, Troubleshooting), related settings next to each other, and descriptions that say what the numbers mean, which settings need another one and how to name keys.
- Some settings have clearer names: `ShowRibbon` is now `ShowShotLine`, `ShowReachFan` is `ShowReachArea`, `FanDirections` is `ReachAreaDirections` and `ZoomMeters` is `ZoomMetres`.
- Team colours (`RedTeamColour`, `BlueTeamColour`) are colour settings with the usual red and blue as defaults, so config editors that support it show a colour picker.
- Settings from 0.1.0 are carried over to their new sections and names the first time the game starts; the old file is kept as `com.lmkhenlo.minimap.cfg.bak`.
- **License:** relicensed from MIT to MIT No Attribution (`MIT-0`).

### Fixed

- Detour and No Man's Land were drawn small on the full map, to fit in a long thin strip of their playable area that reaches hundreds of metres from the hole. The map now leaves that strip out.
- Moving, resizing or zooming the minimap in layout editing could stutter or freeze the game for a moment: the settings file was written at every step. It is now written once, when you leave layout editing.
- `TeammatesOnly` hid every other player in matches without teams (and while spectating); it now only applies in team matches.
- The minimap's keys and gamepad buttons (layout editing, full map, hide, dump) and its zoom no longer act while you type in the text chat, the dev console or any text box. Typing a word with a C in it no longer opens the full map.

## [0.1.0] - 2026-12-11

### Added

- A frameless minimap that turns with the camera (or stays north-up), starts at the middle of the left edge clear of the game's HUD, fades with the game's HUD and hides while the game is paused.
- A stylised map of each hole built from the game's terrain data: fairway, green, rough, sand, paths, roads, ice, snow, and water or lava at its current level (separate pools included), with hill shading and a soft shadow inside the playable area's edge. Each hole is built a little per frame the first time you play it and saved, so later visits load it at once. On a large minimap or a close zoom, sharp detail tiles are laid over the area in view.
- Saved maps follow rising and falling water and lava, redrawing only the shoreline as the level moves.
- Markers for you, teammates (team-coloured), opponents (fading with distance), your ball, other players' balls (optional), the flag, the tee, item boxes (in the game's colours for each type, dimmed while refilling), checkpoints (yours in green) and jump pads (pointing the way they launch you). The flag, your ball and teammates stay on the map's edge when they are off it.
- Team colours can be changed with a hex code for each team (`RedTeamColour`, `BlueTeamColour`); empty keeps the usual red and blue.
- An info strip under the map with the distance to the pin, the wind (km/h, or mph with yards), and the carry or roll of the shot being lined up, in metres or yards, using the game's own HUD font and a copy of its wind badge.
- A shot line from the game's own landing prediction, coloured by where the ball lands, with a dot for the power being charged and a tick for the power that reaches the flag; the map zooms out while you are lined up so it fits. Off by default (`ShowRibbon`).
- A reach area showing how far your ball can go at full power in every direction, worked out with the game's own distance calculation. Off by default (`ShowReachFan`).
- A full map of the whole hole, turned so the tee is straight below the pin, on the left of the screen by default (`FullMapPosition`: Left, Centre or Right): hold C (`FullMapKey`) or L3 on a gamepad (`FullMapButton`), or set `FullMapMode = Toggle` to tap it open and closed. The mouse wheel or right stick zooms it toward you; swing pitch, and camera look on a gamepad, pause while it is up.
- Spectating follows the player you watch, with their ball and, while they line up, a dashed line the way they aim (direction only; shown when the shot line is on).
- Opponents hidden by a smoke bomb are never shown unless you are spectating them; teammates stay on the map.
- Layout editing on F7: move, resize, zoom with the mouse wheel, and reset. Your golfer stops and the game's controls are paused while editing, as in the game's own menus.
- Settings in `BepInEx/config/com.lmkhenlo.minimap.cfg`, editable in-game with any BepInEx config editor. `Advanced > LogTimings` writes timing lines to the log for troubleshooting stutter.

[Unreleased]: https://github.com/lmkHenlo/Minimap/compare/v0.2.0...HEAD
[0.2.0]: https://github.com/lmkHenlo/Minimap/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/lmkHenlo/Minimap/releases/tag/v0.1.0
