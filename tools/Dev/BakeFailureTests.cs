using System;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>A terrain sampler that throws (most likely after a game update) ends the job with an error, not an exception every frame.</summary>
    internal static partial class Tests
    {
        private static void BakeFailureTests()
        {
            var style = new MapStyle { WaterHeight = 0.5f, WaterType = OutOfBoundsHazard.Water };
            var boom = new InvalidOperationException("renamed field");
            var job = new BakeJob(1, new MapRaster(32, 32, 1f, Vector2.zero),
                                  (x, y) => y == 3 && x == 5 ? throw boom : ((byte)1, 0f), style, null);
            bool threw = false;
            try { RunToEnd(job, 1000f, out _); }
            catch (Exception) { threw = true; }
            Check(!threw, "a throwing sampler does not throw out of the job's steps");
            Check(!job.Completed && ReferenceEquals(job.Error, boom), "the job ends not completed, with the sampler's error");

            // A slow sampler (the game's height lookup can be costly on some holes): steps still keep to the
            // budget inside a row instead of finishing the row first (a 10 ms row here).
            var slow = new BakeJob(1, new MapRaster(256, 6, 1f, Vector2.zero), (x, y) =>
            {
                var spin = System.Diagnostics.Stopwatch.StartNew();
                while (spin.Elapsed.TotalMilliseconds < 0.04) { }
                return ((byte)1, 0f);
            }, style, null);
            double worst = RunToEnd(slow, 0.5f, out int slowSteps);
            Check(slow.Completed && worst < 4.0, $"a slow sampler's steps stay near the budget within a row (worst {worst:0.00} ms, {slowSteps} steps)");
        }
    }
}
