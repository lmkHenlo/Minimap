using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The worker that composes a map style (and the one that makes the cut-out) gives what the pure functions give.</summary>
    internal static partial class Tests
    {
        private static Color32[] Pattern(int n, int seed)
        {
            var px = new Color32[n];
            var rng = new System.Random(seed);
            for (int i = 0; i < n; i++)
                px[i] = new Color32((byte)rng.Next(256), (byte)rng.Next(256), (byte)rng.Next(256), (byte)rng.Next(256));
            return px;
        }

        private static bool Wait(Func<bool> done)
        {
            var wait = Stopwatch.StartNew();
            while (!done() && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            return done();
        }

        private static bool SameImage(Color32[] a, Color32[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (!a[i].Equals(b[i])) return false;
            return true;
        }

        private static bool SameMips(Color32[][] a, Color32[][] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int k = 0; k < a.Length; k++)
                if (!SameImage(a[k], b[k])) return false;
            return true;
        }

        private static void ComposeJobTests()
        {
            const int w = 37, h = 21, n = w * h;
            Color32[] drawn = Pattern(n, 1), cutout = Pattern(n, 2), satellite = Pattern(n, 3);
            var shade = new byte[n];
            var rng = new System.Random(4);
            for (int i = 0; i < n; i++) shade[i] = (byte)rng.Next(256);

            // DrawnStyle
            foreach (bool night in new[] { false, true })
            {
                var expected = new Color32[n];
                SceneImage.ComposeDrawn(drawn, cutout, night, expected);
                ComposeJob job = ComposeJob.Start(MapView.Drawn, w, h, drawn, cutout, night, satellite, shade);
                Check(Wait(() => job.Done) && job.Error == null, $"compose job (drawn, night {night}) finishes without error");
                Check(SameImage(job.Output, expected), $"compose job (drawn, night {night}) gives SceneImage.ComposeDrawn's picture");
                Check(SameMips(job.Mips, MipChain.Build(expected, w, h)), $"compose job (drawn, night {night}) gives MipChain.Build's mipmaps");
            }

            // SatelliteStyle, with and without the boundary shade
            foreach (byte[] edge in new[] { shade, null })
            {
                var expected = new Color32[n];
                SceneImage.ComposeSatellite(satellite, edge, expected);
                ComposeJob job = ComposeJob.Start(MapView.Satellite, w, h, drawn, cutout, false, satellite, edge);
                Check(Wait(() => job.Done) && job.Error == null, $"compose job (satellite, shade {edge != null}) finishes");
                Check(SameImage(job.Output, expected), $"compose job (satellite, shade {edge != null}) gives SceneImage.ComposeSatellite's picture");
                Check(SameMips(job.Mips, MipChain.Build(expected, w, h)), $"compose job (satellite, shade {edge != null}) gives MipChain.Build's mipmaps");
            }

            // ReusesBuffers: arrays of the right size are filled again, not reallocated.
            {
                var reuseOut = new Color32[n];
                Color32[][] reuseMips = MipChain.Build(reuseOut, w, h);
                ComposeJob job = ComposeJob.Start(MapView.Drawn, w, h, drawn, cutout, false, satellite, null, null, reuseOut, reuseMips);
                Check(Wait(() => job.Done) && ReferenceEquals(job.Output, reuseOut) && ReferenceEquals(job.Mips[0], reuseMips[0]),
                      "compose job fills the arrays it is given again");
                var wrong = new Color32[n + 1];
                job = ComposeJob.Start(MapView.Drawn, w, h, drawn, cutout, false, satellite, null, null, wrong, null);
                Check(Wait(() => job.Done) && job.Error == null && job.Output != wrong && job.Output.Length == n,
                      "compose job makes a new array when the one given is the wrong size");
            }

            // WrongSizeFailsOnWorker: a layer of the wrong size is an error on the job, never a throw on the caller.
            {
                ComposeJob job = ComposeJob.Start(MapView.Drawn, w, h, drawn, new Color32[n - 1], false, satellite, null);
                Check(Wait(() => job.Done) && job.Error is ArgumentException && job.Output == null,
                      "compose job with a layer of the wrong size ends with an error and no picture");
                job = ComposeJob.Start(MapView.Satellite, w, h, drawn, cutout, false, satellite, new byte[n - 1]);
                Check(Wait(() => job.Done) && job.Error is ArgumentException && job.Output == null,
                      "compose job with a shade of the wrong size ends with an error and no picture");
            }

            // ShadeFromBoundary: a saved map read without samples gets the same boundary shade a full composition gives.
            {
                const int size = 96;
                var raster = new MapRaster(size, size - 10, 0.5f, new Vector2(3f, -7f));
                var square = new List<Vector2> { new Vector2(6, -3), new Vector2(40, -2), new Vector2(43, 30), new Vector2(8, 33), new Vector2(6, -3) };
                var inner = new List<Vector2> { new Vector2(20, 10), new Vector2(28, 10), new Vector2(28, 18), new Vector2(20, 18) };
                var polygons = new List<IReadOnlyList<Vector2>> { square, inner };
                var style = new MapStyle { WaterHeight = -100f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Boundary = true };
                var job = new BakeJob(1, raster, (x, y) => ((byte)((x / 9 + y / 7) % 3), x * 0.01f), style, polygons);
                IEnumerator<bool> it = job.Steps(new Stopwatch(), 1000f).GetEnumerator();
                while (it.MoveNext()) System.Threading.Thread.Sleep(0);
                byte[] fromBoundary = MapRaster.BoundaryShadeFor(raster.Width, raster.Rows, raster.MetresPerPixel, raster.OriginWorld, polygons);
                bool same = job.Completed && raster.EdgeShade != null && fromBoundary.Length == raster.EdgeShade.Length;
                int shaded = 0;
                for (int i = 0; same && i < fromBoundary.Length; i++)
                {
                    same = fromBoundary[i] == raster.EdgeShade[i];
                    if (fromBoundary[i] != 255) shaded++;
                }
                Check(same && shaded > 0, $"the boundary shade from the polygons alone equals the composed one ({shaded} shaded pixels)");
                byte[] none = MapRaster.BoundaryShadeFor(8, 4, 1f, Vector2.zero, null);
                Check(none.Length == 32 && Array.TrueForAll(none, b => b == 255), "no boundary: no shade anywhere");

                // The compose job works the shade out itself when given the boundary instead of a shade.
                var sat = Pattern(raster.Width * raster.Rows, 5);
                var expected = new Color32[sat.Length];
                SceneImage.ComposeSatellite(sat, raster.EdgeShade, expected);
                var shape = new BoundaryShape(raster.Width, raster.Rows, raster.MetresPerPixel, raster.OriginWorld, polygons);
                ComposeJob shapeJob = ComposeJob.Start(MapView.Satellite, raster.Width, raster.Rows, null, null, false, sat, null, shape);
                Check(Wait(() => shapeJob.Done) && shapeJob.Error == null && SameImage(shapeJob.Output, expected),
                      "compose job given the boundary shades the satellite picture as the drawn map does");
                Check(shapeJob.EdgeShade != null && shapeJob.EdgeShade.Length == sat.Length, "and hands back the shade it worked out, to keep for the hole");
            }

            // CutoutJob: the worker's picture is SceneImage.Cutout's, whose colours are the 'with' render's.
            {
                Color32[] with = Pattern(n, 6), without = Pattern(n, 7);
                var expected = new Color32[n];
                SceneImage.Cutout(with, (Color32[])without.Clone(), expected);
                CutoutJob cut = CutoutJob.Start(with, without);
                Check(Wait(() => cut.Done) && cut.Error == null && SameImage(cut.Picture, expected) && cut.Picture[5].r == with[5].r && ReferenceEquals(cut.Picture, without),
                      "cut-out job gives SceneImage.Cutout's picture, in place of the 'without' render");
                CutoutJob bad = CutoutJob.Start(with, new Color32[n - 1]);
                Check(Wait(() => bad.Done) && bad.Error is ArgumentException && bad.Picture == null, "cut-out job with layers of different sizes ends with an error");
            }
        }
    }
}
