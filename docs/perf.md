# Performance notes

Filled in from in-game sessions (see `docs/ingame-checklist.md`).

## First visit (0.2.0, measured Dec 31 and Jan 1)

All 99 holes built from nothing at play speed (`LogTimings` with `CacheAllHoles`), 240 fps, Ryzen 7 9850X3D and RTX 5080. The log's
`Map work on ...` lines give this for each hole.

| | Before | After |
|---|---|---|
| Map work, all holes | 1,056 s | 261 s |
| Main thread, a frame | 1.9 ms | 0.24 ms (0.38 at most on any hole) |
| Frames 15 ms or more over the usual | 185 | 3: two as a hole begins, one on Central Park with the minimap at 0.1 ms in it |
| Longest frame after a hole's first 0.1 s | 85 ms | 34 ms (that one), otherwise 10 ms |
| Garbage collections | 694 | 5 |
| `CacheAllHoles`, all holes | 33 min | 11.5 min |

What did it: renders are read back 2-6 MB a frame straight into memory of the mod's own (`Readbacks`); anything with a value per
pixel lives outside the collected heap (`BigArray`), since every 40 MB or so of garbage stopped the game for 10-40 ms; the ground
is read on a worker from the game's own arrays (`GroundReader`, checked against the game's lookups at 160 points a hole); one
whole-hole render a frame. A render's 4-6 ms on the main thread are mostly a wait: frames with one are no longer than others.
Not measured: slower graphics cards, which the renders themselves cost more.

## Map bake times (first visit, MapBudgetMs = 2; before 0.2.0)

| Course | Hole | Map size (px) | Bake time (s) | Done before tee-off? |
|---|---|---|---|---|
| (first session, before smooth edges; MapMetresPerPixel 0.75, then about 0.25) | Shallows | 581x794 | 1.3 | |
| | Driving range | 852x827 | 2.1 | |
| | Driving range | 2048x1988 | 10.2 | |
| | Cove | 2048x1025 | 5.9 | |
| | No Man's Land | 1754x2048 | 10.2 | |
| | Snow 8 | 1089x2048 | 5.4 | |
| | Grand Canal | 1151x1930 | 5.7 | |
| | Overlook | 1005x2048 | 5.0 | |
| | Mirage | 992x2048 | 4.6 | |

Smooth edges add composing work on top of terrain sampling. On a synthetic 2048x2048 hole (Release build, .NET 8, not
the game's Mono), composing took 205 ms before and 295 ms after; the speckle clean-up is about 75 ms of that. Most
pixels are inside one ground type and take the old fast path; only edge pixels are sub-sampled (4 x 4).
`dotnet tools/Dev/bin/Release/net8.0/Minimap.Dev.dll render out.rgb 2048` reproduces this.

Detail tiles are 256 px (260 with their border), so one is about 1/60th of a 2048 px map: roughly 0.1 s of work,
spread over the frame budget. A view filling an 860 px tall minimap at 0.125 m/px wants about 30-40 tiles; they are
built nearest first and saved, and PNG saving happens off the main thread.

## Double resolution (two map pixels per screen pixel, up to 4096 px)

The whole-hole map and the detail tiles now aim for two map pixels per screen pixel at the closest zoom, and the map
limit went from 2048 to 4096 px a side. Four times the pixels: composing a synthetic 4096 px hole took 5.35 s against
1.24 s at 2048 px (tools/Dev debug build, `render out.rgb 4096`), and terrain sampling grows the same way, so expect
first-visit builds of about 4x the times above (up to ~40 s at MapBudgetMs = 2). A 4096 px map is 64 MB of pixels
(about 85 MB on the GPU with mipmaps) plus a few hundred MB of working arrays while it builds. Watch the log for
`Slow step: building or loading the hole map` when a big map finishes or loads from the cache.

## Frame time (Task 10)

| Scenario | Mod off: avg / 1% low (ms) | Mod on: avg / 1% low (ms) |
|---|---|---|

## Load stutter

The mod logs `Slow step: <what> took N ms.` for any of its steps over 8 ms, and `Long frame: N ms, of which the
minimap used M ms.` for any frame over 50 ms (at most 60 lines a session). A long frame where the minimap used
little points at the game; a slow step names the part of the mod to look at.

- Map (first in-game log, Dec 11): finishing a new map took 55-184 ms in one frame (making the texture, CPU
  mipmaps and PNG encoding on the main thread; 184 ms for Gatehouse, 2167x3753), and on a lava hole every 0.25 m
  of rising lava cost an 18 ms step (allocating a 32 MB buffer, redrawing the boundary) plus a 58 ms upload.
  Starting a build allocated ~14 bytes per pixel on the main thread (25-55 ms). Now: arrays are made, the
  boundary drawn, colours composed and mipmaps built on a worker; the main thread samples terrain (budgeted) and
  only uploads finished pixels and mipmaps; recolours reuse the last picture's arrays; the PNG is saved in the
  background. In tools/Dev a 2048 x 2048 recolour's worst main-thread step went from 13.7 ms to under 4 ms, and
  creating a 4096 x 4096 raster from 77 ms to under 2 ms. Water that rises mid-build is applied afterwards
  instead of being dropped. Still to measure in game: the upload itself, and loading a big map from the cache.
- Saved maps (second log, Dec 11): reading one cost one main-thread step of 63.7 ms (Driving Range, 2554x2479)
  and 30.3 ms (Gatehouse, 1301x2252): Unity's LoadImage decodes PNGs only on the main thread. Now the mod's own
  PNG decoder (8-bit RGB/RGBA, every row filter) reads, decodes and mipmaps them on a worker; the main thread
  only uploads (about 13 ms for the biggest map, as after a build). If a worker can't decode (for example no
  zlib in the runtime), the log says `Saved maps will be read on the main thread (...)` and the old way is used.
- Following the water (log e338e10a, Dec 11): uploads were fine (0.2-1.2 ms), but every 5 cm step recoloured
  the whole map on the worker: 374 ms on Zig Zag (769x1384), about 655 ms on No Man's Land (1743x2035), so the
  map could only follow about 1.3 times a second. Now a level change redraws only the shoreline: pixels that turn
  to or from water plus the blend reach around them (nothing else can change; hill shading depends only on
  heights), and the mipmaps are patched only in the 32 px blocks touched. The result is bit-for-bit what a full
  recolour draws (checked in tools/Dev for rising, falling and pool levels, mipmaps included). In tools/Dev, a
  5 cm step on a 1600 x 1600 map took 61 ms instead of 1159 ms. The first recolour on a hole after building or
  loading its map is still a full one. Still to measure in game: the `(N shoreline-only)` colouring average.
- Map uploads (log Dec 11): every load or new map cost one 8-14 ms frame, the upload of a 25-36 MB texture.
  The map is now a GPU-only RenderTexture filled up to 4 MB per frame (Graphics.CopyTexture). Each frame's
  pieces are packed into one staging atlas 1024 wide and 64, 256 or 1024 rows tall, so at most 9 staging textures
  ever exist (log Dec 11 17:05Z: making one per band size cost the first lava steps 9-12 ms). The map goes in bands of 32 rows per mip level (`UploadPlan`); a lava step copies only the bands of
  blocks it changed. A 2788 x 3255 map takes about 13 frames to appear. Where region copies aren't supported, or
  anything fails, it falls back to the one-shot upload.
- Map detail no longer follows the zoom or minimap size (only the screen height), so changing them never
  rebuilds the saved maps.
- Lava on a big map (log Dec 11, No Man's Land 2788 x 3255): 180 ms per step, mostly one pass over all 9 M pixels
  to find the few that turn. Each 32 x 32 block now keeps its lowest and highest ground (inside pools and outside
  apart), and a step only looks at blocks whose range the level crossed. tools/Dev: a 5 cm step on 1600 x 1600
  looks at under 1/8 of the pixels; results stay bit-for-bit those of a full recolour.
- Lava on pool holes (log Dec 11, maps at 0.25 m/px): colouring per 5 cm step was 40 ms on Spire (no pools)
  but 691-972 ms on Brimstone, Courtyard and Jacuzzi, because every step tested every pixel against every pool's
  outline. The pool each pixel lies in is now worked out once and reused while the outlines stay put (only levels
  move). tools/Dev: 8 pools on 1200 x 1200, 528 ms per step before, about the same as no pools after.
- First spawn (log Dec 11): a 74 ms frame, 26.3 ms of it the minimap; "creating the minimap" alone 12.6 ms. The
  minimap is now made in the game's first frames (start-up, already about 1 s long), not on the first spawn, and
  timed in four parts (icons, canvas and markers, layout editor, info strip). Any long frame where the minimap
  used over 8 ms now lists its parts over 1 ms, so the rest of the 26 ms can be pinned down from the next log.
  The info strip no longer searches the scene for the game's wind HUD every 2 s while there is no hole.
- Icons: drawing the icon set took about 174 ms in one go on the main thread (measured in tools/Dev, .NET 8). They
  are now drawn on a worker thread and uploaded a few frames later; the minimap's markers appear a moment after it.

## Overhead renders (map styles)

From the log line `Rendered the overhead view in N ms (main thread M ms; Scene, WxH).`, written once per hole
(`LogTimings` on is not needed). N runs from the request to the finished picture: looking under the roofs, the renders and
reading them back, nearly all of it waiting. M is the main thread's time making the renders (five for a hole, three more for
each height its roofs are cut at; three in all where giant trees are cut), most of it also a wait, so it grows with the length
of a frame.

All 99 holes and the driving range, first visit at play speed, 240 fps (log Jan 1):

| | Middle | One in ten over | Longest |
|---|---|---|---|
| Rendered the overhead view | 1.2 s | 3.2 s | 5.7 s (Arena) |
| Main thread | 17 ms | | 73 ms |
| Drawn map built | 1.6 s | | 6.0 s (Arena) |

### First visits at 60 fps (log Jan 1)

Arena (3415 x 2847, Satellite, `MapBudgetMs` = 2), first visit, same PC:

| | 240 fps | 60 fps before | 60 fps now |
|---|---|---|---|
| Looking under the roofs | 3.9 s | 9.8 s | 5.2 s |
| Overhead view rendered | 5.7 s | 12.4 s | 7.8 s |
| Drawn map built | 6.0 s | 5.4 s | 5.5 s |
| Minimap on the main thread, per frame | 0.17 ms | 0.81 ms | 1.04 ms |
| Average frame | 4.2 ms | 16.6 ms | 16.6 ms |
| Slowest 1% of frames | 5.9 ms | 18.7 ms | 19.1 ms |

The roof search had 0.5 ms of every frame whatever the frame rate, so at 60 fps a quarter as much in a second. It now has
12% of the frame, from a quarter of `MapBudgetMs` (0.5 ms, as before at 240 fps) up to all of it (2 ms at 60 fps). The
search also waits for about 200 frames' worth of rays, which this doesn't change. What it finds is the same. Not
measured on a PC that only just reaches 60 fps.

## Sampled trees and structures pass (ShowTreeShapes / ShowStructureShapes on; first visit, MapBudgetMs = 2)

Fill in from the log line `Added trees and structures in N s (Scene).` on a hole's first visit (`LogTimings` on). The
ground map shows first; this is the extra time until the saved map is complete. Also note the worst frame while it runs.

| Course | Hole | Map size (px) | Added trees and structures (s) | Worst frame (ms) |
|---|---|---|---|---|
| | | | | |

## First spawn (Dec 11)

Logs showed about 9 ms of one-off minimap work in the frame you first spawn in: `drawing the minimap` about 4 ms and
`info strip` about 4-5 ms. The first was the map compositor being created on first draw, including its GPU check
(draw a small quad and read it back, which waits for the GPU); it is now created with the rest of the minimap at
start-up. The second was finding the game's wind readout (a scene-wide search, also repeated every 2 s while there
was a hole and no readout) and switching all four strip parts to the game's font at once; the readout now hands
itself over from its `Start` (a read-only Harmony postfix, with the search kept as a fallback), and the parts switch
one per frame.

## Item boxes, checkpoints and jump pads (Dec 11)

They were found with three scene-wide `FindObjectsByType` searches on each new hole (4-5 ms in the load frame, once
12.3 ms with a garbage collection inside it) and again every 3 s during play, each search making garbage. Now
read-only postfixes on each type's `Awake` and `OnDestroy` keep lists, and the tracker rebuilds its copies only when
those lists change. The search remains only as a fallback if the hooks can't be installed.

## Rising and falling lava (Dec 21)

Following the lava by patching the map on the CPU was smooth on small maps and bad on large ones: every step on a
gentle slope changed thousands of small blocks, each its own `Graphics.CopyTexture` for each of six mip levels, and
its lists and job objects set off a garbage collection every few seconds (29-39 ms each on this game's heap). Zoomed in
close, every tile in view was also rendered again each time the lava came to rest.

Now the map is kept without lava, with a second picture of the lava and a texture of how deep the ground is
(`LavaFollow`, `LavaPicture`). The compositor draws the lava where that depth plus the level is above zero
(`LavaPainter`: the UI shader's alpha clip writes a stencil, and the lava is drawn through it). Moving lava costs two
quads a frame and one number, no garbage and no uploads; tiles are made once, without lava, for every level.
Getting it ready happens once per hole on workers: on a map the size of Arena's, offline in a debug build, 0.2 s for the
depth, 0.3 s for Satellite's pictures and 13 s for the two drawn maps Drawn and Plain need. The depth texture goes up in one
frame (about 11 MB there). In the game (log Jan 1, saved maps of
Heatwave, Arena and Brimstone, 240 fps): 0.07-0.08 ms a frame for the whole minimap, no long frames and no garbage collections.
