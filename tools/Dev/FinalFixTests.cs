using System;
using System.IO;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>
    /// The final review's fixes: render saves that don't pile up (no full-size combined copy, one save per hole, pruned
    /// from the render side), a failed water step that doesn't leave old renders composed, and renders that only turn
    /// off for real, repeated failures.
    /// </summary>
    internal static partial class Tests
    {
        private static void FinalFixTests()
        {
            RenderPairFileTests();
            HoleSaveTests();
            RenderFailureTests();
            SceneRenderWorksTests();
            AbandonedPairTests();
        }

        private static void RenderPairFileTests()
        {
            const int w = 512, h = 512, n = w * h;
            Color32[] sat = RcPixels(n, 5), cut = RcPixels(n, 6);
            string dir = Path.Combine(Path.GetTempPath(), "hm_finalfix_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                string path = Path.Combine(dir, "pair.png");
                long before = GC.GetTotalAllocatedBytes(true);
                RenderCache.SaveTo(path, sat, cut, w, h);
                RcWaitSaved();
                long saveBytes = GC.GetTotalAllocatedBytes(true) - before;
                Check(File.Exists(path), "a render pair is saved without Unity's encoder");
                Check(saveBytes < n * 4L, $"saving a pair makes no full-size copy of it ({saveBytes / 1024} KB allocated for two {n * 4 / 1024} KB pictures)");

                // Still one PNG, w x 2h, satellite rows at the bottom: the same file older versions wrote.
                Check(PngDecoder.TryDecode(File.ReadAllBytes(path), out Color32[] both, out int bw, out int bh) && bw == w && bh == h * 2
                      && SameAll(sat, Slice(both, 0, n)) && SameAll(cut, Slice(both, n, n)), "the saved pair is one w x 2h PNG, satellite first, any PNG reader reads it");

                long fileLength = new FileInfo(path).Length;
                before = GC.GetTotalAllocatedBytes(true);
                RenderLoad load = WaitLoad(RenderLoad.Start(path, w, h));
                long loadBytes = GC.GetTotalAllocatedBytes(true) - before;
                Check(load.Done && !load.Missing && SameAll(sat, load.Satellite) && SameAll(cut, load.Cutout), "the saved pair loads back equal");
                Check(loadBytes < 2L * n * 4 + fileLength + 256 * 1024,
                      $"loading decodes straight into the two pictures ({loadBytes / 1024} KB allocated; two pictures {2 * n * 4 / 1024} KB, file {fileLength / 1024} KB)");

                // A file of another size is refused before the pictures are made.
                before = GC.GetTotalAllocatedBytes(true);
                RenderLoad wrong = WaitLoad(RenderLoad.Start(path, w / 2, h / 2));
                long wrongBytes = GC.GetTotalAllocatedBytes(true) - before;
                Check(wrong.Missing && wrong.Error != null && wrongBytes < fileLength + 256 * 1024, "a pair of another size is refused without decoding it");

                // Pairs written by an older version (Unity's encoder, any filters, split IDAT) still load.
                const int sw = 7, sh = 5;
                Color32[] s2 = RcPixels(sw * sh, 1), c2 = RcPixels(sw * sh, 2);
                var old = new Color32[sw * sh * 2];
                Array.Copy(s2, old, sw * sh);
                Array.Copy(c2, 0, old, sw * sh, sw * sh);
                string oldPath = Path.Combine(dir, "old.png");
                File.WriteAllBytes(oldPath, TestPng(old, sw, sh * 2, -1, true));
                RenderLoad oldLoad = WaitLoad(RenderLoad.Start(oldPath, sw, sh));
                Check(!oldLoad.Missing && SameAll(s2, oldLoad.Satellite) && SameAll(c2, oldLoad.Cutout), "a pair saved by an older version loads");
                File.WriteAllBytes(oldPath, TestPng(old, sw, sh * 2, -1, false));
                oldLoad = WaitLoad(RenderLoad.Start(oldPath, sw, sh));
                Check(!oldLoad.Missing && oldLoad.Satellite[3].a == 255 && oldLoad.Satellite[3].r == s2[3].r, "an RGB pair loads with full alpha");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        private static Color32[] Slice(Color32[] a, int at, int n)
        {
            var r = new Color32[n];
            Array.Copy(a, at, r, 0, n);
            return r;
        }

        private static void HoleSaveTests()
        {
            const int w = 256, h = 256;
            Color32[] sat = RcPixels(w * h, 7), cut = RcPixels(w * h, 8);
            string dir = Path.Combine(Path.GetTempPath(), "hm_finalfix_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                // I1: a whole-hole save prunes the render folder, whether or not detail tiles ever run.
                Directory.CreateDirectory(dir);
                for (int i = 0; i < 4; i++)
                {
                    string f = Path.Combine(dir, "old" + i + ".png");
                    File.WriteAllBytes(f, new byte[100_000]);
                    File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-10 + i));
                }
                bool started = RenderCache.SaveHoleTo(dir, "holeA", "holeA_w1", sat, cut, w, h, 250_000);
                bool second = RenderCache.SaveHoleTo(dir, "holeA", "holeA_w2", sat, cut, w, h, 250_000);
                RcWaitSaved();
                Check(started, "a hole's first save starts");
                Check(!second, "a second save for the same hole never starts while the first is pending");
                Check(File.Exists(RenderCache.PathIn(dir, "holeA_w1")) && !File.Exists(RenderCache.PathIn(dir, "holeA_w2")), "only the first save is written");
                Check(!File.Exists(Path.Combine(dir, "old0.png")) && !File.Exists(Path.Combine(dir, "old1.png")),
                      "a whole-hole save prunes the render folder to its limit, oldest first");
                Check(RenderCache.SaveHoleTo(dir, "holeA", "holeA_w2", sat, cut, w, h, long.MaxValue), "once the save is done the hole may save again");
                bool other = RenderCache.SaveHoleTo(dir, "holeB", "holeB_w1", sat, cut, w, h, long.MaxValue);
                RcWaitSaved();
                Check(other, "another hole's save is not held up by the first hole's");

                // I2 (a): a hole saves its whole-map renders for the first level it gets renders for, and no later one.
                Check(MapBuilder.SaveWholeRenders(firstForHole: true), "the first renders made on a hole are saved");
                Check(!MapBuilder.SaveWholeRenders(firstForHole: false), "renders for a later water level on the same hole are not saved");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        private static void RenderFailureTests()
        {
            // M1: a failed render for a new level drops the renders of the old level, so the drawn picture shows.
            Check(MapBuilder.DropRendersAfterFailure(haveRenders: true, rendersWater: 3, water: 4), "a failed new water level drops the old level's renders");
            Check(!MapBuilder.DropRendersAfterFailure(haveRenders: true, rendersWater: 4, water: 4), "renders of the failed level itself are not dropped");
            Check(!MapBuilder.DropRendersAfterFailure(haveRenders: false, rendersWater: 3, water: 4), "no renders: nothing to drop");

            // A dropped (not broken) whole-hole pair is redone once; a broken one, or renders turned off, is not.
            Check(MapBuilder.RetryRender(dropped: true, renderWorks: true, dropsSoFar: 0), "a dropped whole-hole render is redone once");
            Check(!MapBuilder.RetryRender(dropped: true, renderWorks: true, dropsSoFar: 1), "but not twice");
            Check(!MapBuilder.RetryRender(dropped: false, renderWorks: true, dropsSoFar: 0), "a broken render is not redone");
            Check(!MapBuilder.RetryRender(dropped: true, renderWorks: false, dropsSoFar: 0), "renders turned off: not redone");

            // M3 (a): one readback error drops that pair; only repeated errors turn renders off.
            Check(!SceneRender.ReadbackErrorDisables(1) && !SceneRender.ReadbackErrorDisables(2), "one or two readback errors don't turn renders off");
            Check(SceneRender.ReadbackErrorDisables(3), "a third readback error in a session turns renders off");

            // M5: what a landing readback does.
            Check(SceneRender.OnLanded(failed: true, stale: false, hasError: false, length: 4, expected: 4) == Readback.Ignore, "a pair already failed or dropped: ignored, nothing copied");
            Check(SceneRender.OnLanded(false, stale: true, false, 4, 4) == Readback.Drop, "a pair for an earlier hole: dropped");
            Check(SceneRender.OnLanded(false, false, hasError: true, 4, 4) == Readback.Error, "a readback error: counted");
            Check(SceneRender.OnLanded(false, false, false, length: 3, expected: 4) == Readback.WrongSize, "the wrong size: renders off");
            Check(SceneRender.OnLanded(false, false, false, 4, 4) == Readback.Copy, "a good readback is copied");
        }

        private static void SceneRenderWorksTests()
        {
            var masks = new CoverMasks(1 << 23, 1 << 14, 1 << 8);
            Check(SceneRender.WorksFrom(false, true, true, masks), "renders work with the members, async readback and the three layers");
            Check(!SceneRender.WorksFrom(false, true, asyncReadback: false, masks), "M4: no async GPU readback: renders off");
            Check(!SceneRender.WorksFrom(true, true, true, masks), "renders broken: off");
            Check(!SceneRender.WorksFrom(false, false, true, masks), "a missing game member: off");
            Check(!SceneRender.WorksFrom(false, true, true, new CoverMasks(1 << 23, 0, 1 << 8)), "a missing layer: off");

            // M3 (b): a failure in the sampled trees-and-structures pass doesn't take the layer masks (and so the renders) with it.
            var reading = new CoverMasks(1 << 23, 1 << 14, 1 << 8);
            CoverLayers.ResetForTests();
            CoverLayers.TestReader = () => reading;
            CoverLayers.Disable("the cover pass failed");
            CoverMasks after = CoverLayers.Current;
            Check(!CoverLayers.Works, "a failed cover pass turns the sampled cover off");
            Check(after.Solid != 0 && after.Foliage != 0 && after.Raised != 0, "but the layer masks are still read");
            Check(SceneRender.WorksFrom(false, true, true, after), "so the renders keep working");
            CoverLayers.ResetForTests();
            CoverLayers.TestReader = () => throw new InvalidOperationException("boom");
            _ = CoverLayers.Current;
            CoverLayers.TestReader = () => reading;
            Check(CoverLayers.Current.Solid == 0, "layers that couldn't be read stay unread for the session");
            CoverLayers.ResetForTests();
        }

        private static void AbandonedPairTests()
        {
            // M5: a queued pair that was abandoned is never handed out again for the same render.
            var q = new RenderQueue();
            RenderPair a = q.Add(Pair(0f, 64, 1, 0));
            a.Fail();
            RenderPair b = q.Add(Pair(0f, 64, 1, 0));
            Check(b != a && !b.Failed && q.Count == 1, "asking again for an abandoned queued render queues a fresh one");
            Check(q.Next(1) == b, "and the fresh one is rendered");

            // A tile whose style step is cancelled abandons its pair, so the readback skips the copy.
            RenderPair requested = null;
            string nowhere = Path.Combine(Path.GetTempPath(), "hm_none_" + Guid.NewGuid().ToString("N") + ".png");
            var job = new TileStyleJob(MapView.Satellite, 5, 9, new Rect(0, 0, 10, 10), 8, false, null, nowhere,
                                       (r, pw, ph, g, wk) => requested = new RenderPair(r, pw, ph, g, wk), (p, s, c, pw, ph) => { });
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (requested == null && wait.ElapsedMilliseconds < 5000)
            {
                job.Step();
                System.Threading.Thread.Sleep(1);
            }
            job.Cancel();
            Check(requested != null && requested.Failed, "a cancelled tile marks its pair failed (its readback is skipped)");
        }
    }
}
