# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased

Planned as 0.1.0, the first release, once the in-game checks in `docs/ingame-checklist.md` pass.

### Added

- A frameless GTA V-style minimap that turns with the camera (or stays north-up), starts at the middle of the left edge clear of the game's HUD, fades with the game's HUD and hides while the game is paused.
- A stylised map of each hole built from the game's terrain data: fairway, green, rough, sand, paths, roads, ice, snow, water or lava at its current level (including separate pools with their own levels), hill shading and a soft shadow inside the playable area's edge. There are no outlines: ground types, shorelines and the edge blend into each other over about a metre (single-pixel noise cleaned away), and neighbouring surfaces on each course have clearly different colours, and the map's detail is twice what the minimap's size and closest zoom need (two map pixels per screen pixel, up to 4096 px a side, for crisp edges) (`Advanced > MapDetailOverride`, 0 = automatic). It is built a little per frame and saved, so each hole is built once. On a large minimap or at a close zoom, sharp detail tiles are built for the area in view and laid over it.
- Markers for you, teammates (team-coloured), opponents (fading with distance), your ball, other balls (optional), the flag, the tee, item boxes (crates in the game's colours for each type, dimmed while refilling), checkpoints (yours in green) and jump pads (the game's amber five-sided pad, pointing the way it launches you). The icons are an original set in a bold blip style: white or tinted shapes with black outlines. The flag, your ball and teammates stay on the map's edge when they are off it.
- An info strip under the map (PIN, wind, CARRY or ROLL) in the game's own HUD font, with a small copy of the game's wind badge turned to match the map. If the game's font or badge can't be found, it uses a bold outlined font and a drawn badge instead.
- Saved maps follow rising water and lava: holes whose level moves keep their terrain samples (compressed, a few MB) next to their saved map, so later visits recolour it as the level changes. The map follows the level in 5 cm steps, checked 10 times a second (`Advanced > WaterStepMetres`), pools included. Each step redraws only the shoreline, so the map keeps up with fast-rising lava even on big holes.
- A shot line taken from the game's own landing prediction, coloured by where the ball lands, with a dot for the power being charged and a tick for the power that reaches the flag. The map zooms out while you are lined up so the whole line fits. Off by default (`ShowRibbon`).
- A reach area showing how far your ball can go at full power in every direction, worked out with the game's own distance calculation. Off by default (`ShowReachFan`).
- Following lava and water is much cheaper on big maps and holes with pools, and new maps reach the screen over a few frames instead of one long one. Changing the zoom or minimap size no longer rebuilds saved maps.
- A full map of the whole hole while you hold C (`FullMapKey`): a large panel in the middle of the screen, turned so the tee is straight below the pin, with the same markers as the minimap.
- Spectating follows the player you watch: they are the arrow in the middle, PIN is measured from them, and their ball is shown. Watching the hole overview, the map follows the camera as before.
- Opponents hidden by a smoke bomb are never shown unless you are spectating them. Teammates stay on the map while smoke-bombed.
- The full map also opens with L3 on a gamepad (`FullMapButton`, any gamepad button), and can be set to open and close with a tap instead of being held (`FullMapMode = Toggle`).
- The full map zooms with the mouse wheel or the right stick, toward you (or the player you watch), with sharp detail when close; each opening starts at the whole hole. Swing pitch (and, on a gamepad, camera look) pauses while it is up.
- While spectating, a dashed aim line runs from the watched player's ball the way they aim (direction only), when the shot line setting is on.
- Item boxes, checkpoints and jump pads are picked up as the game creates them, so the scene is no longer searched for them when a hole loads and every few seconds during play.
- Smaller one-off pause when you first spawn: the map picture is set up at start-up, the game's wind readout is picked up as it appears instead of searched for, and the strip switches to the game's font one part per frame.
- Team colours can be changed: a hex code for each team (`RedTeamColour`, `BlueTeamColour`) recolours its markers and balls on the map. Empty keeps the usual red and blue.
- An info strip with the distance to the pin, the wind (km/h, or mph with yards), and the carry or roll of the shot being lined up, in metres or yards.
- Layout editing on F2: move, resize, zoom with the mouse wheel, and reset. The game's input is paused while editing.
- Settings in `BepInEx/config/com.henlosminimap.cfg`, editable in-game with ReConfig.
- A developer tool (`tools/Dev`) with unit tests and a check that the game still has every member the mod depends on.
