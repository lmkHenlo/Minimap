using System;
using System.IO;
using UnityEngine;

namespace Minimap.Dev
{
    internal static partial class Tests
    {
        /// <summary>What a lava hole's overhead styles need is made once and then read from disk: both must give the same map.</summary>
        private static void SavedLavaTests()
        {
            const int w = 300, h = 210, n = w * h;
            var rng = new System.Random(11);
            BigArray<Color32> dry = RcPixels(n, 1), lava = RcPixels(n, 2), drawnDry = RcPixels(n, 3), drawnWet = RcPixels(n, 4);
            var stands = new BigArray<bool>(n);
            for (int i = 0; i < n; i++)
            {
                lava[i].a = (byte)(i % w < 100 ? rng.Next(256) : i % w < 200 ? 255 : 0);
                stands[i] = i / w % 30 < 9;
            }
            (BigArray<Color32>, BigArray<Color32>)[] Maps(BigArray<Color32> from, BigArray<Color32> molten, BigArray<bool> out_)
            {
                var made = new (BigArray<Color32>, BigArray<Color32>)[4];
                for (int k = 0; k < made.Length; k++)
                {
                    made[k] = (new BigArray<Color32>(n), new BigArray<Color32>(n));
                    if (k == 0) LavaPicture.Satellite(from, out_, molten, null, made[k].Item1, made[k].Item2);
                    else LavaPicture.Drawn(drawnDry, drawnWet, from, out_, molten, k == 1, k == 3, made[k].Item1, made[k].Item2);
                }
                return made;
            }
            bool Same((BigArray<Color32>, BigArray<Color32>)[] a, (BigArray<Color32>, BigArray<Color32>)[] b)
            {
                for (int k = 0; k < a.Length; k++)
                    if (!SameAll(a[k].Item1, b[k].Item1) || !SameAll(a[k].Item2, b[k].Item2)) return false;
                return true;
            }
            (BigArray<Color32>, BigArray<Color32>)[] before = Maps(dry, lava, stands);
            LavaPicture.Pack(lava, stands);
            Check(Same(before, Maps(dry, lava, stands)), "lava: with what stands out of it in its own alpha, the maps stay the same");

            string folder = Path.Combine(Path.GetTempPath(), "hm_lava_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                Check(!RenderCache.TryLoadLava(folder, "hole", w, h, out _, out _), "lava: none saved yet");
                RenderCache.SaveLava(folder, "hole", dry, lava, w, h, long.MaxValue);
                RcWaitSaved();
                Check(RenderCache.TryLoadLava(folder, "hole", w, h, out BigArray<Color32> dry2, out BigArray<Color32> lava2) && Same(before, Maps(dry2, lava2, LavaPicture.Unpack(lava2))),
                      "lava: saved and read back, the maps are the same again");
                Check(RenderCache.StoredLevel(folder, "hole", 7000) == 7000, "lava: its files are not taken for the hole's view at some level");
                Check(!RenderCache.TryLoadLava(folder, "hole", w + 1, h, out _, out _) && !RenderCache.TryLoadLava(folder, "other", w, h, out _, out _), "lava: not for another size or hole");
                File.Delete(RenderCache.LavaPaths(folder, "hole").lava);
                Check(!RenderCache.TryLoadLava(folder, "hole", w, h, out _, out _), "lava: one of the two alone is no use");
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        }
    }
}
