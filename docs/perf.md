# Performance notes

Filled in from in-game sessions (see `docs/ingame-checklist.md`).

## Map bake times (first visit, MapBudgetMs = 2)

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
`dotnet tools/Dev/bin/Release/net8.0/HenlosMinimap.Dev.dll render out.rgb 2048` reproduces this.

## Frame time (Task 10)

| Scenario | Mod off: avg / 1% low (ms) | Mod on: avg / 1% low (ms) |
|---|---|---|
