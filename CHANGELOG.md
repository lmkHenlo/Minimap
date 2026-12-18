# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.2.0] - 2026-12-18

### Added

- Trees, bushes and plants are drawn on the hole map as soft, darker green patches with gentle shading (tree canopies are soft patches); small bushes and thin hedges soften away (`ShowFoliage`).
- Structures (cranes, parked cars, boulders, cabins) and large rocks are drawn as a darker, less saturated version of the ground they stand on, with shaded edges. Small rocks, pebbles, props and short posts are left out. Tree trunks show as dark dots only when zoomed in close (or with leaves off), and lampposts and other tall thin posts as dots. Raised pieces such as bridges, sidewalks and barriers are tinted light stone. Trunks, poles and raised pieces follow `ShowStructures`. Trees go under once the water or lava rises past their tops, roughly (on slopes the edges can lag a little); a structure standing in water but taller than it is still drawn.
- On a hole's first visit the ground map appears as before, then the trees and structures are added and the map is saved, so later visits load it complete. Saved maps from 0.1.0 are rebuilt once. Changing either setting applies from the next hole and rebuilds that hole's saved map once.

### Changed

- The settings file is easier to read: numbered sections in reading order (General, Full Map, Layout, Map, Markers, Shot Line, Info Strip, Map Building, Troubleshooting), related settings next to each other, and descriptions that say what the numbers mean, which settings need another one and how to name keys.
- Some settings have clearer names: `ShowRibbon` is now `ShowShotLine`, `ShowReachFan` is `ShowReachArea`, `FanDirections` is `ReachAreaDirections` and `ZoomMeters` is `ZoomMetres`.
- Team colours (`RedTeamColour`, `BlueTeamColour`) are colour settings with the usual red and blue as defaults, so config editors that support it show a colour picker.
- Settings from 0.1.0 are carried over to their new sections and names the first time the game starts; the old file is kept as `com.lmkhenlo.minimap.cfg.bak`.

### Fixed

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
