# Minimap

[![license](https://img.shields.io/badge/license-MIT--0-blue.svg?style=flat-square)](https://github.com/lmkHenlo/Minimap/blob/main/LICENSE)

See the whole hole at a glance: a minimap with every player, your ball and where your shot lands. It works in any lobby, whether or not anyone else has it.

## Install

Install it with r2modman or Thunderstore Mod Manager, then start a round. The minimap appears on the left side of the screen.

To install by hand, install [BepInExPack](https://thunderstore.io/c/super-battle-golf/p/BepInEx/BepInExPack/) first, then put `Minimap.dll` in `BepInEx/plugins/lmkHenlo-Minimap/`.

## Controls

| Key | What it does |
|---|---|
| **Hold C** (L3 on a gamepad) | Opens the full map. Zoom with the mouse wheel, or the right stick up and down. |
| **F6** | Changes the map style. |
| **F7** | Edits the layout. Drag the map to move it, drag the yellow dot to resize it, scroll to zoom, and right-click for **Reset position**. Press F7 again when you're done. |

You can change these keys in the settings.

## On the map

- **You** are the white arrow. **Teammates** are red or blue, and **opponents** are grey.
- **Your ball** is the ring. It pulses while the ball moves.
- The flag, the tee, item boxes, checkpoints and jump pads have their own icons.
- **Under the map** are the distance to the pin, the wind, and how far your shot carries while you line up.

## Map styles

- **Drawn** (the default): a clean map with the real trees and structures on it.
- **Satellite**: the hole as it looks from above.
- **Plain**: the clean map alone.

The first time you play a hole, its map takes a few seconds to appear. After that it loads at once.

## Useful settings

Change them in your mod manager's config editor, or in `BepInEx/config/com.lmkhenlo.minimap.cfg`.

| Setting | What it does |
|---|---|
| `ShowShotLine` | Shows where your shot lands at every power while you line up. Off by default. |
| `ShowReachArea` | Shades how far your ball can go in every direction. Off by default. |
| `FullMapMode` | `Toggle` opens the full map with one press and closes it with the next. |
| `ToggleKey` | A key to hide and show the minimap. None by default. |
| `RotateWithCamera` | Turn it off to keep north at the top. |
| `ZoomMetres` | How much of the hole the minimap shows. Smaller is closer. |
| `TeammatesOnly` | Hides opponents in team matches. |
| `Units` | `Game` uses the units from the game's settings. `Metres` or `Yards` always uses those. |

Every setting is listed on [GitHub](https://github.com/lmkHenlo/Minimap#configuration).

## Save every map ahead of time (optional)

1. Set `CacheAllHoles` to true.
2. Host a lobby by yourself, set to invite only, and stay on the driving range.

The game goes through every hole, saves its map and comes back to the driving range. It takes about 11 minutes on a fast PC and roughly 450 MB (at 1440p). **Backspace** stops it.

## Good to know

- The shot line shows where a full swing first lands, and where a putt stops. Wind isn't included, and neither are trees or buildings in the way.
- Made for Super Battle Golf 1.5.1-868. VR is not supported.
- Updating from 0.1.0 keeps your settings. Each hole's map is made once again.

## Help

Report bugs and ask questions on [GitHub](https://github.com/lmkHenlo/Minimap/issues).
