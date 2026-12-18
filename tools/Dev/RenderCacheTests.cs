using System;
using System.IO;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The render cache: keys, a save/load round trip, and bad files reading as missing.</summary>
    internal static partial class Tests
    {
        private static RenderLoad WaitLoad(RenderLoad l)
        {
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (!l.Done && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            return l;
        }

        private static void RenderCacheTests()
        {
            var cup = new Vector3(10f, 2f, 30f);
            string k = RenderCache.Key("Course", "1.0", cup, 1f, 5);
            Check(k == RenderCache.Key("Course", "1.0", cup, 1f, 5), "render key is stable");
            Check(k != RenderCache.Key("Course", "1.0", cup, 0.5f, 5), "render key differs by metres per pixel");
            Check(k != RenderCache.Key("Course", "1.0", cup, 1f, 6), "render key differs by water level");
            Check(k != RenderCache.Key("Other", "1.0", cup, 1f, 5), "render key differs by scene");
            Check(k != RenderCache.Key("Course", "1.1", cup, 1f, 5), "render key differs by game version");
            Check(k.EndsWith("_w5"),
                  "render key carries the water level");
            string tp = RenderCache.TilePathIn("t", "h", new TileKey(2, 3), 7);
            Check(tp != RenderCache.TilePathIn("t", "h", new TileKey(2, 3), 8)
                  && tp != RenderCache.TilePathIn("t", "h", new TileKey(3, 2), 7), "tile render paths differ by water and tile");
            Check(tp.Contains("_r" + RenderCache.RenderVersion), "render paths carry the render version");
            Check(RenderCache.PathIn(RenderCache.FolderUnder("maps"), k).StartsWith(Path.Combine("maps", "renders")) && RenderCache.PathIn("f", k).EndsWith("_r" + RenderCache.RenderVersion + ".png"), "hole renders live in their own folder, one file per pair");
                        Check(RenderCache.KeyFor(1, "Course", "1.0", cup, 1f, 5) != RenderCache.KeyFor(2, "Course", "1.0", cup, 1f, 5), "render key differs by render version");

            const int w = 6, h = 4;
            Color32[] sat = RcPixels(w * h, 1), cut = RcPixels(w * h, 2), satB = RcPixels(w * h, 3), cutB = RcPixels(w * h, 4);
            string dir = Path.Combine(Path.GetTempPath(), "hm_rendercache_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Func<Color32[], int, int, byte[]> old = RenderCache.Encode;
            try
            {
                RenderCache.Encode = (px, pw, ph) => TestPng(px, pw, ph, -1, true);
                string path = Path.Combine(dir, "pair.png");
                RenderCache.SaveTo(path, sat, cut, w, h);
                RcWaitSaved();
                RenderLoad ok = WaitLoad(RenderLoad.Start(path, w, h));
                Check(ok.Done && !ok.Missing && SameAll(sat, ok.Satellite) && SameAll(cut, ok.Cutout), "a saved render pair loads back equal (satellite and cut-out)");

                RenderCache.SaveTo(path, satB, cutB, w, h);
                RcWaitSaved();
                RenderLoad over = WaitLoad(RenderLoad.Start(path, w, h));
                Check(over.Done && !over.Missing && SameAll(satB, over.Satellite) && SameAll(cutB, over.Cutout), "saving over a pair gives the new pair, never a mix");

                RenderLoad none = WaitLoad(RenderLoad.Start(Path.Combine(dir, "no.png"), w, h));
                Check(none.Done && none.Missing && none.Satellite == null && none.Cutout == null, "no saved render: Missing");

                RenderLoad wide = WaitLoad(RenderLoad.Start(path, w + 1, h));
                Check(wide.Done && wide.Missing && wide.Satellite == null && wide.Error != null, "a render of another width: Missing, with a reason");
                RenderLoad tall = WaitLoad(RenderLoad.Start(path, w, h + 1));
                Check(tall.Done && tall.Missing && tall.Satellite == null, "a render of another height: Missing");
                RenderLoad half = WaitLoad(RenderLoad.Start(path, w, h * 2));
                Check(half.Done && half.Missing, "the right width and half the height: Missing");

                byte[] bytes = File.ReadAllBytes(path);
                string bad = Path.Combine(dir, "bad.png");
                File.WriteAllBytes(bad, RcCopy(bytes, bytes.Length - 25));
                RenderLoad cutoff = WaitLoad(RenderLoad.Start(bad, w, h));
                Check(cutoff.Done && cutoff.Missing && cutoff.Cutout == null, "a truncated file: Missing, no throw");

                File.WriteAllBytes(bad, new byte[] { 1, 2, 3 });
                RenderLoad junk = WaitLoad(RenderLoad.Start(bad, w, h));
                Check(junk.Done && junk.Missing, "a file that is not a PNG: Missing");

                // Pruning: oldest first, down to the limit.
                string pf = Path.Combine(dir, "prune");
                Directory.CreateDirectory(pf);
                for (int i = 0; i < 4; i++)
                {
                    string f = Path.Combine(pf, "f" + i + ".png");
                    File.WriteAllBytes(f, new byte[100]);
                    File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-10 + i));
                }
                MapCache.PruneFolder(pf, 250);
                Check(!File.Exists(Path.Combine(pf, "f0.png")) && !File.Exists(Path.Combine(pf, "f1.png"))
                      && File.Exists(Path.Combine(pf, "f2.png")) && File.Exists(Path.Combine(pf, "f3.png")), "render folder pruning removes the oldest files to fit the limit");
            }
            finally
            {
                RenderCache.Encode = old;
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        private static Color32[] RcPixels(int n, int seed)
        {
            var px = new Color32[n];
            for (int i = 0; i < n; i++)
                px[i] = new Color32((byte)(i * 9 + seed), (byte)(i * 5 + seed * 7), (byte)(200 - i + seed), (byte)(i * 10 + seed));
            return px;
        }

        private static void RcWaitSaved()
        {
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (RenderCache.Pending > 0 && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
        }

        private static byte[] RcCopy(byte[] b, int length)
        {
            var r = new byte[length];
            Array.Copy(b, r, length);
            return r;
        }
    }
}
