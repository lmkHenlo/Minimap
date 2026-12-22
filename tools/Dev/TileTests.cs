using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Sharp detail tiles over the whole-hole map when zoomed in close.</summary>
    internal static partial class Tests
    {
        private static void TileTests()
        {
            // Detail level: two map pixels per screen pixel at the closest zoom, as a power of two.
            Check(Near(TileGrid.Level(100f, 860f), 0.0625f), "100 m over 860 px: 0.0625 m per pixel");
            Check(Near(TileGrid.Level(160f, 317f), 0.25f), "160 m over 317 px: 0.25 m per pixel");
            Check(Near(TileGrid.Level(120f, 860f), 0.0625f) && Near(TileGrid.Level(85f, 860f), 0.0625f),
                "nearby zooms share a level, so zooming a step doesn't rebuild every tile");
            Check(Near(TileGrid.Level(60f, 4000f), TileGrid.FinestLevel), "never finer than the finest level");
            Check(Near(TileGrid.Level(100f, 0f), 0f), "no view size yet: no level");

            // Shown only when the whole-hole map has under two map pixels per screen pixel and the tiles are really finer.
            Check(Near(TileGrid.FinestLevel, 1f / 32f), "the finest tiles are 1/32 m per pixel");
            Check(!TileGrid.ShouldShow(0.25f, 0.0625f, 160f, 317f), "a map built for this zoom needs no tiles at that zoom");
            Check(TileGrid.ShouldShow(0.49f, 0.125f, 107f, 860f), "a 0.49 m map at 107 m over 860 px is stretched: tiles");
            Check(!TileGrid.ShouldShow(0.49f, 0.125f, 600f, 860f), "zoomed out: the whole-hole map is sharp enough");
            Check(!TileGrid.ShouldShow(0.5f, 0.5f, 107f, 860f), "tiles no finer than the map: none");
            Check(!TileGrid.ShouldShow(0.5f, 0f, 107f, 860f), "no level: none");
            // 0.49 m at 620 m over 860 px is 0.68 screen pixels per map pixel (1.36 against the 2x target): between the thresholds.
            Check(TileGrid.ShouldShow(0.49f, 0.125f, 620f, 860f, true) && !TileGrid.ShouldShow(0.49f, 0.125f, 620f, 860f, false),
                "between the on and off points tiles stay as they were, so easing zoom doesn't flicker them");
            Check(!TileGrid.ShouldShow(0.49f, 0.125f, 800f, 860f, true), "well below the off point they go");

            // Layout: tiles of 256 px on a grid starting at the whole-hole map's corner.
            var grid = new TileGrid(new Rect(100f, 200f, 1000f, 700f), 0.25f, false);
            Check(Near(grid.TileMetres, 64f), "a 256 px tile at 0.25 m per pixel is 64 m");
            Check(grid.Columns == 16 && grid.Rows == 11, $"1000 x 700 m needs 16 x 11 tiles ({grid.Columns} x {grid.Rows})");
            Rect t = grid.TileRect(new TileKey(2, 1));
            Check(Near(t.xMin, 228f) && Near(t.yMin, 264f) && Near(t.width, 64f), "tile (2, 1) covers 228..292 x 264..328");
            MapRaster tr = grid.NewRaster(new TileKey(2, 1));
            Check(tr.Width == 256 + 2 * grid.Apron && tr.Rows == tr.Width, "a tile's raster has a border for edge work");
            Check(Near(tr.OriginWorld.x, 228f - grid.Apron * 0.25f) && Near(tr.OriginWorld.y, 264f - grid.Apron * 0.25f),
                "the border sits outside the tile");
            var finest = new TileGrid(new Rect(0f, 0f, 100f, 100f), TileGrid.FinestLevel, false);
            Check(grid.Apron * 0.25f >= MapRaster.ReachMetres && finest.Apron * TileGrid.FinestLevel >= MapRaster.ReachMetres,
                "the border covers everything an edge pixel looks at (blends and shading are measured in metres)");
            // Leaves shown: the border also covers the canopy's softening, 2R + 1 px with R = 1.5 m in whole pixels.
            bool canopyCovered = true;
            foreach (float level in new[] { TileGrid.FinestLevel, 0.0625f, 0.125f, 0.25f, 0.5f, 1f, 2f })
            {
                int r = Mathf.Max(1, Mathf.RoundToInt(MapRaster.CanopySoftMetres / level));
                var leafy = new TileGrid(new Rect(0f, 0f, 100f, 100f), level, true);
                canopyCovered &= leafy.Apron * level >= MapRaster.ReachPixels(level, true) * level && leafy.Apron >= 2 * r + 2 &&
                                 leafy.Apron >= new TileGrid(new Rect(0f, 0f, 100f, 100f), level, false).Apron;
            }
            Check(canopyCovered, "with leaves shown the border covers the canopy's softening at every level");
            Check(grid.Apron == 7 && finest.Apron == 35 && new TileGrid(new Rect(0f, 0f, 100f, 100f), 0.0625f, false).Apron == 19,
                $"leaves off: the border is as before (0.25 m: {grid.Apron}, 1/32 m: {finest.Apron})");

            // Which tiles to build: those the view's circle touches, nearest first, inside the map.
            var big = new TileGrid(new Rect(0f, 0f, 1024f, 1024f), 1f, false);
            var wanted = new List<TileKey>();
            big.Wanted(new Vector2(300f, 300f), 10f, wanted);
            Check(wanted.Count == 1 && wanted[0].Equals(new TileKey(1, 1)), "a small view inside one tile wants just that tile");
            big.Wanted(new Vector2(266f, 266f), 100f, wanted);
            Check(wanted.Count == 4 && wanted[0].Equals(new TileKey(1, 1)), $"near a corner: the four tiles there, the closest first ({wanted.Count})");
            big.Wanted(new Vector2(-50f, -50f), 80f, wanted);
            Check(wanted.Count == 1 && wanted[0].Equals(new TileKey(0, 0)), "nothing outside the map");

            // Memory: the least recently used tile goes first.
            var evicted = new List<string>();
            var lru = new TileLru<string>(3, v => evicted.Add(v));
            lru.Put(new TileKey(0, 0), "a");
            lru.Put(new TileKey(1, 0), "b");
            lru.Put(new TileKey(2, 0), "c");
            Check(lru.TryGet(new TileKey(0, 0), out string got) && got == "a", "a stored tile is found");
            lru.Put(new TileKey(3, 0), "d");
            Check(evicted.Count == 1 && evicted[0] == "b" && !lru.TryGet(new TileKey(1, 0), out _), "over capacity: the least recently used goes");
            lru.Clear();
            Check(evicted.Count == 4 && lru.Count == 0, "clearing releases every tile");

            // No seams: a tile comes out the same as that piece of one big map built from the same ground.
            var origin = new Vector2(10f, 20f);
            const float mpp = 0.5f;
            var field = new Rect(origin.x, origin.y, 4 * 16 * mpp, 3 * 16 * mpp);
            var small = new TileGrid(field, mpp, false, 16);
            var polygon = new List<IReadOnlyList<Vector2>> { new List<Vector2> { origin + new Vector2(3f, 2f), origin + new Vector2(29f, 5f), origin + new Vector2(25f, 22f), origin + new Vector2(4f, 20f), origin + new Vector2(3f, 2f) } };
            var style = new MapStyle { WaterHeight = 4.2f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Boundary = true };
            var whole = new MapRaster(4 * 16, 3 * 16, mpp, origin);
            BakeJob wholeJob = BakeAll(new BakeJob(0, whole, (x, y) => Ground(whole.PixelCentreWorld(x, y)), style, polygon));
            int worst = 0;
            for (int ty = 0; ty < 3; ty++)
            for (int tx = 0; tx < 4; tx++)
            {
                var key = new TileKey(tx, ty);
                MapRaster raster = small.NewRaster(key);
                BakeJob job = BakeAll(new BakeJob(0, raster, (x, y) => Ground(raster.PixelCentreWorld(x, y)), style, polygon));
                Color32[] tile = small.Crop(job.Output);
                for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    int gx = tx * 16 + x, gy = ty * 16 + y;
                    // The whole map's own outer edge has no ground beyond it to look at; tile seams are what matter.
                    if (gx < 2 || gy < 2 || gx >= whole.Width - 2 || gy >= whole.Rows - 2)
                        continue;
                    Color32 a = tile[y * 16 + x], b = wholeJob.Output[gy * whole.Width + gx];
                    worst = Mathf.Max(worst, Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b))));
                }
            }
            Check(worst <= 2, $"tiles match the whole map at every pixel, edges included (worst difference {worst})");

            TileStyleTests();
        }

        /// <summary>Detail tiles in the map styles: keyed per style, Plain as before, stored only once composed.</summary>
        private static void TileStyleTests()
        {
            // GridKeyPerView: a style switch starts a fresh grid (and its own saved tiles); Plain keeps today's key.
            const int styleKey = 7 * 32 + 3;
            int plain = DetailTiles.GridKey(styleKey, MapView.Plain);
            int drawn = DetailTiles.GridKey(styleKey, MapView.Drawn);
            int satellite = DetailTiles.GridKey(styleKey, MapView.Satellite);
            Check(plain == styleKey, "Plain tiles keep today's grid key, so their saved tiles are today's");
            Check(drawn != plain && satellite != plain && drawn != satellite, "each map style has its own grid key");
            Check(DetailTiles.GridKey(styleKey + 1, MapView.Drawn) != drawn, "the drawn options still change the key in a style");
            Check(DetailTiles.GridKey(styleKey, MapView.Drawn) != DetailTiles.GridKey(styleKey + 1, MapView.Plain) &&
                  DetailTiles.GridKey(styleKey, MapView.Satellite) != DetailTiles.GridKey(styleKey + 2, MapView.Plain),
                "a style's key never matches another option set's Plain key");

            // Which style the tiles are built in: Plain when renders can't be made (or failed for this hole).
            Check(DetailTiles.TileView(MapView.Drawn, true, false) == MapView.Drawn, "renders work: tiles in Drawn");
            Check(DetailTiles.TileView(MapView.Satellite, true, false) == MapView.Satellite, "renders work: tiles in Satellite");
            Check(DetailTiles.TileView(MapView.Drawn, false, false) == MapView.Plain && DetailTiles.TileView(MapView.Satellite, false, false) == MapView.Plain,
                "renders unavailable: plain drawn tiles");
            Check(DetailTiles.TileView(MapView.Satellite, true, true) == MapView.Plain, "a tile's render failed on this hole: plain drawn tiles");
            Check(DetailTiles.TileView(MapView.Plain, true, false) == MapView.Plain, "Plain stays Plain");

            // PlainUnchanged: Plain tiles never get a style job (no renders asked for): the tile is the drawn crop as today.
            Check(!TileStyleJob.Wanted(MapView.Plain) && TileStyleJob.Wanted(MapView.Drawn) && TileStyleJob.Wanted(MapView.Satellite),
                "only Drawn and Satellite tiles are composed with renders");

            const int px = 8, n = px * px;
            var world = new Rect(10f, 20f, 8f, 8f);
            string nowhere = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "minimap-no-such-render-" + System.Guid.NewGuid().ToString("N") + ".png");
            Color32[] drawnPx = Pattern(n, 11), with = Pattern(n, 12), without = Pattern(n, 13);

            // WaitingTileNotStored, then StoredOnceComposed.
            RenderPair asked = null;
            var saved = new List<string>();
            var job = new TileStyleJob(MapView.Drawn, 5, 9, world, px, false, null, nowhere,
                (r, w, h, g, wk) => asked = new RenderPair(r, w, h, g, wk),
                (path, picture, w, h) => saved.Add(path));
            Check(job.NeedsDrawn, "a Drawn tile needs its drawn pixels");
            Check(Wait(() => { job.Step(); return asked != null; }), "no saved render: the tile's rect is rendered");
            Check(asked != null && asked.World == world && asked.Width == px && asked.Height == px && asked.Generation == 5 && asked.WaterKey == 9,
                "the render covers the tile's rect at its pixel size, for its hole and water level");
            job.SetDrawn(drawnPx);
            for (int k = 0; k < 20; k++) job.Step();
            Check(!job.Ready && job.Output == null && !DetailTiles.MayStoreStyled(job, 5, drawn, drawn),
                "a tile waiting for its render is not stored (the whole-hole map shows under it)");
            asked.With = (Color32[])with.Clone();
            asked.Without = (Color32[])without.Clone();
            asked.Done = true;
            Check(Wait(() => { job.Step(); return job.Ready || job.Failed; }) && job.Ready, "once rendered, the tile is composed");
            var cut = new Color32[n];
            SceneImage.Cutout(with, without, cut);
            var expected = new Color32[n];
            SceneImage.ComposeDrawn(drawnPx, cut, false, expected);
            Check(SameImage(job.Output, expected), "the stored tile is the drawn tile with the cut-out over it");
            Check(saved.Count == 1 && saved[0] == nowhere, "the tile's render pair is saved for next time");
            Check(DetailTiles.MayStoreStyled(job, 5, drawn, drawn), "a composed tile for this hole and grid is stored");
            Check(!DetailTiles.MayStoreStyled(job, 6, drawn, drawn), "a composed tile for the last hole is not stored");
            Check(!DetailTiles.MayStoreStyled(job, 5, drawn, satellite), "a composed tile for another style's grid is not stored");

            // Satellite tiles need no drawn pixels and use the boundary shade when given.
            RenderPair satAsked = null;
            var satJob = new TileStyleJob(MapView.Satellite, 5, 9, world, px, true, null, nowhere,
                (r, w, h, g, wk) => satAsked = new RenderPair(r, w, h, g, wk) { With = (Color32[])with.Clone(), Without = (Color32[])without.Clone(), Done = true },
                (path, picture, w, h) => { });
            Check(!satJob.NeedsDrawn, "a Satellite tile needs no drawn pixels");
            Check(Wait(() => { satJob.Step(); return satJob.Ready || satJob.Failed; }) && satJob.Ready, "a Satellite tile is composed from its render alone");
            var satExpected = new Color32[n];
            SceneImage.ComposeSatellite(with, null, satExpected);
            Check(SameImage(satJob.Output, satExpected), "boundary off: the Satellite tile is the render, daylit on a night hole");

            // LateRenderIgnored: a render landing for a tile that was replaced (cancelled) is never used.
            RenderPair lateAsked = null;
            var lateSaved = new List<string>();
            var late = new TileStyleJob(MapView.Drawn, 5, 9, world, px, false, null, nowhere,
                (r, w, h, g, wk) => lateAsked = new RenderPair(r, w, h, g, wk),
                (path, picture, w, h) => lateSaved.Add(path));
            late.SetDrawn(drawnPx);
            Check(Wait(() => { late.Step(); return lateAsked != null; }), "the replaced tile had asked for its render");
            late.Cancel();
            lateAsked.With = (Color32[])with.Clone();
            lateAsked.Without = (Color32[])without.Clone();
            lateAsked.Done = true;
            for (int k = 0; k < 50; k++) { late.Step(); System.Threading.Thread.Sleep(1); }
            Check(!late.Ready && late.Output == null && lateSaved.Count == 0 && !DetailTiles.MayStoreStyled(late, 5, drawn, drawn),
                "a late render for a replaced tile is ignored (not composed, saved or stored)");

            // A render for another hole or water level (or a failed one) is never composed into the tile.
            foreach ((int g, int wk, bool fail, string what) in new[] { (4, 9, false, "the last hole"), (5, 8, false, "an older water level"), (5, 9, true, "a failed (replaced) render") })
            {
                var stale = new TileStyleJob(MapView.Drawn, 5, 9, world, px, false, null, nowhere,
                    (r, w, h, _, __) =>
                    {
                        var p = new RenderPair(r, w, h, g, wk) { With = (Color32[])with.Clone(), Without = (Color32[])without.Clone(), Done = true };
                        if (fail) p.Fail();
                        return p;
                    },
                    (path, picture, w, h) => { });
                stale.SetDrawn(drawnPx);
                Check(Wait(() => { stale.Step(); return stale.Ready || stale.Failed; }) && stale.Failed && stale.Output == null,
                    $"a render for {what} is dropped and the tile is not composed");
                Check(stale.Dropped, $"a render for {what} counts as dropped (the tile is redone), not as a broken render");
            }

            // PairOutcome: what a finished pair means for its tile.
            RenderPair Landed(int g, int wk, int size)
            {
                var p = new RenderPair(world, size, size, g, wk) { With = new Color32[size * size], Without = new Color32[size * size], Done = true };
                return p;
            }
            Check(TileStyleJob.PairOutcome(Landed(5, 9, px), 5, 9, px) == TilePairOutcome.Use, "a finished pair for this tile is used");
            RenderPair replacedPair = Landed(5, 9, px);
            replacedPair.Fail();
            Check(TileStyleJob.PairOutcome(replacedPair, 5, 9, px) == TilePairOutcome.Dropped,
                "a failed pair (replaced, cleared, or the game not loaded) is dropped, not broken");
            Check(TileStyleJob.PairOutcome(Landed(4, 9, px), 5, 9, px) == TilePairOutcome.Dropped &&
                  TileStyleJob.PairOutcome(Landed(5, 8, px), 5, 9, px) == TilePairOutcome.Dropped,
                "a pair for another hole or water level is dropped");
            Check(TileStyleJob.PairOutcome(Landed(5, 9, px + 1), 5, 9, px) == TilePairOutcome.Broken, "a pair of the wrong size is broken");
            RenderPair halfPair = Landed(5, 9, px);
            halfPair.Without = null;
            Check(TileStyleJob.PairOutcome(halfPair, 5, 9, px) == TilePairOutcome.Broken, "a finished pair missing a layer is broken");

            // AfterStyleFailure: only real errors turn the hole's tiles plain; a dropped pair redoes its tile (a bounded number of times).
            Check(DetailTiles.AfterStyleFailure(true, true, 0) == StyleFailure.Retry, "a first dropped pair: the tile is redone");
            Check(DetailTiles.AfterStyleFailure(true, true, DetailTiles.TileRenderTries - 1) == StyleFailure.GiveUpTile,
                "dropped again: that tile is left to the whole-hole map at this water level, the others stay styled");
            Check(DetailTiles.AfterStyleFailure(false, true, 0) == StyleFailure.PlainForHole, "a broken render: the hole's tiles go plain");
            Check(DetailTiles.AfterStyleFailure(true, false, 0) == StyleFailure.None && DetailTiles.AfterStyleFailure(false, false, 0) == StyleFailure.None,
                "renders turned off: nothing to do here (the grid goes plain on its own)");

            // CachedWhileWaiting: while a tile waits for its render, other tiles already composed on disk still load.
            var waitingKey = new TileKey(2, 3);
            Check(DetailTiles.MayLoadCachedWhileWaiting(new TileKey(1, 3), waitingKey, false), "another tile with no known miss may load from disk meanwhile");
            Check(!DetailTiles.MayLoadCachedWhileWaiting(waitingKey, waitingKey, false), "the waiting tile itself is not loaded again");
            Check(!DetailTiles.MayLoadCachedWhileWaiting(new TileKey(1, 3), waitingKey, true), "a tile known missing from disk is not looked for again");

            // Tiles get no mipmaps from the compose job (the texture makes its own).
            ComposeJob noMips = ComposeJob.Start(MapView.Satellite, px, px, null, cut, false, with, null, buildMips: false);
            Check(Wait(() => noMips.Done) && noMips.Error == null && noMips.Mips == null && noMips.Output != null,
                "a compose job asked for no mipmaps builds none");

            // GridKeyInvariant: every drawn style key sits below the map style's offset, so keys never collide.
            var allFlags = new MapStyle { Hillshade = true, Boundary = true, Night = true, Foliage = true, Structures = true };
            Check(MapBuilder.StyleKey(allFlags) < 0x1000000, "the drawn style key stays below the grid key's map style offset");
        }

        private static BakeJob BakeAll(BakeJob job)
        {
            foreach (bool _ in job.Steps(new Stopwatch(), 1e6f)) { }
            return job;
        }

        /// <summary>Made-up ground for seam tests: curved regions, scattered speckle and slopes through the water line.</summary>
        private static (byte, float) Ground(Vector2 w)
        {
            int ix = Mathf.FloorToInt(w.x * 2f), iy = Mathf.FloorToInt(w.y * 2f); // pixel centres sit mid-cell: no rounding flips
            uint h = (uint)(ix * 73856093) ^ (uint)(iy * 19349663);
            TerrainLayer l = Mathf.Sin(w.x / 3f) + Mathf.Cos(w.y / 4f) > 0.4f ? TerrainLayer.Fairway : TerrainLayer.Rough;
            if ((w - new Vector2(28f, 34f)).sqrMagnitude < 30f) l = TerrainLayer.Green;
            if (h % 37 == 0) l = TerrainLayer.Sand;
            return ((byte)l, 4f + 1.5f * Mathf.Sin(w.x / 5f) + 0.05f * w.y);
        }
    }
}
