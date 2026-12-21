using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Lava rising and falling in the overhead styles without a new render.</summary>
    internal static partial class Tests
    {
        private static BakeJob Colour(MapRaster raster, float level, BakeBuffers into, bool sample)
        {
            var style = new MapStyle { WaterHeight = level, WaterType = OutOfBoundsHazard.Lava, Hillshade = true };
            Func<int, int, (byte, float)> ground = (x, y) => x < 8 ? (MapRaster.NoTerrain, -10000f) : ((byte)1, x * 0.1f);
            var job = new BakeJob(1, raster, sample ? ground : null, style, null, buildMips: true, buffers: into);
            IEnumerator<bool> it = job.Steps(new Stopwatch(), 1000f).GetEnumerator();
            while (it.MoveNext()) System.Threading.Thread.Sleep(0);
            return job;
        }

        private static void MovingLavaTests()
        {
            const int w = 200, h = 70, n = w * h;
            Color32 rock = new Color32(90, 80, 70, 255), hot = new Color32(255, 150, 20, 255), tower = new Color32(40, 40, 60, 255);
            var dry = new Color32[n];
            var objects = new Color32[n];
            var lava = new Color32[n];
            var atRest = new Color32[n];
            // A tower that stands out of the lava at x 60..69; a boulder on the bed at x 20..29, under it at rest.
            for (int i = 0; i < n; i++)
            {
                int x = i % w;
                bool stands = x >= 60 && x < 70, bed = x >= 20 && x < 30;
                dry[i] = stands || bed ? tower : rock;
                objects[i] = new Color32(tower.r, tower.g, tower.b, (byte)(stands || bed ? 255 : 0));
                lava[i] = hot;
                atRest[i] = stands ? tower : x < 50 ? hot : rock;
            }
            var scene = new MovingScene(dry, objects, lava, lavaIsObject: true);
            var raster = new MapRaster(w, h, 1f, Vector2.zero);
            BakeJob drawn = Colour(raster, 5f, null, sample: true);
            Check(drawn.Completed && raster.ShoreReady, "lava: the drawn map is coloured");

            ComposeJob first = ComposeJob.StartMoving(MapView.Satellite, scene, raster, drawn.Output, false, atRest, null, null, null, null, null);
            Check(Wait(() => first.Done) && first.Error == null && first.Blocks == null && first.Moving, "lava: the first picture is made whole");
            Color32[] o = first.Output;
            Check(o[40].Equals(hot) && o[100].Equals(rock), "lava: over the ground below the level only");
            Check(o[25].Equals(hot), "lava: a boulder under it at rest stays under it");
            Check(o[2].Equals(hot), "lava: also where there is no terrain");

            // It rises 5 m: only the blocks the shoreline crossed are redone, and the result is what a whole redo gives.
            var buffers = new BakeBuffers(drawn.Output, drawn.Mips);
            BakeJob level = Colour(raster, 7f, buffers, sample: false); // the first recolour patches the picture it is given
            Check(level.InPlace && level.ChangedBlocks != null, "lava: the drawn map is patched");
            level = Colour(raster, 10.03f, buffers, sample: false);
            var blocks = level.ChangedBlocks;
            ComposeJob start = ComposeJob.StartMoving(MapView.Satellite, scene, raster, level.Output, false, atRest, null, null, null, null, null);
            Wait(() => start.Done);
            level = Colour(raster, 12f, buffers, sample: false);
            blocks = level.ChangedBlocks;
            int marked = 0;
            foreach (bool b in blocks) if (b) marked++;
            Check(marked > 0 && marked < blocks.Length / 2, $"lava: a step touches few blocks ({marked} of {blocks.Length})");
            ComposeJob patch = ComposeJob.StartMoving(MapView.Satellite, scene, raster, level.Output, false, atRest, null, null, blocks, start.Output, start.Mips);
            Check(Wait(() => patch.Done) && patch.Error == null && ReferenceEquals(patch.Output, start.Output) && ReferenceEquals(patch.Blocks, blocks), "lava: a step patches the shown picture");
            ComposeJob whole = ComposeJob.StartMoving(MapView.Satellite, scene, raster, level.Output, false, atRest, null, null, null, null, null);
            Wait(() => whole.Done);
            Check(SameImage(patch.Output, whole.Output) && SameMips(patch.Mips, whole.Mips), "lava: patched and whole pictures are the same, smaller sizes too");
            Check(patch.Output[65].Equals(tower) && patch.Output[110].Equals(hot) && patch.Output[125].Equals(rock), "lava: a tower stands in it, and the shore has moved");

            // Drawn: the lava as the renders show it when it is one of the objects, else the drawn map's own.
            ComposeJob asRendered = ComposeJob.StartMoving(MapView.Drawn, scene, raster, level.Output, false, atRest, null, null, null, null, null);
            ComposeJob asDrawn = ComposeJob.StartMoving(MapView.Drawn, new MovingScene(dry, objects, lava, false), raster, level.Output, false, atRest, null, null, null, null, null);
            Wait(() => asRendered.Done && asDrawn.Done);
            Check(asRendered.Output[110].Equals(hot) && asRendered.Output[65].Equals(tower) && asRendered.Output[150].Equals(new Color32(level.Output[150].r, level.Output[150].g, level.Output[150].b, 255)),
                "lava: Drawn shows rendered lava and towers over the drawn ground");
            Check(asDrawn.Output[110].r == level.Output[110].r && asDrawn.Output[110].g == level.Output[110].g, "lava: or the drawn map's lava");

            ComposeJob wrong = ComposeJob.StartMoving(MapView.Satellite, scene, raster, level.Output, false, new Color32[3], null, null, null, null, null);
            Check(Wait(() => wrong.Done) && wrong.Error != null, "lava: pictures of another size are an error, not a crash");

            // The job that makes the scene: a surface that never showed can't be followed.
            var none = MovingSceneJob.Start((Color32[])dry.Clone(), (Color32[])dry.Clone(), new Color32[n], false);
            var some = MovingSceneJob.Start((Color32[])dry.Clone(), (Color32[])atRest.Clone(), lava, false);
            Check(Wait(() => none.Done && some.Done) && none.Scene == null && some.Scene != null && some.Scene.Fits(n), "lava: followed only when its surface rendered");

            // What is shown when.
            Check(MapBuilder.MoveAction(true, true, true, true) == MovingAction.Rest, "lava: at rest the render shows");
            Check(MapBuilder.MoveAction(false, true, true, true) == MovingAction.Follow, "lava: moving, or not rendered at the new level yet, it is followed");
            Check(MapBuilder.MoveAction(false, true, false, true) == MovingAction.Hold, "lava: the shown style waits for what following needs");
            Check(MapBuilder.MoveAction(false, true, false, false) == MovingAction.Rest, "lava: but a map with no style yet doesn't");
            Check(MapBuilder.MoveAction(false, false, false, true) == MovingAction.Rest, "lava: where it can't be followed, renders as before");
            Check(MapBuilder.AtRestIn(10f, 9.5f) > 0f && MapBuilder.AtRestIn(10.6f, 9.5f) <= 0f && MapBuilder.AtRestIn(0f, float.NegativeInfinity) <= 0f, "lava: at rest a second after its last step");
            Check(DetailTiles.ShowTile(true, true) && !DetailTiles.ShowTile(true, false) && DetailTiles.ShowTile(false, false), "lava: a sharp tile of another level never covers moving lava");
        }
    }
}
