using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>
    /// Dev aid: a fingerprint of everything the image code makes from made-up holes. Run it before and after a change that
    /// must not alter a single pixel, and compare.
    /// </summary>
    internal static partial class Tests
    {
        private static ulong Mix(ulong h, uint v)
        {
            for (int k = 0; k < 4; k++, v >>= 8)
                h = (h ^ (v & 0xff)) * 1099511628211UL;
            return h;
        }

        private static ulong Of(int n, Func<int, uint> at)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < n; i++)
                h = Mix(h, at(i));
            return h;
        }

        private static uint Bits(Color32 c) => (uint)(c.r | c.g << 8 | c.b << 16 | c.a << 24);
        private static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);

        private static void Print(string what, int n, Func<int, uint> at) => Console.WriteLine($"{what,-34} {n,9} {Of(n, at):x16}");

        internal static int Fingerprints()
        {
            foreach ((int w, int h) in new[] { (611, 503), (300, 900) })
            {
                PrintMaps(w, h);
                PrintPictures(w, h);
            }
            PrintRoofs();
            return 0;
        }

        private static (byte, float) MadeUpGround(int x, int y, System.Random rng)
        {
            TerrainLayer l = TerrainLayer.Rough;
            if (Mathf.Abs(x - 250 - 60 * Mathf.Sin(y / 70f)) < 50) l = TerrainLayer.Fairway;
            if ((x - 200) * (x - 200) + (y - 300) * (y - 300) < 50 * 50) l = TerrainLayer.Green;
            if ((x - 120) * (x - 120) / 400f + (y - 120) * (y - 120) / 120f < 4) l = TerrainLayer.Sand;
            if (rng.NextDouble() < 0.02) l = TerrainLayer.Sand;
            bool none = x < 12 && y > 200;
            return none ? (MapRaster.NoTerrain, TerrainSampler.NoHeight) : ((byte)l, 5f + 3f * Mathf.Sin(x / 47f) * Mathf.Cos(y / 61f) + (x > 380 ? (380 - x) * 0.03f : 0f));
        }

        private static void PrintMaps(int w, int h)
        {
            string at = $"{w}x{h} ";
            var outline = new List<IReadOnlyList<Vector2>> { new List<Vector2> { new Vector2(30, 20), new Vector2(w - 20, 60), new Vector2(w - 9, h - 20), new Vector2(90, h - 40), new Vector2(10, h * 0.5f), new Vector2(30, 20) } };
            var pools = new List<WaterPool> { new WaterPool(Matrix4x4.identity, new Vector2(200, 250), new Vector2(290, 420), 5.5f, OutOfBoundsHazard.Water), new WaterPool(Matrix4x4.identity, new Vector2(20, 20), new Vector2(90, 90), 2f, OutOfBoundsHazard.Lava) };
            foreach ((string name, bool night, bool cover, bool pooled) in new[] { ("day", false, false, false), ("night cover pools", true, true, true), ("pools", false, false, true) })
            {
                var rng = new System.Random(7);
                var r = new MapRaster(w, h, 1f, Vector2.zero);
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    (byte layer, float height) = MadeUpGround(x, y, rng);
                    r.Layer[i] = layer;
                    r.Height[i] = height;
                    r.Sampled[i] = layer != MapRaster.NoTerrain;
                }
                if (cover)
                {
                    r.EnsureCover();
                    for (int k = 0; k < 900; k++)
                        r.StampCover(new Vector2((float)rng.NextDouble() * w, (float)rng.NextDouble() * h), 1f + (float)rng.NextDouble() * 9f, (CoverKind)(1 + k % 2), (byte)(k % 250));
                }
                var style = new MapStyle { WaterHeight = 3f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Boundary = true, Night = night, Foliage = cover, Structures = cover, Pools = pooled ? pools : null };
                var job = new BakeJob(1, r, null, style, outline, buildMips: true, fullCompose: true);
                var budget = Stopwatch.StartNew();
                foreach (bool _ in job.Steps(budget, 5f)) System.Threading.Thread.Sleep(1);
                if (job.Error != null) throw job.Error;
                PrintJob(at + name, job);
                foreach (float level in new[] { 3.4f, 5.1f, 2.2f })
                {
                    style.WaterHeight = level;
                    if (pooled) style.Pools = new List<WaterPool> { pools[0].At(level + 2f), pools[1] };
                    job = new BakeJob(1, r, null, style, outline, buildMips: true, buffers: new BakeBuffers(job.Output, job.Mips));
                    foreach (bool _ in job.Steps(budget, 5f)) System.Threading.Thread.Sleep(1);
                    if (job.Error != null) throw job.Error;
                    PrintJob($"{at}{name} at {level}{(job.InPlace ? " in place" : "")}", job);
                }
                byte[] saved = Bytes.Samples(r.Layer, r.Height, r.Cover, r.CoverTop, w, h, 3f, 77);
                if (!Bytes.ReadSamples(saved, w, h, out var l2, out var h2, out var c2, out var t2, out float water, out int key)) throw new Exception("samples");
                Print(at + name + " saved layer", l2.Length, i => l2[i]);
                Print(at + name + " saved height", h2.Length, i => Bits(h2[i]));
                if (c2 != null) Print(at + name + " saved cover", c2.Length, i => (uint)(c2[i] | t2[i] << 8));
                GroundGrid grid = GroundGrid.From(r);
                Print(at + name + " ground grid", grid.Height.Length, i => Bits(grid.Height[i]));
                LavaDepth depth = LavaDepth.Make(grid, 4f, style.Pools);
                for (int k = 0; k < depth.Levels.Length; k += 3) { int kk = k; Print(at + name + " depth " + k, depth.Levels[k].Length * 4, i => (uint)(depth.Levels[kk][i / 4] >> i % 4 * 16) & 0xFFFF); }
                var under = grid.Under(4.5f, new Rect(3, 5, w - 9, h - 4), w / 2, h / 2);
                Print(at + name + " under", under.Length, i => under[i] ? 1u : 0u);
            }
            var shade = MapRaster.BoundaryShadeFor(w, h, 0.5f, new Vector2(3, 4), outline);
            Print(at + "boundary shade", shade.Length, i => shade[i]);
        }

        private static void PrintJob(string what, BakeJob job)
        {
            var output = job.Output;
            Print(what, output.Length, i => Bits(output[i]));
            for (int k = 0; k < job.Mips.Length; k += 2) { var mip = job.Mips[k]; Print(what + " mip " + k, mip.Length, i => Bits(mip[i])); }
        }

        private static BigArray<Color32> MadeUpPicture(int w, int h, int seed, Func<int, int, Color32?> over = null)
        {
            var rng = new System.Random(seed);
            BigArray<Color32> p = new Color32[w * h];
            for (int i = 0; i < p.Length; i++)
            {
                int x = i % w, y = i / w, n = rng.Next(9);
                p[i] = over?.Invoke(x, y) ?? new Color32((byte)(60 + n + 30 * Mathf.Sin(x / 31f)), (byte)(120 + n + 40 * Mathf.Cos(y / 17f)), (byte)(40 + n), 255);
            }
            return p;
        }

        private static void PrintPictures(int w, int h)
        {
            string at = $"{w}x{h} ";
            bool Tree(int x, int y) => (x % 53 - 20) * (x % 53 - 20) + (y % 47 - 20) * (y % 47 - 20) < 90;
            bool Shadow(int x, int y) => (x % 53 - 30) * (x % 53 - 30) + (y % 47 - 27) * (y % 47 - 27) < 80 || (x % 97 == 3 && y % 31 < 9) || (x % 71 < 4 && y % 67 < 4);
            BigArray<Color32> Flat() => MadeUpPicture(w, h, 1, (x, y) => Tree(x, y) ? new Color32((byte)(20 + x % 7), 200, 30, 255) : (Color32?)null);
            BigArray<Color32> Ground() => MadeUpPicture(w, h, 1);
            BigArray<Color32> Objects() => MadeUpPicture(w, h, 1, (x, y) => Tree(x, y) ? new Color32((byte)(20 + x % 7), 200, 30, 255) : SceneImage.Nothing);
            BigArray<Color32> Lit() => MadeUpPicture(w, h, 1, (x, y) => Shadow(x, y) ? new Color32(30, 60, 20, 255) : (Color32?)null);
            var made = SceneImage.Separate(Flat(), Ground(), Objects(), Lit(), Ground(), w * h, w, 2, 40);
            Print(at + "separated", made.Length, i => Bits(made[i]));
            var flat = SceneImage.Separate(Flat(), Ground(), Objects(), null, null, w * h, w, 2, 40);
            Print(at + "separated, no shadows", flat.Length, i => Bits(flat[i]));
            BigOrNot(at, w, h, made, Lit(), Ground());

            using (var file = new MemoryStream())
            {
                PngEncoder.Write(file, made, w, h);
                byte[] bytes = file.ToArray();
                if (!Bytes.ReadPng(bytes, w, h, out var back, out string why)) throw new Exception(why);
                Print(at + "png", back.Length, i => Bits(back[i]));
                if (!Bytes.ReadPng(bytes, out var any, out int pw, out int ph)) throw new Exception("png");
                Print(at + "png, any size", any.Length, i => Bits(any[i]));
            }
        }

        private static void PrintRoofs()
        {
            foreach ((int size, int seed) in new[] { (90, 1), (160, 2), (233, 3) })
            {
                var rng = new System.Random(seed);
                float[] bump = new float[64];
                for (int k = 0; k < bump.Length; k++) bump[k] = (float)rng.NextDouble();
                var c = RoofGrid(size, (x, y, s) =>
                {
                    float ground = 4f * Mathf.Sin(x / 19f) + 3f * Mathf.Cos(y / 23f);
                    bool cave = x > size * 0.25f && x < size * 0.7f && y > size * 0.2f && y < size * 0.8f, hut = (x % 29) < 9 && (y % 37) < 8, arch = Mathf.Abs(x - y) < 6;
                    if (cave) s.Add((30f + 6f * bump[(x / 7 + y / 9) % 64], float.NaN));
                    if (arch) s.Add((cave ? 12f : 14f, cave ? 26f + 3f * bump[(x / 5) % 64] : float.NaN));
                    if (hut) s.Add((7f, arch ? 11.5f : cave ? 26f : float.NaN));
                    s.Add((ground, hut ? 6.5f : arch ? 11f : cave ? 26f - 2f * bump[(y / 6) % 64] : float.NaN));
                }, seed == 2);
                for (int k = 0; k < c.Ground.Length; k++) c.Ground[k] = 4f * Mathf.Sin(k % size / 19f) + 3f * Mathf.Cos(k / size / 23f);
                for (int k = 0; k < size; k += 3) c.SetWall((20 * size + k) * RoofColumns.Layers + 1, (20 * size + k + 1) * RoofColumns.Layers + 1);
                int steps = 0;
                ulong doubt = 14695981039346656037UL;
                foreach ((int from, int to, float way) in c.DoubtfulSteps()) { steps++; doubt = Mix(Mix(Mix(doubt, (uint)from), (uint)to), float.IsNaN(way) ? 1u : Bits(way)); }
                Console.WriteLine($"roofs {size} doubtful steps              {steps,9} {doubt:x16}");
                var edge = new[] { new[] { new Vector2(6, 6), new Vector2(size - 5, 9), new Vector2(size - 8, size - 6), new Vector2(9, size - 11) } };
                var pools = new List<WaterPool> { new WaterPool(Matrix4x4.identity, new Vector2(50, 40), new Vector2(70, 75), 3f, default) };
                RoofMap plan = RoofPlan.Make(c, new List<Vector3> { new Vector3(size / 2f, 4f, size / 2f), new Vector3(12f, 3f, 12f) }, -1f, edge, pools);
                if (plan == null) { Console.WriteLine($"roofs {size} none"); continue; }
                Print($"roofs {size} plan", plan.Cut.Length, i => plan.Cut[i]);
                Print($"roofs {size} heights", plan.Heights.Length, i => Bits(plan.Heights[i]));
                Print($"roofs {size} floor", c.Floor.Length, i => Bits(c.Floor[i]));
                int w = size * 3, h = size * 3;
                RoofMap Refined(RoofMap from, int heights) => RoofPlan.Refine(from, w, h, 1f / 3f, MadeUpOver(heights, w, h), new[] { new Vector2(size / 2f, size / 2f) });
                RoofMap fine = Refined(plan, plan.Heights.Length);
                if (fine != null)
                {
                    Print($"roofs {size} refined", fine.Cut.Length, i => fine.Cut[i]);
                    PrintBlend($"roofs {size}", fine, size);
                }
                var trees = new List<RoofPlan.Tree> { RoofPlan.Tree.Of(new Bounds(new Vector3(size * 0.15f, 60f, size * 0.5f), new Vector3(60f, 60f, 58f))) };
                RoofMap shaded = RoofPlan.WithTrees(plan, new GroundGrid(c.Origin, c.Cell, c.Columns, c.Rows, c.Floor), edge, trees, RoofPlan.TreeCuts(trees));
                Print($"roofs {size} with trees", shaded.Cut.Length, i => shaded.Cut[i]);
                RoofMap kept = RoofPlan.KeepTrees(Refined(shaded, shaded.Heights.Length), out float covered);
                if (kept != null) Print($"roofs {size} trees kept, {covered:0.000}", kept.Cut.Length, i => kept.Cut[i]);
            }
        }
    }
}
