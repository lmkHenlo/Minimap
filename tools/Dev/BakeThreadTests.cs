using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>
    /// Stutter from the map (seen in game: 55-184 ms when a big map finished, 58 ms each time lava rose): only
    /// terrain sampling may run on the main thread; allocating, composing and mipmaps run on a worker.
    /// </summary>
    internal static partial class Tests
    {
        private static void BakeThreadTests()
        {
            // A new raster only records its size; its arrays come later, off the main thread.
            var make = Stopwatch.StartNew();
            var big = new MapRaster(4096, 4096, 0.1f, Vector2.zero);
            double makeMs = make.Elapsed.TotalMilliseconds;
            Check(makeMs < 2.0, $"creating a 4096 x 4096 raster allocates nothing up front ({makeMs:0.00} ms)");
            Check(!big.SamplesReady, "its sample arrays are not there yet");

            // Recolouring a big map (a new water level): every main-thread step stays short.
            const int n = 2048;
            var square = new List<Vector2> { new Vector2(100, 100), new Vector2(n - 100, 100), new Vector2(n - 100, n - 100), new Vector2(100, n - 100), new Vector2(100, 100) };
            var polygons = new List<IReadOnlyList<Vector2>> { square };
            var style = new MapStyle { WaterHeight = 0.5f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Boundary = true };
            var first = new BakeJob(1, new MapRaster(n, n, 1f, Vector2.zero),
                                    (x, y) => ((byte)((x / 16 + y / 16) % 3), Mathf.Sin(x * 0.1f) * 3f + y * 0.01f), style, polygons);
            RunToEnd(first, 1000f, out _);
            Check(first.Completed, "a 2048 x 2048 map completes");

            var recolour = new BakeJob(1, first.Raster, null, style, polygons);
            double worst = RunToEnd(recolour, 0.5f, out int steps);
            Check(recolour.Completed && steps > 1, $"recolouring completes over several frames ({steps} steps)");
            Check(worst < 4.0, $"no main-thread step of a 2048 x 2048 recolour takes over 4 ms (worst {worst:0.00} ms)");
            bool same = recolour.Output.Length == first.Output.Length;
            for (int i = 0; same && i < first.Output.Length; i += 997)
                same = Same(first.Output[i], recolour.Output[i]);
            Check(same, "the worker's picture matches the original");

            // The hole's lists can change while the worker runs; the job keeps its own copies.
            var shrinking = new List<IReadOnlyList<Vector2>> { square };
            var pools = new List<WaterPool>();
            var poolStyle = style;
            poolStyle.Pools = pools;
            var copyJob = new BakeJob(1, first.Raster, null, poolStyle, shrinking);
            IEnumerator<bool> it = copyJob.Steps(new Stopwatch(), 0.5f).GetEnumerator();
            it.MoveNext();
            shrinking.Clear();
            pools.Add(new WaterPool());
            while (it.MoveNext()) System.Threading.Thread.Sleep(1);
            Check(copyJob.Completed && Same(copyJob.Output[n / 2 * n + n / 2], first.Output[n / 2 * n + n / 2]) && Same(copyJob.Output[10], first.Output[10]),
                  "clearing the hole's boundary or pools mid-build doesn't change the picture");

            // Mipmaps are made with the picture when asked, down to 1 x 1, the sizes Unity expects.
            var small = new BakeJob(1, new MapRaster(64, 48, 1f, Vector2.zero), (x, y) => ((byte)1, 0f), style, null, buildMips: true);
            RunToEnd(small, 1000f, out _);
            Check(small.Mips != null && small.Mips.Length == 6, $"a 64 x 48 map has 6 smaller levels ({small.Mips?.Length})");
            Check(small.Mips != null && small.Mips[0].Length == 32 * 24 && small.Mips[4].Length == 2 * 1 && small.Mips[5].Length == 1,
                  "halving each time: 32 x 24 ... 2 x 1, 1 x 1");
            Color32[] avg = MipChain.Build(new[] { new Color32(0, 0, 0, 255), new Color32(200, 100, 40, 255), new Color32(0, 0, 0, 255), new Color32(200, 100, 40, 255) }, 2, 2)[0];
            Check(avg.Length == 1 && avg[0].r == 100 && avg[0].g == 50 && avg[0].b == 20 && avg[0].a == 255, $"a level is the average of 2 x 2 pixels ({(avg.Length > 0 ? avg[0] : default)})");
            Color32[][] odd = MipChain.Build(new Color32[3 * 1], 3, 1);
            Check(odd.Length == 1 && odd[0].Length == 1, "odd sizes round down (3 x 1 -> 1 x 1)");

            // Buffers from a finished recolour can be handed to the next one, so lava rising doesn't allocate.
            var reuse = new BakeJob(1, first.Raster, null, style, polygons, buffers: new BakeBuffers(recolour.Output, recolour.Mips));
            RunToEnd(reuse, 1000f, out _);
            Check(reuse.Completed && ReferenceEquals(reuse.Output, recolour.Output), "a recolour can reuse the last picture's buffer");

            // Cancelling while the worker runs: no picture, and the raster is free again soon after.
            var cancel = new BakeJob(1, first.Raster, null, style, polygons);
            IEnumerator<bool> ci = cancel.Steps(new Stopwatch(), 0.5f).GetEnumerator();
            ci.MoveNext();
            cancel.Cancel();
            Check(!ci.MoveNext() && !cancel.Completed && cancel.Output == null, "a cancelled recolour stops with no picture");
            var wait = Stopwatch.StartNew();
            while (first.Raster.Busy && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            Check(!first.Raster.Busy, "and its worker lets go of the raster");

            // Water that rises while a map is building or recolouring is applied once that finishes, not dropped.
            Check(!MapBuilder.RecolourNow(wanted: true, jobRunning: true, rasterBusy: false, haveRaster: true), "not while a job runs");
            Check(!MapBuilder.RecolourNow(wanted: true, jobRunning: false, rasterBusy: true, haveRaster: true), "not while a worker still holds the raster");
            Check(MapBuilder.RecolourNow(wanted: true, jobRunning: false, rasterBusy: false, haveRaster: true), "as soon as both are free");
            Check(!MapBuilder.RecolourNow(wanted: false, jobRunning: false, rasterBusy: false, haveRaster: true), "and only when the water changed");
            Check(!MapBuilder.RecolourNow(wanted: true, jobRunning: false, rasterBusy: false, haveRaster: false), "and only with this hole's samples");
        }

        /// <summary>Runs a job like the game does (budget restarted each frame); returns the slowest step in ms.</summary>
        private static double RunToEnd(BakeJob job, float budgetMs, out int steps)
        {
            var budget = new Stopwatch();
            double worst = 0;
            steps = 0;
            IEnumerator<bool> it = job.Steps(budget, budgetMs).GetEnumerator();
            while (true)
            {
                budget.Restart();
                bool more = it.MoveNext();
                worst = Math.Max(worst, budget.Elapsed.TotalMilliseconds);
                if (!more) break;
                steps++;
                if (steps % 64 == 0) System.Threading.Thread.Sleep(0);
            }
            return worst;
        }
    }
}
