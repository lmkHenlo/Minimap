using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Lava rising and falling in the overhead styles without rendering or colouring anything again.</summary>
    internal static partial class Tests
    {
        private static MapRaster Slope(int w, int h)
        {
            var raster = new MapRaster(w, h, 1f, Vector2.zero);
            var style = new MapStyle { WaterHeight = 5f, WaterType = OutOfBoundsHazard.Lava, Hillshade = true };
            var job = new BakeJob(1, raster, (x, y) => x < 8 ? (MapRaster.NoTerrain, -10000f) : ((byte)1, x * 0.1f), style, null);
            IEnumerator<bool> it = job.Steps(new Stopwatch(), 1000f).GetEnumerator();
            while (it.MoveNext()) System.Threading.Thread.Sleep(0);
            return raster;
        }

        /// <summary>
        /// What the graphics card draws at a pixel (see LavaPainter): the lava's picture where the depth there, mixed from
        /// the four cells round it, plus how far the level is over the reference is above zero.
        /// </summary>
        private static Color32 Seen(BigArray<Color32> ground, BigArray<Color32> over, LavaDepth depth, float level, int i, int w)
        {
            float u = (i % w + 0.5f - depth.World.xMin) / depth.World.width * depth.Width - 0.5f;
            float v = (i / w + 0.5f - depth.World.yMin) / depth.World.height * depth.Height - 0.5f;
            int x = Mathf.FloorToInt(u), y = Mathf.FloorToInt(v);
            float At(int cx, int cy) => LavaDepth.DepthOf(depth.Levels[0][Mathf.Clamp(cy, 0, depth.Height - 1) * depth.Width + Mathf.Clamp(cx, 0, depth.Width - 1)]);
            float d = Mathf.Lerp(Mathf.Lerp(At(x, y), At(x + 1, y), u - x), Mathf.Lerp(At(x, y + 1), At(x + 1, y + 1), u - x), v - y);
            return over[i].a > 127 && d + level - depth.Reference > 0.001f ? over[i] : ground[i];
        }

        private static void MovingLavaTests()
        {
            const int w = 200, h = 70, n = w * h, row = 35 * w;
            Color32 rock = new Color32(90, 80, 70, 255), hot = new Color32(255, 150, 20, 255), tower = new Color32(40, 40, 160, 255);
            BigArray<Color32> dry = new Color32[n];
            BigArray<Color32> lava = new Color32[n];
            BigArray<Color32> atRest = new Color32[n];
            // Ground rising 10 cm a pixel. A tower that stands out of the lava at x 60..69; a boulder on the bed at x 20..29, under it at rest.
            for (int i = 0; i < n; i++)
            {
                int x = i % w;
                bool stands = x >= 60 && x < 70, bed = x >= 20 && x < 30;
                dry[i] = stands || bed ? tower : rock;
                dry[i].a = (byte)(stands || bed ? 255 : 0); // how a render without lava comes: alpha for what is an object
                lava[i] = hot;
                atRest[i] = stands ? new Color32(40, 40, 160, 255) : x < 50 ? hot : rock;
            }
            Color32 Solid(Color32 c) => new Color32(c.r, c.g, c.b, 255);
            MapRaster ground = Slope(w, h);
            BigArray<bool> standing = LavaPicture.Standing(dry, atRest, null, w, 10, 1);
            Check(standing[row + 65] && !standing[row + 25] && !standing[row + 100], "lava: the tower stands out of it, a boulder under it doesn't");

            BigArray<Color32> a = new Color32[n];
            BigArray<Color32> b = new Color32[n];
            LavaPicture.Satellite(dry, standing, lava, null, a, b);
            LavaDepth depth = LavaDepth.Make(GroundGrid.From(ground), 5f, null);
            Color32 At(float level, int x) => Seen(a, b, depth, level, row + x, w);
            Check(At(5.05f, 40).Equals(hot) && At(5.05f, 100).Equals(rock), "lava: over the ground below the level only");
            Check(At(5.05f, 25).Equals(hot) && At(1f, 25).Equals(Solid(tower)), "lava: a boulder under it at rest comes out when it falls");
            Check(At(5.05f, 2).Equals(hot), "lava: also where there is no terrain");
            Check(At(12f, 65).Equals(Solid(tower)) && At(12f, 110).Equals(hot) && At(12f, 125).Equals(rock), "lava: a tower stands in it, and the shore has moved");
            bool exact = true;
            foreach (float level in new[] { 3.15f, 5.4f, 9.25f, 11.3f, 12.05f, 15.55f })
                for (int x = 10; x < w; x++)
                    if (!standing[row + x] && Mathf.Abs(x * 0.1f - level) > 0.11f)
                        exact &= At(level, x).Equals(hot) == x * 0.1f < level;
            Check(exact, "lava: at any level its edge is within a pixel of where the ground crosses it");
            var shade = new byte[n];
            for (int i = 0; i < n; i++) shade[i] = 128;
            BigArray<Color32> c = new Color32[n];
            LavaPicture.Satellite(dry, standing, lava, shade, a, c);
            Check(a[row + 100].r < 50 && c[row + 40].r < 135 && c[row + 40].a == 255 && c[row + 65].a == 0, "lava: the edge of the playable area is shaded on both pictures");

            // Drawn: the lava as the renders show it when it is one of the objects, else the drawn map's own, over drawn ground.
            var style = new MapStyle { WaterHeight = 5f, WaterType = OutOfBoundsHazard.Lava, Hillshade = true };
            LavaFollow.DrawnEnds ends = LavaFollow.MakeEnds(ground, style, new Vector2[0][]);
            Check(!ends.Dry[row + 40].Equals(ends.Wet[row + 40]) && !ends.Dry[row + 190].Equals(ends.Wet[row + 190]), "lava: the drawn map is made without any and with it everywhere");
            bool matches = true;
            foreach (float level in new[] { 5f, 12f })
            {
                style.WaterHeight = level;
                BigArray<Color32> o = new Color32[n];
                var plain = new MapRaster(w, h, 1f, Vector2.zero, ground.Layer, ground.Height);
                foreach (bool _ in plain.ComposeSteps(style, o, 64)) { }
                for (int x = 12; x < w - 4; x++)
                    if (Mathf.Abs(x * 0.1f - level) > 0.5f)
                        matches &= Seen(ends.Dry, ends.Wet, depth, level, row + x, w).Equals(o[row + x]);
            }
            Check(matches, "lava: Plain looks as if coloured for the level, away from the shore");
            LavaPicture.Drawn(ends.Dry, ends.Wet, dry, standing, lava, true, false, a, b);
            Check(At(12f, 110).Equals(hot) && At(12f, 65).Equals(Solid(tower)) && At(1f, 110).Equals(ends.Dry[row + 110]) && At(1f, 25).Equals(Solid(tower)), "lava: Drawn shows rendered lava and towers, and drawn ground where it has gone");
            LavaPicture.Drawn(ends.Dry, ends.Wet, dry, standing, lava, false, false, a, b);
            Check(At(12f, 110).Equals(ends.Wet[row + 110]) && At(12f, 65).Equals(Solid(tower)), "lava: or the drawn map's own lava");

            // A pool of its own: only its level counts inside it.
            var pool = new WaterPool(Matrix4x4.identity, new Vector2(100f, 0f), new Vector2(150f, 70f), 12.05f, OutOfBoundsHazard.Water);
            LavaPicture.Satellite(dry, standing, lava, null, a, b);
            depth = LavaDepth.Make(GroundGrid.From(ground), 5f, new[] { pool });
            Check(At(18f, 98).Equals(hot) && At(18f, 118).Equals(hot) && At(18f, 130).Equals(rock) && At(18f, 160).Equals(hot) && At(1f, 110).Equals(hot), "lava: a separate pool keeps its own level");
            MapStyle pooled = LavaPicture.AtLevel(new MapStyle { Pools = new[] { pool } }, LavaPicture.Below);
            Check(pooled.WaterHeight < -1e5f && pooled.Pools[0].Height < -1e5f && pooled.Pools[0].Type == OutOfBoundsHazard.Water && pool.Height == 12.05f, "lava: a map without it has none in its pools either");

            // The depth as the graphics card gets it.
            Check(depth.Levels.Length == UploadPlan.Levels(depth.Width, depth.Height) && depth.Levels[depth.Levels.Length - 1].Length == 1 && depth.Smaller.Length == depth.Levels.Length - 1, "lava: its depth comes in every size");
            bool halves = true;
            foreach (float f in new[] { 0f, 1f, -1f, 0.05f, -7.3f, 63.999f, 1000f, -1000f })
                halves &= Mathf.Abs(LavaDepth.FromHalf(LavaDepth.ToHalf(f)) - f) <= Mathf.Abs(f) / 1000f;
            Check(halves, "lava: depths survive as half floats");
            var odd = LavaDepth.Make(new GroundGrid(Vector2.zero, 1f, 3, 1, new[] { float.NaN, float.NegativeInfinity, 2f }), 5f, new[] { pool });
            Check(LavaDepth.DepthOf(odd.Levels[0][0]) == LavaDepth.Always && LavaDepth.DepthOf(odd.Levels[0][1]) == LavaDepth.Always && Near(LavaDepth.DepthOf(odd.Levels[0][2]), 3f), "lava: ground of no known height is under it");
            GroundGrid fine = GroundGrid.From(new MapRaster(100, 50, 0.1f, Vector2.zero, new byte[5000], new float[5000]));
            Check(Near(fine.Cell, 0.8f) && fine.Columns == 13 && fine.Rows == 7, "lava: its depth is kept small");

            BigArray<Color32> specks = new Color32[400];
            for (int i = 0; i < 400; i++) specks[i] = new Color32(9, 9, 9, (byte)(i % 7 == 0 || (i % 20 > 12 && i / 20 > 12) ? 255 : 0));
            BigArray<bool> left = LavaPicture.Standing(specks, specks, null, 20, 10, 4);
            Check(left[15 * 20 + 15] && !left[7] && !left[5 * 20 + 5], "lava: specks don't stand out of it, things do");
            // Pendulum (Dec 21): a rock past the boundary, hardly told from the empty background (alpha about half), over ground under the level.
            BigArray<Color32> faint = new Color32[400];
            BigArray<Color32> shown = new Color32[400];
            var below = new bool[400];
            for (int i = 0; i < 400; i++)
            {
                bool rockHere = i % 20 >= 8;
                faint[i] = new Color32(36, 34, 40, (byte)(i * 7 % 2 == 0 ? 126 : 132));
                shown[i] = rockHere ? faint[i] : hot;
                below[i] = true;
            }
            faint[45] = shown[45] = new Color32(9, 9, 9, 0); // one lone pixel without lava
            BigArray<bool> speckled = LavaPicture.Standing(faint, shown, null, 20, 10, 4), solid = LavaPicture.Standing(faint, shown, below, 20, 10, 4);
            int holes = 0;
            for (int i = 0; i < 400; i++) if (i % 20 >= 8 && !solid[i]) holes++;
            Check(!speckled[10] && holes == 0 && !solid[3] && !solid[45], "lava: where it was missing at rest over low ground, something covers it, whatever its colour");
            BigArray<bool> low = new GroundGrid(Vector2.zero, 2f, 2, 1, new[] { 1f, float.NegativeInfinity }).Under(0.5f, new Rect(0f, 0f, 4f, 2f), 4, 2);
            Check(!low[0] && !low[1] && low[2] && low[7], "lava: ground of no known height counts as low");
            Check(Near(DetailTiles.LevelOf(8000), 2f) && Near(DetailTiles.LevelOf(72546), 18f) && Near(DetailTiles.LevelOf(-3000 + 7), -0.75f), "lava: the level is read back from a render's key");
            bool refused = false;
            try { LavaPicture.Satellite(dry, standing, new Color32[3], null, a, b); }
            catch (ArgumentException) { refused = true; }
            Check(refused, "lava: pictures of another size are refused");
            Check(Near(new LavaLevels(1f, 2f, 3f).PoolDistance(new LavaLevels(9f, 2.5f, 1f)), 2f) && float.IsPositiveInfinity(new LavaLevels(1f).PoolDistance(new LavaLevels(1f, 2f))), "lava: how far pools moved is the furthest one's");
            Rect part = MapCompositor.Within(new Rect(10f, 20f, 30f, 40f), new Rect(0f, 0f, 100f, 80f));
            Check(Near(part.xMin, 0.1f) && Near(part.xMax, 0.4f) && Near(part.yMin, 0.25f) && Near(part.yMax, 0.75f), "lava: the depth is laid over the part of it the map covers");

            // What is made when.
            Check(!MapBuilder.RecolourNow(true, true, true, false, true) && !MapBuilder.RecolourNow(true, true, true, true, false), "lava: nothing is coloured again where it is drawn live");
            Check(MapBuilder.RecolourNow(true, false, true, true, true), "lava: but a saved map without its samples is still built");
            Check(!MapBuilder.RecolourNow(true, true, false, true, true) && MapBuilder.RecolourNow(true, true, false, true, false) && MapBuilder.RecolourNow(true, true, false, false, true), "lava: else Plain follows it in steps, and the overhead styles once it rests");
            Check(MapBuilder.AtRestIn(10f, 9.5f) > 0f && MapBuilder.AtRestIn(10.6f, 9.5f) <= 0f && MapBuilder.AtRestIn(0f, float.NegativeInfinity) <= 0f, "lava: at rest a second after its last step");
            Check(DetailTiles.ShowTile(true, DetailTiles.NoLavaKey) && !DetailTiles.ShowTile(true, 5000) && DetailTiles.ShowTile(false, 5000) && !DetailTiles.ShowTile(false, DetailTiles.NoLavaKey), "lava: sharp tiles without it show only under live lava");

            // Arrays used again.
            PictureArrays.Clear();
            BigArray<Color32> big = PictureArrays.Rent(PictureArrays.Smallest);
            PictureArrays.Return(big);
            PictureArrays.Return(big);
            Check(ReferenceEquals(PictureArrays.Rent(PictureArrays.Smallest), big) && !ReferenceEquals(PictureArrays.Rent(PictureArrays.Smallest), big), "arrays: one given back is handed out again, once");
            PictureArrays.Return(big);
            Check(PictureArrays.Rent(PictureArrays.Smallest + 1).Length == PictureArrays.Smallest + 1, "arrays: only ever of the length asked for");
            PictureArrays.Clear();
            Check(!ReferenceEquals(PictureArrays.Rent(PictureArrays.Smallest), big), "arrays: forgotten with the hole");
            PictureArrays.Clear();

            // Uploads: blocks far apart are separate pieces, near ones are one.
            var dirty = new bool[MipChain.BlocksAcross(3200) * MipChain.BlocksAcross(320)];
            for (int by = 0; by < 10; by++) dirty[by * 100 + 3] = dirty[by * 100 + 96] = true;
            long bytes = UploadPlan.Bytes(UploadPlan.Bands(3200, 320, dirty));
            Check(bytes < 200000, $"upload: two edges of a wide map cost {bytes} bytes, not the {3200 * 320 * 4} between them");
            var one = new bool[dirty.Length];
            one[3] = one[4] = true;
            int single = UploadPlan.Bands(3200, 320, one).Count;
            one[4] = false;
            one[9] = true;
            Check(UploadPlan.Bands(3200, 320, one).Count == single, "upload: near pieces go as one");
        }

        /// <summary>Getting the lava ready on a map the size of Arena's (once a hole, on workers), timed by hand: dotnet run -- lava.</summary>
        internal static void LavaTiming()
        {
            const int w = 3415, h = 2847, n = w * h;
            var raster = new MapRaster(w, h, 0.25f, Vector2.zero, new byte[n], new float[n]);
            BigArray<Color32> lava = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                float x = i % w - w / 2f, y = i / w - h / 2f;
                raster.Height[i] = Mathf.Sqrt(x * x + y * y) * 0.05f;
                lava[i] = new Color32(255, 150, 20, 255);
            }
            void Time(string what, Action make)
            {
                var t = Stopwatch.StartNew();
                make();
                Console.WriteLine($"{what}: {t.Elapsed.TotalMilliseconds:0} ms");
            }
            LavaDepth depth = null;
            Time("depth", () => depth = LavaDepth.Make(GroundGrid.From(raster), 40f, null));
            Console.WriteLine($"  {depth.Width} x {depth.Height}, {8.0 * depth.Width * depth.Height * 4 / 3 / 1e6:0.0} MB to the GPU");
            Time("drawn maps", () => LavaFollow.MakeEnds(raster, new MapStyle { Hillshade = true, WaterType = OutOfBoundsHazard.Lava }, new Vector2[0][]));
            Time("satellite pictures", () => LavaPicture.Satellite(lava, new bool[n], lava, null, new Color32[n], new Color32[n]));
        }
    }
}
