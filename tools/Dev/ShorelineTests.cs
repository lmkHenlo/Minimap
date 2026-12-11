using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace HenlosMinimap.Dev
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
            var pic = new Color32[100 * 70];
            for (int i = 0; i < pic.Length; i++) pic[i] = new Color32((byte)(i * 7), (byte)(i * 3), (byte)i, 255);
            Color32[][] mips = MipChain.Build(pic, 100, 70);
            var dirty = new bool[MipChain.BlocksAcross(100) * MipChain.BlocksAcross(70)];
            for (int y = 33; y < 40; y++) for (int x = 60; x < 99; x++) pic[y * 100 + x] = new Color32(1, 2, 3, 255);
            MipChain.MarkDirty(dirty, 100, 60, 33, 98, 39);
            MipChain.Update(mips, pic, 100, 70, dirty);
            Color32[][] fresh = MipChain.Build(pic, 100, 70);
            bool patchSame = true;
            for (int k = 0; patchSame && k < fresh.Length; k++) patchSame = SameAll(mips[k], fresh[k]);
            Check(patchSame, "patched mipmaps equal freshly built ones (odd sizes too)");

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
            Check(part.InPlace && partMs < fullMs / 4, $"a 5 cm step on a 1600 x 1600 map is much cheaper in place ({partMs:0} ms vs {fullMs:0} ms)");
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
