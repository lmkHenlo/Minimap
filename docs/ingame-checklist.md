# In-game checks

These checks need the game. Tick them in a play session before a release. Checks that read timing lines
(`Slow step`, `Long frame`, `Map uploaded`, `Followed the water`) need `9. Troubleshooting > LogTimings = true`.

Install for testing: build with `pwsh ./build.ps1 -BepInExCore "<r2modman profile>\BepInEx\core"`, then copy
`bin\Minimap.dll` to `<r2modman profile>\BepInEx\plugins\lmkHenlo-Minimap\`.

## Quick pass before a release

About 15 minutes, with the package installed through r2modman. The sections below have the full checks.

- [ ] An install of the last release with changed settings, updated to this one: the log says `Moved N settings ...` (from 0.1.0) or nothing, and the settings are as they were.
- [ ] The log says `Minimap <version> loaded.`, with no `Not found in this version of the game` line and no warning or error from the minimap.
- [ ] A hole not saved yet, in each of the three styles (F6): the map is there by the time you can swing, the right way up, and every marker is where it should be.
- [ ] The full map: hold C, zoom in and out with the wheel, let go. Then the same with a gamepad (L3, right stick).
- [ ] Line up with `ShowShotLine` on and swing: the ball lands where the line says (calm wind), and CARRY reads right.
- [ ] `ShowReachArea` on: the reach area shows around your resting ball.
- [ ] F7: move, resize and zoom the map, right-click it for Reset position, F7 again. The chat box says how while you do.
- [ ] Type a C in the chat: no full map.
- [ ] Pause menu, scoreboard (opened, and by itself at the end of a hole), quick chat and loading screen: the map is out of the way, and comes back.
- [ ] A lava hole: the lava on the map moves with the game's.
- [ ] Someone else's lobby: players and balls show and follow, teammates in their colours; spectate someone after finishing.
- [ ] Back to a hole already played, after a restart: `map from cache (...)`, and the map is there at once.

## Task 1: Loads

- [ ] `LogOutput.log` shows `Minimap 0.2.0 loaded.` and no `Not found in this version of the game` lines.
- [ ] `BepInEx/config/com.lmkhenlo.minimap.cfg` exists with the defaults (EditLayoutKey = F7, Units = Game, ShowShotLine = false, ShowReachArea = false).
- [ ] With the defaults, no shot line or reach area appears, the map does not zoom out while lined up, and CARRY (or ROLL) still shows under the map while lined up. Switch `ShowShotLine` and `ShowReachArea` on for the shot line and reach area checks below.

## Task 4: Hole map bake

Set `9. Troubleshooting > DebugDumpKey` (for example `F9`) before the session.

- [ ] Play every hole of every course once. Press the dump key on each: every `BepInEx/Minimap_dump_<scene>.png` shows recognisable fairway, green, sand, water and the boundary.
- [ ] The log shows `Map built in N s` per hole, and every first-visit bake finishes before tee-off. Record the times in `docs/perf.md`.
- [ ] A second visit to a hole logs `map from cache`.
- [ ] Quitting to the menu while a map is building logs no exception.
- [ ] On a hole with rising water or lava, the map's water area follows the level.
- [ ] Inland ponds and pools (separate from the main water, like the pond beside the sand on the forest course) show as water or lava on the map, with their real shoreline.
- [ ] There are no white or light outlines anywhere: ground types and shorelines blend into each other over about a metre, with no stair steps or scattered single pixels, at the closest zoom (60 m) and the widest (600 m), while turning with the camera.
- [ ] The playable area's edge shows as a soft shadow on the inside, with no line; with `4. Map > ShowBoundary` off there is no shadow.
- [ ] Neighbouring surfaces are still easy to tell apart on every course (fairway, green, rough, sand, ash, road, ice and breakable ice), with no outlines to help.
- [ ] The map is the right way up (markers and the shot line agree with the ground). If the log says `Map pictures come out upside down on this GPU; correcting.`, note your graphics API.
- [ ] Zooming with the mouse wheel in edit mode, and the auto-zoom while lined up, never make the map shimmer or crawl.
- [ ] Make the minimap large (about 60% of the screen height) and zoom in close: the log shows `Detail tiles for ... at N m/px`, sharp tiles fade in around the centre first, and pipes, ridges and edges become crisp.
- [ ] There are no visible lines, rectangles or colour steps where tiles meet, or where tiles meet the whole-hole map, at any opacity setting.
- [ ] Tiles never flash: not while lining up (auto zoom), not while lava or water rises, not when turning or walking.
- [ ] Frozen Bay (Snow 3), playing or spectating: `Map built in` appears within about 15 s, the frame rate stays normal while it builds, and the game's memory does not climb (Task Manager: it stays roughly where it was before the hole).
- [ ] At the default size and zoom no detail tiles are built (no `Detail tiles` line).
- [ ] Full map, zoomed in a few ticks (not all the way): no `Detail tiles` building and no frame-rate drop; the whole-hole map shows. Zoomed all the way in: sharp tiles come in over a few seconds with only a small frame-rate dip (about a fifth at high frame rates).
- [ ] With the large, close-zoomed minimap, open and close the full map and zoom it in several times: each `Detail tiles ... at N m/px` line shows once per level on a hole (not on every switch), and switching back shows the tiles at once without a hitch.
- [ ] Moving across the hole: new tiles appear ahead without hitches; frame time stays steady while tiles are built (record in `docs/perf.md`).
- [ ] On a lava or rising-water hole, tiles keep showing while the level rises, with the lava at its real level over them.
- [ ] Revisiting a hole: tiles in view appear almost at once (loaded from `BepInEx/cache/lmkHenlo-Minimap/tiles/`).
- [ ] The log's `Building the map ... at N m/px` matches about (ZoomMetres / minimap height in screen pixels / 2), rounded to 0.05, unless the hole is too big for 4096 px. Record first-visit build times in `docs/perf.md`: about 4x the old ones is expected.
- [ ] At the default zoom, the map looks crisper than before (thin paths and shorelines clean, no shimmer when turning), and no detail tiles are needed unless you zoom in past the setting.

## Task 5: Minimap view

On three different holes, with `RotateWithCamera` on and then off:

- [ ] Walk to the cup and to the tee: the flag (white disc) and tee (tee peg) markers meet the local arrow at the real spots, within 2 m.
- [ ] Every icon is crisp with a clean black outline at 1080p and 1440p, at the default size and the largest minimap; straight-up pads and jump item boxes (both amber) are easy to tell apart.
- [ ] There is no dark frame round the minimap: the map runs to its square edges.
- [ ] In edit mode (F7) a thin square yellow outline shows round the map's edge, with no yellow tint over the map itself, on every hole and at every zoom.
- [ ] Spin the camera: with rotation on, the map turns and the arrow stays pointing up, and there is no N badge; with rotation off, the map stays north-up and the arrow turns.
- [ ] Your ball's ring pulses while the ball moves and sits still when it stops.
- [ ] The minimap fades out with the game HUD (hole overview, menus) and comes back with it.
- [ ] The toggle key (if set) hides and shows it.
- [ ] No exceptions in the log across a full match including hole changes.

## Item boxes and checkpoints

- [ ] Item boxes show as small crates where they are on the hole: blue-violet for regular, salmon-orange for mobility boxes, yellow-orange for jump boxes (check each colour matches the game's box).
- [ ] Taking a box dims its marker; it brightens back as the box refills, and is full again when the box reappears. Check this as a host and as a client.
- [ ] Checkpoints show as diamonds; after you pass one it turns green and the others stay grey. While spectating, the green one follows the player you watch.
- [ ] Boxes and checkpoints only show when on the map (no edge pointers), and draw under players, balls and the flag.
- [ ] Jump pads show as amber five-sided plates, the point and a thin chevron aimed the way the pad launches you (check against a few pads by using them); pads that launch straight up show a rounded square with a ring. The amber matches the pads in game.
- [ ] `ShowItemBoxes`, `ShowCheckpoints` and `ShowJumpPads` off hide them.

## Task 6: Other players

In a session with at least one other player:

- [ ] Their marker follows them smoothly.
- [ ] When they leave, their marker disappears at once.
- [ ] When they rejoin, a new marker appears where they are, with no glide across the map.
- [ ] Respawning: the marker jumps to the new spot. Spectating or hidden players have no marker.
- [ ] Team match: teammates show as red or blue triangles and stay on the rim when far away; opponents are smaller grey triangles that fade with distance.
- [ ] `TeammatesOnly` and `ShowOtherBalls` do what they say.

## Task 7: Shot line

- [ ] Line up at your ball on 3 holes: the shot line's colours run in the same order as the power bar's bands.
- [ ] While charging, the shot line, the flag tick and auto-zoom work; CARRY under the map follows the charge.
- [ ] The white tick sits where the power bar's flag icon sits (when the flag is within reach and in front).
- [ ] Switching to putter, Rocket Driver and giant form each redraws the line at once with its new length.
- [ ] Walking away from the ball: the line turns grey, then disappears after half a second.
- [ ] The map zooms out while lined up so the whole line fits, then eases back.
- [ ] Calm wind (2 or less): 5 full swings at different power. Each ball's first touchdown is within 3 m of the line's point at the released power. Record in `docs/accuracy.md`.

## Task 8: Reach area (fan)

With `DebugDumpKey` set:

- [ ] Line up at your ball and press the debug key: the log's `Shot check: largest difference` is 0.05 m or less, for a full swing and for a putt, on 3 holes.
- [ ] Walk away from your ball once it has stopped: the reach area appears around it, tinted by where full power lands.
- [ ] With `ShowShotLine` and `ShowCarry` both off, line up at the resting ball: the reach area hides, and comes back when you let go of aim.
- [ ] The log shows one `Reach area: 32 directions in N ms` line per change (new ball spot, pitch, club), not every frame, and N is under 2 ms. If it is not, set the `ReachAreaDirections` default to 16 and note it in the CHANGELOG.
- [ ] Frame time with the reach area showing and hidden differs by less than 0.1 ms.

## Task 9: Layout editing, info strip, units

- [ ] F7 frees the cursor and highlights the minimap with a yellow handle at its top-right corner.
- [ ] Dragging the map moves it; dragging the handle resizes it (shape kept); the mouse wheel over the map zooms; on release it snaps to edges and a 1% grid.
- [ ] While editing, clicking and holding never swings, walks, or uses an item, and the camera does not turn when the mouse moves.
- [ ] Hold a movement key (e.g. W), press F7 while still holding it, then let go: the golfer stops and stays still until editing ends. Same with the left stick on a gamepad.
- [ ] Open the pause menu, then press F7 and F7 again: the pause menu still works (closes, buttons respond) and movement comes back only when it closes.
- [ ] Right-click on the map shows "Reset position"; clicking it puts the map back at the middle of the left edge.
- [ ] A fresh install (delete `com.lmkhenlo.minimap.cfg`) starts the map at the middle of the left edge, clear of the progress bar, control prompts, swing power meter and swing-stance speed. Also open the text chat, the quick-chat menu and talk on voice chat, and check none of them sit under the map.
- [ ] F7 again locks the cursor and play carries on normally.
- [ ] The position and size are the same after restarting the game and after changing resolution.
- [ ] Opening the pause menu hides the minimap and its strip; closing it brings them back.
- [ ] The wind reads like the game's own (`29 km/h`); with Units = Yards it reads in mph.
- [ ] While spectating after finishing a hole, PIN shows the distance from the player being watched (not a huge number).
- [ ] The strip under the map shows PIN, the wind badge and speed, and CARRY (or ROLL for putts) while lined up; at the bottom edge of the screen it moves above the map.
- [ ] On a lava or rising-water hole (Gatehouse): the map follows the level as it rises with no `Slow step` over 8 ms and no visible hitch; the map's water stays in step with the game's.
- [ ] (Only where the lava is not drawn live, so not in the usual case.) Rising lava: the map's lava edge creeps smoothly (no jumps of several pixels) and keeps up with the game within a fraction of a second. When you leave the hole, the log says `Followed the water on ...: N recolours; upload X ms on average, Y ms at most`; note X and Y in `docs/perf.md` (under about 5 ms expected for 1-3 MP maps).
- [ ] Lava hole (Gatehouse), first visit: once the lava rises, the log says `Saved the terrain samples for Gatehouse...` once. Second visit: `map from cache (Gatehouse, ..., with samples)`, and the map follows the lava as it rises, with no `Slow step`.
- [ ] (Only where the lava is not drawn live, so not in the usual case.) Rising lava, shoreline-only: when you leave the hole, the log says `Followed the water on ...: N recolours (M shoreline-only)` with M = N - 1 or close to it, and the colouring average far below the earlier 374 ms (Zig Zag) and 655 ms (No Man's Land). The lava edge looks the same as before (soft shoreline, hill shading intact), with no blocky patches or seams where it has crept.
- [ ] A hole saved before this build (no samples): when its level first moves, the log says `The water level moved on ...: rebuilding its saved map to follow it.`; the old map stays on screen until the new one replaces it.
- [ ] Second visit to a hole: the log says `map from cache (...)` without "read on the main thread", the map is the right way up and matches the first visit, and no `Slow step` over about 15 ms comes from loading it. If the log says `Saved maps will be read on the main thread`, send the reason it gives.
- [ ] Loading into a match: no freeze when the minimap first appears (its icons may pop in a moment later). Send the log lines starting `Slow step:` or `Long frame:` from the first minute.
- [ ] The log says `Info strip: using the game's HUD font and wind badge.` once in a match, and the strip's text is in the game's rounded HUD font, readable over sand, snow and bright grass.
- [ ] The wind badge looks like the game's (top left): same background, arrow and outline, and its colours change with the game's as the wind picks up or the hole changes. With map rotation on, its arrow points the same way as the game's.
- [ ] Calm wind: the badge shows just its background and the text reads CALM.
- [ ] `Units = Game`: the strip changes at once when the game's distance unit (`m`, `yd`) or speed unit (`km/h`, `mph`) is changed, each on its own. `Units = Yards` shows `yd` and `mph` whatever the game is set to.
- [ ] Changing settings in a BepInEx config editor updates the minimap straight away.

## Full map, spectating, smoke bomb, load hitch (Dec 11)

- [ ] Hold C on a hole: a large map appears on the left of the screen, 2% in from the edge and clear of your golfer, with the whole playable area, the tee straight below the flag; the minimap and its strip are gone while it is up. Let go: the minimap is back where it was. C does nothing else in the game.
- [ ] `FullMapPosition = Centre` puts the full map in the middle and `Right` on the right; both take effect at once, even while it is open.
- [ ] Full map: your arrow is where you are and points where the camera looks; other players, balls, item boxes and jump pads are where they should be. It also opens with the minimap hidden by its toggle key, and not while editing the layout (F7).
- [ ] Spectate a player: the minimap centres on them (the white arrow, pointing the way they face), their ball is shown, PIN is their distance, and they aren't drawn a second time. Switch to another player: the map jumps to them. Watching the hole overview: the map follows the camera, no arrow.
- [ ] An opponent uses a smoke bomb: their marker disappears while they are invisible and comes back after. A teammate who uses one in a team game stays on the map. Spectating a smoke-bombed player still shows them.
- [ ] Load into a match: the log says `Slow step: creating the minimap: ...` (if any part is over 8 ms) at start-up, not when you spawn into the first hole. Any `Long frame` line where the minimap used over 8 ms lists its parts; send those lines.
- [ ] (Only where the lava is not drawn live, so not in the usual case.) Pool holes (Jacuzzi, Courtyard, Brimstone): the `Followed the water on ...` line's colouring average is far below the earlier 691-972 ms, and the pools still fill and drain correctly on the map.
- [ ] (Only where the lava is not drawn live.) Any lava hole: the colouring average is far below 180 ms (No Man's Land at 0.25 m/px), and the lava edge looks the same as before.
- [ ] Zoom in and out with the mouse wheel in edit mode (F7), or resize the minimap: on the next hole the log says `map from cache`, not `Building the map`.
- [ ] Loading a hole: no `Slow step: building or loading the hole map` over 8 ms; the map appears a few frames after the hole loads. The log never says `Uploading the map in pieces failed`.
- [ ] Rising lava: the edge still creeps smoothly, with no flicker, stale stripes or patches. Alt-tab out and back mid-hole: the map is still there (or the log says it was uploaded again).
- [ ] Load Brimstone twice: the log says `Map uploaded (...) in N frames, X ms at most in one (S staging textures).` with X under 8 and S at most 9, no `Slow step` in the first seconds of the lava rising, and any `Slow step` line says whether a garbage collection ran during it.

## Controls, team colours, full map zoom, watched aim line (Dec 11, second batch)

- [ ] Team match, `RedTeamColour = FFD700FF` and `BlueTeamColour = 00E5FFFF`: red-team markers and balls are gold, blue-team ones cyan, straight away. Set both back to their defaults (`E8483EFF`, `3E8EECFF`): the usual red and blue. A see-through colour (`FFD70033`) still draws solid. A bad code (`#12`) keeps the default and BepInEx's log says why.
- [ ] Gamepad: hold L3 on foot, the full map shows; let go, it goes. In a golf cart L3 still honks (and shows the map while held). `FullMapButton = Select`: Select opens the game's scoreboard too, which hides the map; `FullMapButton =` empty: no gamepad button.
- [ ] `FullMapMode = Toggle`: tap C (or L3), the map stays open; tap again, it closes. Opened, then F7 or the hole ending: it closes and stays closed until tapped again.
- [ ] Full map up, mouse wheel up: it zooms toward you in steps, and the map stays sharp when close (detail tiles). It stops at about 40 m across, and when you are near the hole's edge the view stops at the edge instead of showing beyond it. Wheel down: back to the whole hole and no further. Close and reopen: the whole hole again.
- [ ] Lined up to swing with the full map up: the wheel zooms the map but does not change your swing pitch; after closing, the wheel changes pitch again. Mouse look still turns the camera while it is up.
- [ ] Gamepad: full map up, right stick up and down zooms smoothly, and the camera does not turn; after closing, the right stick looks around again.
- [ ] The log has no `may also change swing pitch` or `will not be paused while the full map is up` warning.
- [ ] Spectate a player with `ShowShotLine = true`: while they line up, a white dashed line runs from their ball to the map's edge the way they aim, turning as they turn. It goes when they swing or stop aiming. `ShowShotLine = false`: no line. Not spectating: no line for anyone else.
- [ ] The aim line points where their ball actually goes (watch a full swing). Send a log line or screenshot if it is off by a fixed angle.
- [ ] Load into a match and spawn: the log's `Long frame` line at your first spawn no longer lists `drawing the minimap` (it was about 4 ms) and `info strip` is well under 4 ms, or there is no such line. At start-up there may be a `creating the minimap: map picture` part instead. The strip still switches to the game's font (`Info strip: using the game's HUD font and wind badge.`), on every hole.
- [ ] Item boxes, checkpoints and jump pads still show on every hole, including ones that appear partway through. The log never says `will be searched for in the scene`. On a hole load, `finding item boxes, checkpoints and jump pads` is no longer among the parts of a `Long frame` line (or well under the earlier 4-5 ms).
- [ ] During a vote-kick prompt, F2 votes "No" and does not open layout editing (F7 does).

## After the final review

- [ ] Line up, then let go of aim and walk away without swinging: the shot line turns grey and disappears within half a second, the map zooms back, CARRY leaves the strip, and the reach area appears around your ball.
- [ ] Join someone else's lobby as a client (not the host): other players and their balls appear on the map.
- [ ] Quit to the menu during a hole's overview (while its map is building). Later, play that hole again: the map is complete, with no grey band.
- [ ] Hit a shot: the reach area hides while the ball flies and comes back around the ball where it stops.

## Typing (0.2.0)

- [ ] Open the text chat and type a message with a C in it (and F7, if you can): the full map does not open, layout editing does not start, and the chat gets every letter. Send it: C opens the full map again.
- [ ] With `FullMapMode = Toggle`, open the full map, then open the chat: the map stays open, and the mouse wheel does not zoom it while you type. Close the chat: the wheel zooms again.
- [ ] Hold C for the full map, then open the chat with C still held: the full map closes.
- [ ] Open the dev console and type a C: the full map does not open.
- [ ] Open a BepInEx config editor and type a C into a text field: the full map does not open. Close the editor and press C in play: the full map opens (focus left in the closed editor does not block it).
- [ ] After typing in a BepInEx config editor and closing it, press F7 to edit the layout, then F7 again: editing ends.
- [ ] `LogOutput.log` has no `The minimap's keys can't check` lines.

## Settings (0.2.0)

- [ ] Start the game with a 0.1.0 settings file that has some changed values (layout, `FullMapMode`, `ShowRibbon = true`, `ZoomMeters`). The log says `Moved N settings from Minimap 0.1.0 ...` (40 when the team colours were empty, 42 when both were set); every value is the same under its new section and name (`ShowShotLine`, `ZoomMetres`); `com.lmkhenlo.minimap.cfg.bak` holds the old file.
- [ ] Restart: no `Moved` line, and the `.bak` file is unchanged.
- [ ] A 0.1.0 file with `RedTeamColour = #FFD700` loads as `FFD700FF`, and red-team markers are gold.
- [ ] `TeammatesOnly = true` in a match without teams: other players and their balls still show.
- [ ] The file has sections `[1. General]` to `[9. Troubleshooting]` in that order, and no old sections (`[General]`, `[Advanced]` ...).
- [ ] In an in-game config editor, the Minimap sections are in the same order as the file, and so are the settings inside each; the team colours show a colour picker.

## Map styles (0.2.0)

- [ ] F6 steps Drawn, Satellite, Plain and back to Drawn; the style you left it on is still there after a restart. With `MapStyleKey` empty, F6 does nothing; `MapStyle` in a config editor still switches it.
- [ ] Drawn with the defaults: real trees and structures with shadows, and no sampled shapes (`ShowTreeShapes` / `ShowStructureShapes` are off).
- [ ] Satellite matches the scenery, water and the land beyond the boundary included; the boundary band shows only with `ShowBoundary`.
- [ ] Plain looks the same as 0.1.0.
- [ ] The look is the same at any time of day, in any weather, and on a night hole (Drawn objects darkened to match the map; Satellite stays daylit).
- [ ] Zoomed in on Drawn and Satellite, the tiles are sharp and match the whole-hole map.
- [ ] Roofs: on Arena and Pendulum, Satellite and Drawn show the ground below the ceiling, lava included, with the floor drawn everywhere (no flat red or single-colour patches, no pieces of ceiling left inside the opening); on Brimstone, the ground below the castle spans and rock arches. The log says `Looking under the roofs on ...` once a hole, with how much of the map is covered.
- [ ] Bridges and raised platforms you play on still show, on every course, and buildings, trees and rocks in the open look as before. No visible rim where a roof was cut; walls, towers and cliffs past the boundary are whole.
- [ ] The log says `Rising and falling lava is drawn on the graphics card.` once a session. (If it says it can't be, the overhead styles wait until the lava rests, and Plain follows it in steps.)
- [ ] Moving lava (Pendulum, the lava islands): in all three styles the shoreline moves smoothly up and down and matches the game; towers and rocks that stand above it stay. With `LogTimings`, no long frames when it starts, moves or stops, and no `Map uploaded` lines while it moves.
- [ ] Moving lava zoomed in close: the sharp tiles stay while the lava moves over them, with no tile showing an old level, and none are made again when it stops.
- [ ] Pendulum in Satellite: no speckled lava on the rock at the map's lower right, outside the playable area; on Brimstone, none on the tower roofs and cliffs past the boundary.
- [ ] No Man's Land: the lava moves live in Satellite and Drawn, and the log has no `can't be followed` line (before Dec 21's fix its lava could not be rendered on its own).
- [ ] F6 on a lava hole: each style replaces the last one whole (no strips of both), with its lava in place from its first frame.
- [ ] First visit in Satellite: the overhead view shows within a few seconds (about 6 on Arena at 240 fps, 8 at 60), and until then only the markers, never the plain map. First visit in Drawn: the first map seen already has its trees and structures.
- [ ] Alt-tab out and back on a lava hole (or change the resolution): the map and its lava come back.
- [ ] Satellite tile edges: no visible seams in shadows or detail at the closest zoom.
- [ ] Zoomed in close on Drawn/Satellite: tiles fill in reasonably quickly; panning back over seen areas is quick.
- [ ] The render comes out the right way up (north at the top, matches the drawn map).
- [ ] Rising water or lava on a hole covers what it rises over, trees included, without another render.
- [ ] Change hole while a render is in progress: the new hole never shows the old hole's trees.
- [ ] No players, balls, carts, item boxes, effects or the hole beam in the renders.
- [ ] The log has one `Rendered the overhead view in N ms (main thread M ms; ...)` line per hole; record both numbers in `docs/perf.md`.
- [ ] After a restart, a hole played with Drawn or Satellite loads its saved render at once (no new `Rendered the overhead view` line), and a file in `renders/` was written for it (the mod's own PNG writer; check no `Could not save the map render` warning).
- [ ] The `renders/` folder stays under 1 GB (a `Deleted N old saved map files from renders.` line once it is full).
- [ ] Rising water on a hole adds no new file to `renders/` (only the hole's first level is saved).
- [ ] If a render for a new water level fails, the map falls back to the drawn picture rather than showing the old water.


## Overhead views after the saved-map audit (0.2.0)

- [ ] Drawn on desert and snow holes: trees, rocks and buildings are solid, with nothing of the drawn map showing through them, and their shadows are an even, soft darkening of the drawn ground with no mowing stripes in them.
- [ ] Drawn, rocks standing in water: no blue speckles around them.
- [ ] Magmaw, Archway, Uptown: where a roof is cut, the ground keeps its colour right up to the edge, which follows the roof and has no steps. Under it there are no shadows, and on holes mostly in the open it is a little darker.
- [ ] Downhill, Snow 4, Snow 15: no pale or shadowless patches in the open.
- [ ] Domes, towers, pillars, mushrooms, desert trees, huts and hollow rocks are whole, not cut open.
- [ ] Arena in Satellite: the lava around the platform is whole, with no straight-edged patch of bare ground or paler lava. The same on Chain Reaction, around the platforms. On holes whose lava moves, the `Looking under the roofs on ...` line says how high it gets, and every cut is at least 4 m above that.
- [ ] Sky Lane: the office building beside the road keeps its roof (there is no ground under it to show).
- [ ] Timber and Tree House: the whole hole shows, green and fairway included, with the lower trunks standing and a soft shade where the leaves are; the trees outside the playable area are whole. The log says `Giant trees on ...: the view is opened under them.` for these two holes only.
- [ ] No loose dark spots on the water away from what casts a shadow.
- [ ] Snow 4 in Satellite: slopes and tracks show in the snow, and the log says `... is bright: its overhead view is lit at N%.`
- [ ] Detour and No Man's Land fill the full map, with the cup and tee in view and nothing playable left out.
- [ ] A ball in the strip left off those two maps still counts as in bounds for the reach area.
- [ ] After saving every hole, `renders/` has one file per hole, volcanic ones included.
- [ ] No hitch when a hole's first overhead view is made (`LogTimings` on: no `Slow step` from the renders), and the memory used comes back down afterwards.

## Saving every hole (0.2.0)

- [ ] `CacheAllHoles = true` in the main menu: a line at the top says to host an invite-only lobby by yourself; it goes away after 15 seconds and nothing else happens.
- [ ] Hosting alone on the driving range: a 10-second countdown shows. Opening the menu holds it, Backspace cancels it, and the setting is false again.
- [ ] The run goes through the holes without a hitch between them: each shows the start of its fly-over, its map is saved, and the next loads without waiting for the rest. The line counts up, names the hole and gives a time left. Note the time for all holes and the memory used in `docs/perf.md`.
- [ ] Backspace partway (also while a hole loads): back on the driving range, `Saving every hole stopped. N holes saved.` in the log and on screen. Turning it on again starts with the holes that are left.
- [ ] At the end: back on the driving range, `Done. N holes saved.`; turned on once more it says every hole is saved already.
- [ ] Someone joins partway: everyone is brought back to the driving range, and matches can be started as usual.
- [ ] After a run, no stats, wins, bonus or achievements were gained, and the match setup shows the course and custom holes it showed before.
- [ ] Afterwards any hole loads its map at once (`map from cache (...)`), with no `Building the map for` or `Rendered the overhead view` lines.

## Messages (0.2.0)

- [ ] F6 on a hole or the driving range: `Minimap: Map style: ...` in the chat box half a second later. Pressed several times quickly, only the last style is posted.
- [ ] F7: one chat line says how to move, resize, zoom, reset and finish. It stays for as long as the layout is edited (wait 20 seconds), and fades within 2 seconds of F7 being pressed again. F7 again while it is fading brings the same line back. With `EditLayoutKey = F8` it says F8.
- [ ] With others chatting during layout editing: their messages show and fade as usual, and the help is still there or comes back within 5 seconds.
- [ ] With someone else in the lobby: they see none of these lines.
- [ ] `CacheAllHoles` still shows its progress on a line at the top of the screen.

## Scoreboard and loading screen (0.2.0)

- [ ] Open the scoreboard on a hole: the minimap and the line under it fade out as it comes up, and come back as it goes. Tapping it quickly leaves nothing half faded.
- [ ] Full map open (held, and with `FullMapMode = Toggle`), then the scoreboard: the full map goes too, and is back at the same zoom after. While the scoreboard is up the wheel doesn't zoom it.
- [ ] Zoomed in close on a saved hole: the map is as sharp as before right after the scoreboard goes, with no new `Rendered` lines in the log.
- [ ] End of a hole: the scoreboard comes up by itself and no map shows over it, nor over the loading screen, until the next hole.
- [ ] Minimap in its default place, open the quick chat (left or right arrow, or left or right on the D-pad): the map goes while it is open and comes back. With the minimap dragged to the right side of the screen it stays.
- [ ] Full map open on the left, then the quick chat: the full map goes, and is back at the same zoom after.
- [ ] Layout editing when a hole ends: it closes, keeping the changes.
- [ ] `LogTimings` on, drag, resize and zoom the minimap in layout editing for 10 seconds: no `Slow step: layout editing` but for one at most on leaving it (the file is written then). Restart the game: it is where you left it.
- [ ] The log has no line saying that hiding while the scoreboard or the loading screen is up was turned off.

## Trees and structures (0.2.0)

This section applies only with `ShowTreeShapes` / `ShowStructureShapes` turned on (both are off by default; the map styles above replace them).

Switch `9. Troubleshooting > LogTimings` on for the timing checks. Delete a hole's saved map, or play a hole for the first time, to see the first-visit steps.

- [ ] Copse: forests are soft darker-green patches with gentle shading (no hexagons or blocky edges) and no trunk dots under dense canopy. Trunks outside dense canopy show as dots only in a close-up, and never look enlarged.
- [ ] Beaches and rocky ground: no pebble confetti; big rocks stay as darker, desaturated ground colour with shaded edges.
- [ ] Compare against the first playtest screenshot: trees and structures look like part of the painted map.
- [ ] Crosswalk: barriers and sidewalks are tinted light stone across their whole surface (not just a thin ring at their edges), lampposts and poles are dots at any zoom (none showing through roofs or bridges above them), benches and short posts are gone, cranes and parked cars are a darker, desaturated version of the ground with shaded edges, and traffic is not drawn.
- [ ] A lava hole: structures vanish exactly as the lava rises past their top; a structure standing in the lava or water but taller than it is still drawn.
- [ ] A night hole: trees and structures use the night colours, like the ground.
- [ ] Zoom in on a low wall or fence crossing a tile edge: it isn't cut off at the edge.
- [ ] Small bushes and thin hedges soften away: decide whether that's the look you want.
- [ ] Thin straight fences: do they look the same at every zoom? (Decide whether they should.)
- [ ] `ShowTreeShapes = false`: after the next hole, canopies are gone and structures remain. `ShowStructureShapes = false`: after the next hole, structures, trunks, poles and raised pieces are gone and canopies remain. Each change rebuilds that hole's saved map once. With `ShowStructureShapes = false`, tree trunks and poles under a canopy show as canopy, not as bare-ground holes in it.
- [ ] First visit to a hole: the ground map appears first, then trees and structures. The log says `Added trees and structures in N s (Scene).`, followed by `Map built in N s (Scene).` (or check that the saved map's file in `BepInEx/cache/lmkHenlo-Minimap/` is newer than the `Added trees and structures` line).
- [ ] Second visit to the same hole: the map loads complete, with no `Added trees and structures` line.
- [ ] A saved map from 0.1.0 is rebuilt once (first visit shows ground, then cover), then loads complete.
- [ ] Item boxes, jump pads, checkpoints, the tee and the hole are not drawn as structures (non-networked markers need checking: no darker structure fill or dot under them). Traffic and carts are not drawn as structures either. An item box or cart under a tree leaves no square hole in the canopy.
- [ ] Objects under a networked parent are not drawn as structures, and nothing is cleared wrongly around the tee or hole.
- [ ] A ray that misses never shows a stale structure from elsewhere: on a big map, spot-check open ground next to structures.
- [ ] A paused zoomed-in tile scan (zoom out mid-scan, or open the full map then close it) gives no job-safety or physics warnings in the log.
- [ ] Change hole, or quit the game, during a scan: the log has no "leak" or "NativeArray" warnings.
- [ ] A rebuild (moving water on a hole whose saved map has no samples) keeps trees and structures on screen until the new map is ready.
- [ ] A fresh hole with moving water logs `Saved the terrain samples`, and the next visit recolours instead of rebuilding.
- [ ] If the game's layers can't be read or the scan fails, the map is built without trees and structures and the log says so once (for missing layers: `Trees and structures are off: the game's layers couldn't be found.`).
- [ ] No stutter while the cover pass runs: with `LogTimings` on, note `Added trees and structures` seconds per hole and check no frame goes over the budget while it runs. Record the numbers in `docs/perf.md`.
