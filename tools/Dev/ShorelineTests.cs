using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>
    /// Rising water recolours only the shoreline (seen in game: 374-656 ms of colouring per 5 cm step, redrawing the
    /// whole map): the result must match a full recolour exactly, mipmaps included, and cost far less.
    /// </summary>
    internal static partial class Tests
    {
        private static void ShorelineTests()
        {
            const int n = 320;
            var square = new List<Vector2> { new Vector2(12, 12), new Vector2(n - 12, 12), new Vector2(n - 12, n - 12), new Vector2(12, n - 12), new Vector2(12, 12) };
            var polygons = new List<IReadOnlyList<Vector2>> { square };
            System.Func<int, int, (byte, float)> ground = (x, y) =>
                ((byte)((x / 23 + y / 17) % 4), (x + y) * 0.02f + Mathf.Sin(x * 0.07f) * 1.5f + Mathf.Cos(y * 0.05f));
            var style = new MapStyle { WaterHeight = 3f, WaterType = OutOfBoundsHazard.Lava, Hillshade = true, Boundary = true };

            // Shown picture at 3.00 m, then the lava rises 5 cm.
            BakeJob shown = Run(new BakeJob(1, new MapRaster(n, n, 0.4f, Vector2.zero), ground, style, polygons, buildMips: true));
            var risen = style;
            risen.WaterHeight = 3.05f;
            var step = new BakeJob(1, shown.Raster, null, risen, polygons, buildMips: true, buffers: new BakeBuffers(shown.Output, shown.Mips));
            Run(step);
            BakeJob reference = Run(new BakeJob(1, new MapRaster(n, n, 0.4f, Vector2.zero), ground, risen, polygons, buildMips: true));
            Check(step.InPlace, "a level change with the same look recolours in place");
            Check(step.ChangedPixels > 0 && step.ChangedPixels < n * n / 10, $"only the shoreline changes ({step.ChangedPixels} of {n * n} pixels)");
            Check(ReferenceEquals(step.Output, shown.Output), "the shown picture's buffer is updated, not replaced");
            Check(SameAll(step.Output, reference.Output), "the picture matches a full recolour exactly");
            bool mipsSame = step.Mips.Length == reference.Mips.Length;
            for (int k = 0; mipsSame && k < step.Mips.Length; k++)
                mipsSame = SameAll(step.Mips[k], reference.Mips[k]);
            Check(mipsSame, "and so does every mipmap level");

            // Falling again, and a pool rising, stay exact.
            var fallen = risen;
            fallen.WaterHeight = 2.6f;
            var down = Run(new BakeJob(1, shown.Raster, null, fallen, polygons, buildMips: true, buffers: new BakeBuffers(step.Output, step.Mips)));
            BakeJob downRef = Run(new BakeJob(1, new MapRaster(n, n, 0.4f, Vector2.zero), ground, fallen, polygons, buildMips: true));
            Check(down.InPlace && SameAll(down.Output, downRef.Output), "a falling level recolours in place exactly too");
            var pooled = fallen;
            pooled.Pools = new List<WaterPool> { new WaterPool(Matrix4x4.identity, new Vector2(40f, 40f), new Vector2(90f, 90f), 3.2f, OutOfBoundsHazard.Water) };
            var pool = Run(new BakeJob(1, shown.Raster, null, pooled, polygons, buildMips: true, buffers: new BakeBuffers(down.Output, down.Mips)));
            BakeJob poolRef = Run(new BakeJob(1, new MapRaster(n, n, 0.4f, Vector2.zero), ground, pooled, polygons, buildMips: true));
            Check(pool.InPlace && SameAll(pool.Output, poolRef.Output), "a pool appearing recolours in place exactly");

            // A different look (hill shading off) redraws everything.
            var flat = pooled;
            flat.Hillshade = false;
            var redraw = Run(new BakeJob(1, shown.Raster, null, flat, polygons, buildMips: true, buffers: new BakeBuffers(pool.Output, pool.Mips)));
            Check(!redraw.InPlace, "a change of look is a full recolour");
            // Buffers that aren't the picture this raster last drew: a full recolour.
            var stranger = Run(new BakeJob(1, shown.Raster, null, flat, polygons, buildMips: true, buffers: new BakeBuffers(new Color32[n * n], null)));
            Check(!stranger.InPlace && SameAll(stranger.Output, redraw.Output), "someone else's buffer is never patched");

            // Mipmaps patched by block equal mipmaps built from scratch.
            BigArray<Color32> pic = new Color32[100 * 70];
            for (int i = 0; i < pic.Length; i++) pic[i] = new Color32((byte)(i * 7), (byte)(i * 3), (byte)i, 255);
            BigArray<Color32>[] mips = MipChain.Build(pic, 100, 70);
            var dirty = new bool[MipChain.BlocksAcross(100) * MipChain.BlocksAcross(70)];
            for (int y = 33; y < 40; y++) for (int x = 60; x < 99; x++) pic[y * 100 + x] = new Color32(1, 2, 3, 255);
            MipChain.MarkDirty(dirty, 100, 60, 33, 98, 39);
            MipChain.Update(mips, pic, 100, 70, dirty);
            BigArray<Color32>[] fresh = MipChain.Build(pic, 100, 70);
            bool patchSame = true;
            for (int k = 0; patchSame && k < fresh.Length; k++) patchSame = SameAll(mips[k], fresh[k]);
            Check(patchSame, "patched mipmaps equal freshly built ones (odd sizes too)");

            // A pool moved to a new place (new outline): still exact.
            var moved = pooled;
            moved.Pools = new List<WaterPool> { new WaterPool(Matrix4x4.identity, new Vector2(100f, 30f), new Vector2(150f, 80f), 3.2f, OutOfBoundsHazard.Water) };
            var shift = Run(new BakeJob(1, shown.Raster, null, moved, polygons, buildMips: true, buffers: new BakeBuffers(pool.Output, pool.Mips)));
            BakeJob shiftRef = Run(new BakeJob(1, new MapRaster(n, n, 0.4f, Vector2.zero), ground, moved, polygons, buildMips: true));
            Check(SameAll(shift.Output, shiftRef.Output), "a pool in a new place recolours exactly");

            // Many pools cost little more than none (seen in game: 700-970 ms per step on pool holes, 40-60 ms without).
            const int mid = 1200;
            System.Func<int, int, (byte, float)> midGround = (x, y) => ((byte)((x / 40 + y / 30) % 4), (x + y) * 0.005f + Mathf.Sin(x * 0.02f) * 2f);
            var noPools = new MapStyle { WaterHeight = 4f, WaterType = OutOfBoundsHazard.Lava, Hillshade = true };
            var eight = new List<WaterPool>();
            float cs = Mathf.Cos(30f * Mathf.Deg2Rad), sn = Mathf.Sin(30f * Mathf.Deg2Rad); // turned 30 degrees about up
            var turn = new Matrix4x4(new Vector4(cs, 0f, -sn, 0f), new Vector4(0f, 1f, 0f, 0f), new Vector4(sn, 0f, cs, 0f), new Vector4(0f, 0f, 0f, 1f));
            for (int k = 0; k < 8; k++)
                eight.Add(new WaterPool(turn, new Vector2(k * 50f, 20f), new Vector2(k * 50f + 30f, 400f), 5f, OutOfBoundsHazard.Water));
            var withPools = noPools;
            withPools.Pools = eight;
            double plain = StepMs(mid, midGround, noPools), pooledMs = StepMs(mid, midGround, withPools);
            Check(pooledMs < plain * 3 + 15, $"a lava step with 8 pools costs about the same as with none ({pooledMs:0} ms vs {plain:0} ms)");

            // Only a pool's level moves: exact. The water type changes (lava to water): exact, the whole map is looked at.
            var poolUp = moved;
            poolUp.Pools = new List<WaterPool> { new WaterPool(Matrix4x4.identity, new Vector2(100f, 30f), new Vector2(150f, 80f), 3.6f, OutOfBoundsHazard.Water) };
            var pUp = Run(new BakeJob(1, shown.Raster, null, poolUp, polygons, buildMips: true, buffers: new BakeBuffers(shift.Output, shift.Mips)));
            BakeJob pUpRef = Run(new BakeJob(1, new MapRaster(n, n, 0.4f, Vector2.zero), ground, poolUp, polygons, buildMips: true));
            Check(pUp.InPlace && SameAll(pUp.Output, pUpRef.Output), "only a pool rising recolours in place exactly");
            Check(pUp.ScannedPixels < n * n / 3, $"and only looks around that pool ({pUp.ScannedPixels} of {n * n} pixels)");
            var toWater = poolUp;
            toWater.WaterType = OutOfBoundsHazard.Water;
            var tw = Run(new BakeJob(1, shown.Raster, null, toWater, polygons, buildMips: true, buffers: new BakeBuffers(pUp.Output, pUp.Mips)));
            BakeJob twRef = Run(new BakeJob(1, new MapRaster(n, n, 0.4f, Vector2.zero), ground, toWater, polygons, buildMips: true));
            Check(tw.InPlace && SameAll(tw.Output, twRef.Output) && tw.ScannedPixels == n * n, "a change of water type looks at every pixel, exactly");

            // Much cheaper than a full recolour on a big map.
            const int big = 1600;
            System.Func<int, int, (byte, float)> bigGround = (x, y) => ((byte)((x / 40 + y / 30) % 4), (x + y) * 0.005f + Mathf.Sin(x * 0.02f) * 2f);
            var bigStyle = new MapStyle { WaterHeight = 6f, WaterType = OutOfBoundsHazard.Lava, Hillshade = true, Boundary = false };
            BakeJob bigShown = Run(new BakeJob(1, new MapRaster(big, big, 0.4f, Vector2.zero), bigGround, bigStyle, null, buildMips: true));
            var timer = Stopwatch.StartNew();
            var bigFull = bigStyle;
            bigFull.WaterHeight = 6.05f;
            BakeJob full = Run(new BakeJob(1, bigShown.Raster, null, bigFull, null, buildMips: true));
            double fullMs = timer.Elapsed.TotalMilliseconds;
            var bigStep = bigFull;
            bigStep.WaterHeight = 6.10f;
            timer.Restart();
            BakeJob part = Run(new BakeJob(1, bigShown.Raster, null, bigStep, null, buildMips: true, buffers: new BakeBuffers(full.Output, full.Mips)));
            double partMs = timer.Elapsed.TotalMilliseconds;
            Check(part.ScannedPixels < big * big / 8, $"a 5 cm step looks only near the shoreline ({part.ScannedPixels} of {big * big} pixels)");
            Check(part.InPlace && partMs < fullMs / 4, $"a 5 cm step on a 1600 x 1600 map is much cheaper in place ({partMs:0} ms vs {fullMs:0} ms)");
        }

        /// <summary>Times the second of two 5 cm lava steps (the first sets up in-place recolouring).</summary>
        private static double StepMs(int n, System.Func<int, int, (byte, float)> ground, MapStyle style)
        {
            BakeJob shown = Run(new BakeJob(1, new MapRaster(n, n, 0.4f, Vector2.zero), ground, style, null, buildMips: true));
            style.WaterHeight += 0.05f;
            BakeJob first = Run(new BakeJob(1, shown.Raster, null, style, null, buildMips: true));
            style.WaterHeight += 0.05f;
            var timer = Stopwatch.StartNew();
            BakeJob step = Run(new BakeJob(1, shown.Raster, null, style, null, buildMips: true, buffers: new BakeBuffers(first.Output, first.Mips)));
            Check(step.InPlace, "the timed step is in place");
            return timer.Elapsed.TotalMilliseconds;
        }

        private static BakeJob Run(BakeJob job)
        {
            foreach (bool _ in job.Steps(new Stopwatch(), 1000f))
                System.Threading.Thread.Sleep(0);
            Check(job.Completed, "job completes");
            return job;
        }
    }
}
