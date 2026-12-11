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
        }
    }
}
