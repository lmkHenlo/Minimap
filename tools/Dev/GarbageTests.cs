using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>
    /// Nothing on the way to a map may make garbage as big as the map: about 650 collections came of it in 99 holes (Dec 31),
    /// most of them a frame of 10 to 40 ms.
    /// </summary>
    internal static partial class Tests
    {
        private static void GarbageTests()
        {
            const int w = 1200, h = 1000, n = w * h;
            T Made<T>(string what, Func<T> make)
            {
                long before = GC.GetTotalAllocatedBytes(true);
                T made = make();
                long kb = (GC.GetTotalAllocatedBytes(true) - before) / 1024;
                Check(kb < n / 2 / 1024, $"{what} makes no garbage as big as the map ({kb} KB for {n / 1000} K pixels)");
                return made;
            }
            void Run(BakeJob job)
            {
                var clock = new System.Diagnostics.Stopwatch();
                foreach (bool _ in job.Steps(clock, 5f)) System.Threading.Thread.Sleep(1);
                if (job.Error != null) throw job.Error;
            }

            var outline = new List<IReadOnlyList<Vector2>> { new List<Vector2> { new Vector2(30, 20), new Vector2(w - 20, 60), new Vector2(w - 9, h - 20), new Vector2(10, h * 0.5f), new Vector2(30, 20) } };
            var style = new MapStyle { WaterHeight = 4f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Boundary = true, Foliage = true, Structures = true };
            MapRaster raster = null;
            BakeJob whole = Made("a whole map", () =>
            {
                raster = new MapRaster(w, h, 1f, Vector2.zero);
                raster.EnsureCover();
                for (int i = 0; i < n; i += 17) { raster.Cover[i] = (byte)CoverKind.Structure; raster.CoverTop[i] = 40; }
                var job = new BakeJob(1, raster, (x, y) => ((byte)((int)(x / 90 + y / 70) % 4), 5f + 3f * Mathf.Sin(x / 40f)), style, outline, buildMips: true);
                Run(job);
                return job;
            });
            Made("a recolour", () => { style.WaterHeight = 5f; var job = new BakeJob(1, raster, null, style, outline, buildMips: true, buffers: new BakeBuffers(whole.Output, whole.Mips)); Run(job); return job; });

            BigArray<Color32> Picture(int seed)
            {
                var p = BigArray<Color32>.Unset(n);
                for (int i = 0; i < n; i++) p[i] = new Color32((byte)(i * seed), (byte)(i / w), (byte)seed, (byte)((i % w / 30 + i / w / 30) % 3 == 0 ? 255 : 0));
                return p;
            }
            BigArray<Color32> flat = Picture(1), ground = Picture(2), objects = Picture(3), lit = Picture(4), litGround = Picture(5);
            BigArray<Color32> made = Made("putting renders together", () => SceneImage.Separate(flat, ground, objects, lit, litGround, n, w, 2, 40));
            Made("the satellite view", () =>
            {
                ComposeJob job = ComposeJob.Start(MapView.Satellite, w, h, whole.Output, made, false, made, raster.EdgeShade);
                Wait(() => job.Done);
                return job;
            });
            Made("the drawn view", () =>
            {
                ComposeJob job = ComposeJob.Start(MapView.Drawn, w, h, whole.Output, made, false, made, raster.EdgeShade);
                Wait(() => job.Done);
                return job;
            });
            Made("lava apart from what stands in it", () =>
            {
                BigArray<Color32> output = BigArray<Color32>.Unset(n), over = BigArray<Color32>.Unset(n);
                BigArray<bool> stands = LavaPicture.Standing(lit, made, null, w, 30, 5);
                LavaPicture.Satellite(lit, stands, flat, raster.EdgeShade, output, over);
                return LavaDepth.Make(GroundGrid.From(raster), 4f, null);
            });

            string path = Path.Combine(Path.GetTempPath(), "hm_garbage_" + Guid.NewGuid().ToString("N"));
            try
            {
                Made("saving a picture", () => { MapCache.WriteAtomic(path, s => PngEncoder.Write(s, made, w, h)); return 0; });
                Made("loading a picture", () => { using FileStream file = PngDecoder.Open(path); Check(PngDecoder.TryDecode(file, w, h, out BigArray<Color32> back, out _), "the picture loads"); return back; });
                Made("saving samples", () => { MapCache.WriteAtomic(path, s => SampleFile.Write(s, raster.Layer, raster.Height, raster.Cover, raster.CoverTop, w, h, 4f, 1)); return 0; });
                Made("loading samples", () => { using FileStream file = PngDecoder.Open(path); Check(SampleFile.TryRead(file, w, h, out BigArray<byte> l, out _, out _, out _, out _, out _), "the samples load"); return l; });
            }
            finally { File.Delete(path); }

            const int size = 700;
            RoofColumns columns = Made("the roof search's grid", () => new RoofColumns(Vector2.zero, 1f, size, size));
            for (int i = 0; i < size * size; i++)
            {
                int x = i % size, y = i / size;
                bool roof = x > 200 && x < 420 && y > 150 && y < 500;
                columns.Ground[i] = 0f;
                int top = i * RoofColumns.Layers;
                columns.Surface[top] = roof ? 30f : 0f;
                columns.Under[top] = roof ? 20f : float.NaN;
                if (roof) { columns.Surface[top + 1] = 0f; columns.Under[top + 1] = 20f; }
            }
            RoofMap plan = Made("the roof search", () => RoofPlan.Make(columns, new List<Vector3> { new Vector3(300f, 0f, 300f) }, -1f, null, null));
            Check(plan != null, "the roof search finds the roof");
            var over2 = BigArray<Color32>.Unset(4 * size * size);
            over2.Fill(new Color32(9, 9, 9, 255));
            Made("looking at it closer", () => RoofPlan.Refine(plan, 2 * size, 2 * size, 0.5f, new[] { over2 }));
        }
    }
}
