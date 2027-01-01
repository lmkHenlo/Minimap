using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The overhead renders' pure parts: the static-scenery culling mask and the render queue.</summary>
    internal static partial class Tests
    {
        private static void SceneRenderTests()
        {
            StaticMaskTests();
            RenderQueueTests();
        }

        private static void StaticMaskTests()
        {
            var ex = new SceneExclusions(stationaryBall: 9, dynamicBall: 10, hittables: 11, golfCartPassengers: 12,
                electromagnetShield: 13, player: 15, golfCart: 16, vfx: 17, items: 18, iceBlock: 19,
                trafficVehiclesMask: (1 << 20) | (1 << 21));
            int mask = SceneLayers.StaticMask(~0, ex);
            Check((mask & (1 << 5)) == 0, "static mask: the UI layer is left out");
            foreach (int layer in new[] { 9, 10, 11, 12, 13, 15, 16, 17, 18, 19, 20, 21 })
                Check((mask & (1 << layer)) == 0, $"static mask: excluded layer {layer} is left out");
            foreach (int layer in new[] { 0, 1, 4, 6, 8, 14, 22, 23, 31 })
                Check((mask & (1 << layer)) != 0, $"static mask: scenery layer {layer} is kept");
            Check((SceneLayers.StaticMask(1 << 14, ex)) == 1 << 14, "static mask: layers the main camera doesn't draw stay out");
            var odd = new SceneExclusions(-1, 32, 9, 9, 9, 9, 9, 9, 9, 9, 0);
            Check(SceneLayers.StaticMask(~0, odd) == (~0 & ~(1 << 5) & ~(1 << 9)), "static mask: a layer outside 0..31 removes nothing");
        }

        private static RenderPair Pair(float x, int w, int generation, int water) =>
            new RenderPair(new Rect(x, 0f, 100f, 100f), w, w, generation, water);

        private static void RenderQueueTests()
        {
            var q = new RenderQueue();
            Check(q.Next(1) == null, "queue: empty gives nothing");
            RenderPair a = q.Add(Pair(0f, 64, 1, 0)), b = q.Add(Pair(200f, 64, 1, 0));
            Check(q.Count == 2, "queue: two different rects are both queued");
            Check(q.Next(1) == a, "queue: first in, first out");
            Check(q.Count == 1, "queue: Next takes only one");
            Check(q.Next(1) == b && q.Next(1) == null, "queue: then the second, then nothing");

            // The water moves twice while a render waits: only the newest level stays queued, in the old one's place.
            RenderPair w0 = q.Add(Pair(0f, 64, 1, 0)), other = q.Add(Pair(200f, 64, 1, 0));
            RenderPair w1 = q.Add(Pair(0f, 64, 1, 1)), w2 = q.Add(Pair(0f, 64, 1, 2));
            Check(q.Count == 2, "queue: a newer water level replaces the queued render of the same rect");
            Check(w0.Failed && w1.Failed && !w2.Failed, "queue: the replaced requests are marked failed, never left waiting");
            Check(q.Next(1) == w2 && q.Next(1) == other, "queue: the newest level keeps the replaced one's place");
            RenderPair same = q.Add(Pair(0f, 64, 1, 2));
            Check(q.Add(Pair(0f, 64, 1, 2)) == same && q.Count == 1, "queue: asking again for the same render gives the queued one");
            RenderPair sized = q.Add(Pair(0f, 128, 1, 2));
            Check(q.Count == 2 && !same.Failed, "queue: the same rect at another size is a different render");
            q.Clear();
            Check(q.Count == 0 && q.Next(1) == null, "queue: Clear empties it");
            Check(same.Failed && sized.Failed, "queue: cleared requests are marked failed");

            // A render asked for on an earlier hole is dropped, not rendered.
            RenderPair old = q.Add(Pair(0f, 64, 1, 0)), current = q.Add(Pair(200f, 64, 2, 0));
            Check(q.Next(2) == current, "queue: a stale generation is skipped");
            Check(old.Failed && q.Count == 0, "queue: and marked failed and dropped");
        }
    }
}
