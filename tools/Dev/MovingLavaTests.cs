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

        private static MovingScene Scene(Color32[] dry, Color32[] bare, Color32[] lava, bool lavaIsObject, MapRaster ground, Color32[] atRest, params WaterPool[] pools)
        {
            var style = new MapStyle { WaterHeight = 5f, WaterType = OutOfBoundsHazard.Lava, Hillshade = true, Pools = pools };
            MovingSceneJob job = MovingSceneJob.Start((Color32[])dry.Clone(), (Color32[])bare.Clone(), atRest, lava, lavaIsObject, ground, style, null);
            Check(Wait(() => job.Done) && job.Error == null, $"lava: the scene is made ({job.Error?.Message})");
            return job.Scene;
        }

        private static ComposeJob Step(MapView view, MovingScene scene, LavaLevels from, LavaLevels to, ComposeJob on = null)
        {
            ComposeJob job = ComposeJob.StartMoving(view, scene, from, to, false, null, null, on?.Output, on?.Mips);
            Wait(() => job.Done);
            return job;
        }

        private static void MovingLavaTests()
        {
            const int w = 200, h = 70, n = w * h;
            Color32 rock = new Color32(90, 80, 70, 255), hot = new Color32(255, 150, 20, 255), tower = new Color32(40, 40, 160, 255);
            var dry = new Color32[n];
            var bare = new Color32[n];
            var lava = new Color32[n];
            var atRest = new Color32[n];
            // Ground rising 10 cm a pixel. A tower that stands out of the lava at x 60..69; a boulder on the bed at x 20..29, under it at rest.
            for (int i = 0; i < n; i++)
            {
                int x = i % w;
                bool stands = x >= 60 && x < 70, bed = x >= 20 && x < 30;
                dry[i] = stands || bed ? tower : rock;
                bare[i] = rock;
                lava[i] = hot;
                atRest[i] = stands ? tower : x < 50 ? hot : rock;
            }
            MapRaster ground = Slope(w, h);
            MovingScene scene = Scene(dry, bare, lava, true, ground, atRest);
            Check(scene != null && scene.Fits(w, h) && !scene.Fits(h, w), "lava: and fits its map only");

            ComposeJob first = Step(MapView.Satellite, scene, null, new LavaLevels(5.05f));
            Check(first.Error == null && first.Blocks == null && first.Moving && first.Levels.Main == 5.05f, "lava: the first picture is made whole");
            Color32[] o = first.Output;
            Check(o[40].Equals(hot) && o[100].Equals(rock), "lava: over the ground below the level only");
            Check(o[25].Equals(hot), "lava: a boulder under it at rest stays under it");
            Check(o[2].Equals(hot), "lava: also where there is no terrain");

            // Up and down in steps: each patches the shown picture, touches few blocks, and matches a picture made whole.
            ComposeJob shown = first;
            bool same = true, few = true, patched = true;
            float at = 5.05f;
            foreach (float next in new[] { 5.4f, 5.41f, 9.25f, 12.05f, 11.3f, 3.15f })
            {
                ComposeJob step = Step(MapView.Satellite, scene, new LavaLevels(at), new LavaLevels(next), shown);
                ComposeJob whole = Step(MapView.Satellite, scene, null, new LavaLevels(next));
                same &= step.Error == null && SameImage(step.Output, whole.Output) && SameMips(step.Mips, whole.Mips);
                patched &= ReferenceEquals(step.Output, shown.Output) && step.Blocks != null;
                int marked = 0;
                foreach (bool b in step.Blocks ?? new bool[0]) if (b) marked++;
                if (Mathf.Abs(next - at) < 1f) few &= marked <= step.Blocks.Length / 3;
                shown = step;
                at = next;
            }
            Check(patched, "lava: every step patches the shown picture");
            Check(same, "lava: patched and whole pictures are the same, smaller sizes too");
            Check(few, "lava: a small step touches few blocks");
            ComposeJob none = Step(MapView.Satellite, scene, new LavaLevels(at), new LavaLevels(at), shown);
            Check(none.Blocks != null && !Array.Exists(none.Blocks, b => b), "lava: no move, nothing written");
            ComposeJob high = Step(MapView.Satellite, scene, null, new LavaLevels(12f));
            Check(high.Output[65].Equals(tower) && high.Output[110].Equals(hot) && high.Output[125].Equals(rock), "lava: a tower stands in it, and the shore has moved");

            // Drawn: the lava as the renders show it when it is one of the objects, else the drawn map's own, over drawn ground.
            Color32[] rendered = Step(MapView.Drawn, scene, null, new LavaLevels(12f)).Output;
            Color32[] drawn = Step(MapView.Drawn, Scene(dry, bare, lava, false, ground, atRest), null, new LavaLevels(12f)).Output;
            Color32[] low = Step(MapView.Drawn, scene, null, new LavaLevels(1f)).Output;
            Check(rendered[110].Equals(hot) && rendered[65].Equals(tower), "lava: Drawn shows rendered lava and towers");
            Check(!drawn[110].Equals(hot) && !drawn[110].Equals(low[110]) && drawn[150].Equals(low[150]), "lava: or the drawn map's lava, over its dry ground");
            Check(low[65].Equals(tower) && !low[110].Equals(rock), "lava: and the drawn ground where it has gone");

            // A pool of its own: only its level counts inside it.
            var pool = new WaterPool(Matrix4x4.identity, new Vector2(100f, 0f), new Vector2(150f, 70f), 0f, OutOfBoundsHazard.Lava);
            MovingScene pooled = Scene(dry, bare, lava, true, ground, atRest, pool);
            Color32[] p = Step(MapView.Satellite, pooled, null, new LavaLevels(18f, 12.05f)).Output;
            Check(p[99].Equals(hot) && p[118].Equals(hot) && p[130].Equals(rock) && p[160].Equals(hot), "lava: a separate pool keeps its own level");
            ComposeJob rise = Step(MapView.Satellite, pooled, null, new LavaLevels(18f, 12.05f));
            rise = Step(MapView.Satellite, pooled, new LavaLevels(18f, 12.05f), new LavaLevels(18f, 13.55f), rise);
            Check(SameImage(rise.Output, Step(MapView.Satellite, pooled, null, new LavaLevels(18f, 13.55f)).Output) && rise.Blocks != null, "lava: and rises on its own");

            MovingSceneJob wrong = MovingSceneJob.Start((Color32[])dry.Clone(), (Color32[])bare.Clone(), new Color32[3], lava, true, ground, new MapStyle(), null);
            Check(Wait(() => wrong.Done) && wrong.Error != null && wrong.Scene == null, "lava: pictures of another size are an error, not a crash");
            var specks = new Color32[400];
            for (int i = 0; i < 400; i++) specks[i] = new Color32(9, 9, 9, (byte)(i % 7 == 0 || (i % 20 > 12 && i / 20 > 12) ? 255 : 0));
            bool[] left = MovingScene.Standing(specks, specks, 20, 10);
            Check(left[15 * 20 + 15] && !left[7] && !left[5 * 20 + 5], "lava: specks don't stand out of it, things do");
            Check(Scene(dry, bare, new Color32[n], false, ground, atRest) == null, "lava: followed only when its surface rendered");
            Check(Near(new LavaLevels(1f, 2f).Distance(new LavaLevels(1.5f, 4f)), 2f) && float.IsPositiveInfinity(new LavaLevels(1f).Distance(new LavaLevels(1f, 2f))), "lava: the distance between levels is the furthest one's");

            // What is shown when.
            Check(MapBuilder.MoveAction(true, true, true, true) == MovingAction.Follow && MapBuilder.MoveAction(false, true, true, true) == MovingAction.Follow, "lava: followed as soon as it can be, still or moving");
            Check(MapBuilder.MoveAction(true, true, false, true) == MovingAction.Rest, "lava: the render shows until then");
            Check(MapBuilder.MoveAction(false, true, false, true) == MovingAction.Hold, "lava: if it moves first, the shown style waits");
            Check(MapBuilder.MoveAction(false, true, false, false) == MovingAction.Rest, "lava: but a map with no style yet doesn't");
            Check(MapBuilder.MoveAction(false, false, true, true) == MovingAction.Rest, "lava: where it can't be followed, renders as before");
            Check(MapBuilder.AtRestIn(10f, 9.5f) > 0f && MapBuilder.AtRestIn(10.6f, 9.5f) <= 0f && MapBuilder.AtRestIn(0f, float.NegativeInfinity) <= 0f, "lava: at rest a second after its last step");
            Check(DetailTiles.ShowTile(true, true) && !DetailTiles.ShowTile(true, false) && DetailTiles.ShowTile(false, false), "lava: a sharp tile of another level never covers moving lava");

            // Uploads: blocks far apart are separate pieces, not everything between them.
            var dirty = new bool[MipChain.BlocksAcross(3200) * MipChain.BlocksAcross(320)];
            for (int by = 0; by < 10; by++) dirty[by * 100 + 3] = dirty[by * 100 + 96] = true;
            long bytes = UploadPlan.Bytes(UploadPlan.Bands(3200, 320, dirty));
            Check(bytes < 200000, $"upload: two edges of a wide map cost {bytes} bytes, not the {3200 * 320 * 4} between them");
        }

        /// <summary>A step on a map the size of Arena's, timed by hand: dotnet run -- lava.</summary>
        internal static void LavaTiming()
        {
            const int w = 3415, h = 2847, n = w * h;
            var raster = new MapRaster(w, h, 0.25f, Vector2.zero, new byte[n], new float[n]);
            var lava = new Color32[n];
            for (int i = 0; i < n; i++)
            {
                float x = i % w - w / 2f, y = i / w - h / 2f;
                raster.Height[i] = Mathf.Sqrt(x * x + y * y) * 0.05f;
                lava[i] = new Color32(255, 150, 20, 255);
            }
            var scene = new MovingScene(w, h, new Color32[n], new bool[n], lava, true, raster.Layer, raster.Height, null, 0, new Color32[n], new Color32[n]);
            ComposeJob on = Step(MapView.Satellite, scene, null, new LavaLevels(40f));
            for (int k = 0; k < 6; k++)
            {
                float a = 40f + k * 0.05f;
                var t = Stopwatch.StartNew();
                on = Step(MapView.Satellite, scene, new LavaLevels(a), new LavaLevels(a + 0.05f), on);
                double ms = t.Elapsed.TotalMilliseconds;
                Console.WriteLine($"step {ms:0.0} ms, upload {UploadPlan.Bytes(UploadPlan.Bands(w, h, on.Blocks)) / 1e6:0.0} MB");
            }
        }
    }
}
