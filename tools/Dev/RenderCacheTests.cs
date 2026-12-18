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
            string tp = RenderCache.TilePathIn("t", "h", new TileKey(2, 3), 7, "cutout");
            Check(tp != RenderCache.TilePathIn("t", "h", new TileKey(2, 3), 8, "cutout")
                  && tp != RenderCache.TilePathIn("t", "h", new TileKey(2, 3), 7, "satellite")
                  && tp != RenderCache.TilePathIn("t", "h", new TileKey(3, 2), 7, "cutout"), "tile render paths differ by water, part and tile");
            Check(tp.Contains("_r" + RenderCache.RenderVersion + "_"), "render paths carry the render version");

            const int w = 6, h = 4;
            var sat = new Color32[w * h];
            var cut = new Color32[w * h];
            for (int i = 0; i < sat.Length; i++)
            {
                sat[i] = new Color32((byte)(i * 9), (byte)(i * 5), (byte)(200 - i), 255);
                cut[i] = new Color32((byte)(i * 3), (byte)(i * 7), (byte)(i * 2), (byte)(i * 10));
            }
            string dir = Path.Combine(Path.GetTempPath(), "hm_rendercache_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Func<Color32[], int, int, byte[]> old = RenderCache.Encode;
            try
            {
                RenderCache.Encode = (px, pw, ph) => TestPng(px, pw, ph, -1, true);
                string sp = Path.Combine(dir, "s.png"), cp = Path.Combine(dir, "c.png");
                RenderCache.Save(sp, cp, sat, cut, w, h);
                var wait = System.Diagnostics.Stopwatch.StartNew();
                while (!(File.Exists(sp) && File.Exists(cp)) && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(2);
                RenderLoad ok = WaitLoad(RenderLoad.Start(sp, cp, w, h));
                Check(ok.Done && !ok.Missing && SameAll(sat, ok.Satellite) && SameAll(cut, ok.Cutout), "a saved render pair loads back equal (satellite and cut-out)");

                RenderLoad none = WaitLoad(RenderLoad.Start(Path.Combine(dir, "no.png"), cp, w, h));
                Check(none.Done && none.Missing && none.Satellite == null && none.Cutout == null, "no saved render: Missing");

                RenderLoad size = WaitLoad(RenderLoad.Start(sp, cp, w + 1, h));
                Check(size.Done && size.Missing && size.Satellite == null, "a render of another size: Missing");

                byte[] bytes = File.ReadAllBytes(cp);
                string bad = Path.Combine(dir, "bad.png");
                File.WriteAllBytes(bad, bytes.AsSpanCopy(bytes.Length - 25));
                RenderLoad cutoff = WaitLoad(RenderLoad.Start(sp, bad, w, h));
                Check(cutoff.Done && cutoff.Missing && cutoff.Cutout == null, "a truncated file: Missing, no throw");

                File.WriteAllBytes(bad, new byte[] { 1, 2, 3 });
                RenderLoad junk = WaitLoad(RenderLoad.Start(bad, cp, w, h));
                Check(junk.Done && junk.Missing, "a file that is not a PNG: Missing");
            }
            finally
            {
                RenderCache.Encode = old;
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }

        private static byte[] AsSpanCopy(this byte[] b, int length)
        {
            var r = new byte[length];
            Array.Copy(b, r, length);
            return r;
        }
    }
}
