using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Regression tests for the final review's findings.</summary>
    internal static partial class Tests
    {
        private static void ReviewFixTests()
        {
            // Critical 1: aiming ends without the game hiding the power bar's bands.
            var model = new RibbonModel();
            model.Replace(Samples(TerrainLayer.Fairway), false, Vector2.zero, -1f, 0f, generation: 1);
            model.Sync(aiming: true, enabled: true, generation: 1, now: 0.5f);
            Check(model.State(0.6f) == RibbonState.Live, "still aiming: the line stays live");
            model.Sync(aiming: false, enabled: true, generation: 1, now: 1f);
            Check(model.State(1.2f) == RibbonState.Stale && model.State(1.6f) == RibbonState.None, "aim released: the line goes stale, then away");

            model.Replace(Samples(TerrainLayer.Fairway), false, Vector2.zero, -1f, 2f, generation: 1);
            model.Sync(aiming: true, enabled: false, generation: 1, now: 2.1f);
            Check(model.State(2.7f) == RibbonState.None, "the line switched off mid-aim goes away");

            model.Replace(Samples(TerrainLayer.Fairway), false, Vector2.zero, -1f, 3f, generation: 1);
            model.Sync(aiming: true, enabled: true, generation: 2, now: 3.1f);
            Check(model.State(3.1f) == RibbonState.None, "a new hole drops the old line at once");

            // Critical 3: the hole or its terrain goes away partway through a bake.
            bool valid = true;
            int sampled = 0;
            var raster = new MapRaster(64, 64, 1f, Vector2.zero);
            var job = new BakeJob(1, raster, (x, y) => { sampled++; return ((byte)TerrainLayer.Fairway, 0f); }, new MapStyle(), null, () => valid);
            IEnumerator<bool> steps = job.Steps(new Stopwatch(), 0f).GetEnumerator();
            for (int i = 0; i < 5; i++) steps.MoveNext();
            valid = false;
            while (steps.MoveNext()) { }
            Check(!job.Completed && job.Output == null, "a bake whose hole is gone never completes, so nothing is cached");

            // Re-graded: the reach fan only shows around a ball that is resting where it was worked out.
            var fan = new FanModel();
            fan.Begin(Key(0f), 1, new Vector2(10f, 10f));
            fan.SetDirection(0, 0f, Samples(TerrainLayer.Fairway), null);
            Check(fan.ShowsFor(new Vector2(10.1f, 10f), true, false), "the ball resting where the fan was worked out: shown");
            Check(!fan.ShowsFor(new Vector2(10f, 10f), false, false), "the ball moving: hidden");
            Check(!fan.ShowsFor(new Vector2(30f, 10f), true, false), "the ball resting somewhere else: hidden until worked out again");
        }
    }
}
