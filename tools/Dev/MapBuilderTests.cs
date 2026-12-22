using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The per-hole bake: it keeps to its frame budget, can be cancelled, and is cached by the right key.</summary>
    internal static partial class Tests
    {
        private static BakeJob SyntheticJob(int size)
        {
            var raster = new MapRaster(size, size, 1f, Vector2.zero);
            var style = new MapStyle { WaterHeight = 1f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Boundary = true };
            var square = new List<Vector2> { new Vector2(10, 10), new Vector2(size - 10, 10), new Vector2(size - 10, size - 10), new Vector2(10, size - 10), new Vector2(10, 10) };
            return new BakeJob(1, raster, (x, y) => ((byte)((x / 16 + y / 16) % 3), Mathf.Sin(x * 0.1f) * 3f + y * 0.01f), style, new List<IReadOnlyList<Vector2>> { square });
        }

        private static void MapBuilderTests()
        {
            // BakeCompletesUnderBudget
            BakeJob job = SyntheticJob(256);
            var budget = new Stopwatch();
            const float budgetMs = 0.5f;

            // One row of sampling, measured on its own, is the allowed overshoot.
            var rowTimer = Stopwatch.StartNew();
            for (int x = 0; x < 256; x++) { _ = ((byte)(x % 3), Mathf.Sin(x * 0.1f) * 3f); }
            double rowMs = rowTimer.Elapsed.TotalMilliseconds;

            int steps = 0;
            double worstMs = 0;
            IEnumerator<bool> it = job.Steps(budget, budgetMs).GetEnumerator();
            var giveUp = Stopwatch.StartNew(); // steps that only check on the worker are instant: wait on time, not count
            while (true)
            {
                budget.Restart();
                if (!it.MoveNext()) break;
                worstMs = Math.Max(worstMs, budget.Elapsed.TotalMilliseconds);
                steps++;
                if (giveUp.Elapsed.TotalSeconds > 20) break;
            }
            Check(job.Completed && job.Output != null && job.Output.Length == 256 * 256, "a 256 x 256 bake completes with a full image");
            Check(steps > 1, $"and takes more than one frame at 0.5 ms ({steps} steps)");
            // A composing step can run a few rows past the budget; allow a generous margin for a shared CPU.
            Check(worstMs < budgetMs + 8 * rowMs + 4.0, $"no step runs far past the budget (worst {worstMs:0.00} ms)");

            // BakeCancelsOnHoleChange (Review Focus 1)
            BakeJob cancelled = SyntheticJob(128);
            IEnumerator<bool> c = cancelled.Steps(budget, 0.01f).GetEnumerator();
            for (int i = 0; i < 3; i++) { budget.Restart(); c.MoveNext(); }
            cancelled.Cancel();
            budget.Restart();
            bool more = c.MoveNext();
            Check(!more, "a cancelled bake yields no more steps");
            Check(cancelled.Cancelled && !cancelled.Completed && cancelled.Output == null, "and produces no image");

            // RecomposeReusesSamples: a new water level recolours the same samples without sampling again,
            // and the boundary is not doubled (which would flip the even-odd inside test).
            BakeJob first = SyntheticJob(64);
            foreach (bool _ in first.Steps(new Stopwatch(), 1000f)) { }
            var square64 = new List<Vector2> { new Vector2(10, 10), new Vector2(54, 10), new Vector2(54, 54), new Vector2(10, 54), new Vector2(10, 10) };
            var sameStyle = new MapStyle { WaterHeight = 1f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Boundary = true };
            var again = new BakeJob(1, first.Raster, null, sameStyle, new List<IReadOnlyList<Vector2>> { square64 });
            foreach (bool _ in again.Steps(new Stopwatch(), 1000f)) { }
            bool identical = again.Completed;
            for (int i = 0; identical && i < first.Output.Length; i++)
                if (!Same(first.Output[i], again.Output[i])) identical = false;
            Check(identical, "recomposing the same samples with the same style gives the same image");
            sameStyle.WaterHeight = 100f;
            var flooded = new BakeJob(1, first.Raster, null, sameStyle, new List<IReadOnlyList<Vector2>> { square64 });
            foreach (bool _ in flooded.Steps(new Stopwatch(), 1000f)) { }
            Check(Same(flooded.Output[32 * 64 + 32], Palette.Water(OutOfBoundsHazard.Water, false)), "a higher water level floods the middle");

            // StyleKeySeparatesCover
            var plain = new MapStyle { Hillshade = true, Boundary = true };
            var cover = plain; cover.Foliage = true; cover.Structures = true;
            Check(MapBuilder.StyleKey(plain) != MapBuilder.StyleKey(cover), "maps with and without cover are saved apart");
            Check(MapBuilder.StyleKey(cover) == 6 * 32 + 1 + 2 + 8 + 16, "earlier 0.2.0 test maps rebuild");
            Check(MapBuilder.StyleKey(plain) != 4 * 8 + 3, "no 0.1.x saved map (style version 4) is reused");
            var onlyF = plain; onlyF.Foliage = true; var onlyS = plain; onlyS.Structures = true;
            Check(MapBuilder.StyleKey(onlyF) != MapBuilder.StyleKey(onlyS), "each setting has its own saved map");

            // GroundFirstThenCover
            Check(MapBuilder.NextAfterGround(true, true, true) == AfterGround.ShowThenCover, "with cover wanted, the ground shows first");
            Check(MapBuilder.NextAfterGround(true, true, false) == AfterGround.ShowAndSave, "without cover, as before");
            Check(MapBuilder.NextAfterGround(true, false, true) == AfterGround.Nothing && MapBuilder.NextAfterGround(false, true, true) == AfterGround.Nothing, "a stale or failed build shows nothing");

            // RebuildKeepsTheKeysStyle: a water rebuild draws the style the saved map's key was made for, new water only.
            var keyed = new MapStyle { WaterHeight = 1f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Boundary = true, Foliage = true, Structures = true };
            var now = new MapStyle { WaterHeight = 3f, WaterType = OutOfBoundsHazard.Lava, Pools = new List<WaterPool>(), Hillshade = false, Boundary = true, Night = true };
            MapStyle rebuilt = MapBuilder.WithWater(keyed, now);
            Check(rebuilt.WaterHeight == 3f && rebuilt.WaterType == OutOfBoundsHazard.Lava && ReferenceEquals(rebuilt.Pools, now.Pools), "a rebuild takes the new water, lava and pools");
            Check(MapBuilder.StyleKey(rebuilt) == MapBuilder.StyleKey(keyed), "and keeps the rest of the saved map's style");

            // RecolourKeepsTheKeysStyle: like a rebuild, a recolour keeps the shown map's style with the water refreshed.
            MapStyle recoloured = MapBuilder.RecolourStyle(true, keyed, now, true);
            Check(recoloured.WaterHeight == 3f && recoloured.WaterType == OutOfBoundsHazard.Lava && MapBuilder.StyleKey(recoloured) == MapBuilder.StyleKey(keyed),
                "a recolour takes the new water and keeps the shown map's style (settings changed mid-hole apply from the next hole)");
            Check(MapBuilder.StyleKey(MapBuilder.RecolourStyle(false, keyed, now, true)) == MapBuilder.StyleKey(now) && MapBuilder.RecolourStyle(false, keyed, now, true).WaterHeight == 3f,
                "no map pending for this hole: the current style");
            MapStyle coverGone = MapBuilder.RecolourStyle(true, keyed, now, false);
            Check(!coverGone.Foliage && !coverGone.Structures && coverGone.Hillshade == keyed.Hillshade, "trees and structures turned off since: recoloured without them");

            // GroundMipsOnlyWhenShown: a rebuild's ground picture that stays off screen needs no mipmaps.
            Check(MapBuilder.GroundNeedsMips(false, false) && MapBuilder.GroundNeedsMips(true, true) && !MapBuilder.GroundNeedsMips(true, false),
                "mipmaps for a shown ground picture or a map without cover, not for a hidden rebuild ground");

            // BakeStyleMaySave: a picture is saved only under the key of the style it shows.
            MapStyle drawn = MapBuilder.BakeStyle(keyed, keyed, true, out bool maySave);
            Check(maySave && drawn.Foliage && drawn.Structures, "the key's own style, cover working: drawn with cover and saved");
            drawn = MapBuilder.BakeStyle(keyed, keyed, false, out maySave);
            Check(!maySave && !drawn.Foliage && !drawn.Structures, "cover turned off since: drawn without it and never saved under the cover key");
            var otherSettings = keyed; otherSettings.Hillshade = false;
            MapBuilder.BakeStyle(keyed, otherSettings, true, out maySave);
            Check(!maySave, "a style that no longer matches the key is not saved under it");
            var plainKeyed = keyed; plainKeyed.Foliage = false; plainKeyed.Structures = false;
            MapBuilder.BakeStyle(plainKeyed, plainKeyed, false, out maySave);
            Check(maySave, "without cover wanted, cover being off changes nothing");

            // TileSavedOnlyUnderItsKey: a tile drawn with another style than its grid's key is never saved under that key.
            Check(DetailTiles.MaySaveTile(MapBuilder.StyleKey(keyed), MapBuilder.StyleKey(keyed)), "a tile drawn with its grid's style is saved");
            Check(!DetailTiles.MaySaveTile(MapBuilder.StyleKey(plainKeyed), MapBuilder.StyleKey(keyed)), "a tile without cover is not saved under the cover grid's key");

            // CacheKeyChangesWithInputs
            var cup = new Vector3(10f, 5f, 20f);
            string key = MapCache.Key("Course1_Hole3", "1.5.0-850", cup, 0.75f, 7);
            Check(key == MapCache.Key("Course1_Hole3", "1.5.0-850", cup, 0.75f, 7), "the same inputs give the same key");
            Check(key == MapCache.Key("Course1_Hole3", "1.5.0-850", cup + new Vector3(0.04f, 0f, 0f), 0.75f, 7), "a 4 cm cup wobble gives the same key");
            Check(key != MapCache.Key("Course1_Hole4", "1.5.0-850", cup, 0.75f, 7), "another scene, another key");
            Check(key != MapCache.Key("Course1_Hole3", "1.5.1-860", cup, 0.75f, 7), "another game version, another key");
            Check(key != MapCache.Key("Course1_Hole3", "1.5.0-850", cup + new Vector3(1f, 0f, 0f), 0.75f, 7), "the cup moved 1 m, another key");
            Check(key != MapCache.Key("Course1_Hole3", "1.5.0-850", cup, 0.5f, 7), "another resolution, another key");
            Check(key != MapCache.Key("Course1_Hole3", "1.5.0-850", cup, 0.75f, 8), "another style, another key");
            Check(key.Length == 40, "the key is a hex SHA-1");

            MapStyleStepTests();
        }

        /// <summary>Which picture each map style shows, and when a finished render is still the one wanted.</summary>
        private static void MapStyleStepTests()
        {
            // ComposeActionTable: Plain or no renders -> the drawn map; renders not ready -> what is on screen stays; ready -> compose.
            foreach (MapView view in new[] { MapView.Drawn, MapView.Satellite, MapView.Plain })
            foreach (bool ready in new[] { false, true })
            foreach (bool works in new[] { false, true })
            {
                ComposeAction expected = view == MapView.Plain || !works ? ComposeAction.ShowDrawn
                    : !ready ? ComposeAction.WaitThenCompose : ComposeAction.Compose;
                Check(MapBuilder.ComposeAction(view, ready, works) == expected,
                      $"style {view}, renders ready {ready}, renders work {works}: {expected}");
                ComposeAction late = expected == ComposeAction.WaitThenCompose ? ComposeAction.ShowDrawn : expected;
                Check(MapBuilder.ComposeAction(view, ready, works, gaveUp: true) == late, $"style {view}, renders ready {ready}, work {works}, waited too long: {late}");
            }

            // RenderIsCurrent: only a finished pair for this hole and this water level is used.
            var rect = new Rect(0f, 0f, 4f, 2f);
            RenderPair Finished(int generation, int water)
            {
                var p = new RenderPair(rect, 4, 2, generation, water) { With = new Color32[8], Without = new Color32[8], Done = true };
                return p;
            }
            Check(MapBuilder.RenderIsCurrent(Finished(3, 7), 3, 7), "a finished render for this hole and water level is used");
            Check(!MapBuilder.RenderIsCurrent(Finished(2, 7), 3, 7), "a render for the last hole is dropped");
            Check(!MapBuilder.RenderIsCurrent(Finished(3, 6), 3, 7), "a render for an older water level is dropped");
            Check(!MapBuilder.RenderIsCurrent(null, 3, 7), "no render, nothing to use");
            RenderPair waiting = Finished(3, 7);
            waiting.Done = false;
            Check(!MapBuilder.RenderIsCurrent(waiting, 3, 7), "a render still being read back is not used yet");
            RenderPair failed = Finished(3, 7);
            failed.Fail();
            Check(!MapBuilder.RenderIsCurrent(failed, 3, 7), "a failed (replaced or cleared) render is not used");
            RenderPair shortLayer = Finished(3, 7);
            shortLayer.Without = new Color32[7];
            Check(!MapBuilder.RenderIsCurrent(shortLayer, 3, 7), "a render whose layer is the wrong size is not used");

            // DrawnNeverPeeksThrough: a new drawn picture goes to the screen only when it is what the style shows.
            Check(MapBuilder.ShowDrawnNow(ComposeAction.ShowDrawn, false), "Plain or no renders: the drawn picture is shown");
            Check(!MapBuilder.ShowDrawnNow(ComposeAction.WaitThenCompose, false), "renders still coming: the drawn picture is never seen on the way");
            Check(!MapBuilder.ShowDrawnNow(ComposeAction.Compose, false), "renders at hand: nor before the style is composed");
            Check(!MapBuilder.ShowDrawnNow(ComposeAction.ShowDrawn, true), "lava drawn live: the drawn picture has its own and stays off");

            // ChangedBlocksOnlyOverDrawn: copying only changed blocks is right only over the drawn picture they patch.
            var blocks = new bool[4];
            Check(MapBuilder.DrawnBlocks(true, blocks) == blocks, "over the drawn picture, only its changed blocks are copied");
            Check(MapBuilder.DrawnBlocks(false, blocks) == null, "over a composed picture, the drawn picture is copied whole");
        }
    }
}
