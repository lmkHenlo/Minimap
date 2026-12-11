using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>
    /// Saved maps follow rising water or lava: a hole whose level moves keeps its terrain samples next to its saved
    /// map, so a later visit can recolour it at once; maps saved without samples are rebuilt when the level moves.
    /// </summary>
    internal static partial class Tests
    {
        private static void SampleFileTests()
        {
            const int w = 40, h = 30;
            var layer = new byte[w * h];
            var height = new float[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                layer[i] = (byte)((x / 7 + y / 5) % 4);
                height[i] = -12.5f + x * 0.37f + Mathf.Sin(y * 0.4f) * 6f;
            }
            layer[5] = MapRaster.NoTerrain;
            height[5] = 9999f; // unsampled pixels carry no height worth keeping

            byte[] file = SampleFile.Encode(layer, height, w, h, 3.25f, 1234);
            Check(SampleFile.TryDecode(file, w, h, out byte[] l2, out float[] h2, out float water, out int pools),
                  "saved samples read back");
            bool layersSame = l2 != null;
            float worst = 0f;
            for (int i = 0; layersSame && i < layer.Length; i++)
            {
                layersSame = l2[i] == layer[i];
                if (layer[i] != MapRaster.NoTerrain) worst = Mathf.Max(worst, Mathf.Abs(h2[i] - height[i]));
            }
            Check(layersSame, "every ground type comes back exactly (unsampled pixels too)");
            Check(worst <= 0.011f, $"heights come back within a centimetre (worst {worst * 100f:0.00} cm)");
            Check(Mathf.Approximately(water, 3.25f) && pools == 1234, "with the water level and pools the saved picture shows");
            Check(file.Length < w * h * 5 / 2, $"compressed well below the raw 5 bytes a pixel ({file.Length} bytes for {w * h} px)");
            Check(!SampleFile.TryDecode(file, w + 1, h, out _, out _, out _, out _), "samples for another size are refused");
            byte[] cut = new byte[file.Length - 10];
            System.Array.Copy(file, cut, cut.Length);
            Check(!SampleFile.TryDecode(cut, w, h, out _, out _, out _, out _), "a cut-off file is refused");

            // Loading a saved map brings its samples (as a raster ready to recolour) when they were saved.
            string dir = Path.Combine(Path.GetTempPath(), "hm_samples_test");
            Directory.CreateDirectory(dir);
            string png = Path.Combine(dir, "map.png");
            var pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(10, 20, 30, 255);
            File.WriteAllBytes(png, TestPng(pixels, w, h, -1, true));
            File.WriteAllBytes(SampleFile.PathFor(png), file);
            MapLoad withSamples = MapLoad.Start(png, w, h, 0.5f, new Vector2(100f, 200f));
            var wait = Stopwatch.StartNew();
            while (!withSamples.Done && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            Check(withSamples.Pixels != null && withSamples.Raster != null && withSamples.Raster.Layer[7] == layer[7]
                  && Mathf.Approximately(withSamples.Raster.MetresPerPixel, 0.5f) && withSamples.Raster.OriginWorld == new Vector2(100f, 200f),
                  "a saved map with samples loads with a raster for recolouring");
            Check(withSamples.SavedWater.HasValue && Mathf.Approximately(withSamples.SavedWater.Value, 3.25f) && withSamples.SavedPoolsKey == 1234,
                  "and knows which water level its picture shows");
            File.Delete(SampleFile.PathFor(png));
            MapLoad plain = MapLoad.Start(png, w, h, 0.5f, Vector2.zero);
            wait.Restart();
            while (!plain.Done && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            Check(plain.Pixels != null && plain.Raster == null && !plain.SavedWater.HasValue, "without samples it loads as before, with no raster");
            Directory.Delete(dir, true);

            // What a change of water or lava level leads to.
            Check(MapBuilder.WaterAction(true, false, false, true, true) == WaterResponse.Recolour, "samples at hand: recolour");
            Check(MapBuilder.WaterAction(true, false, false, false, true) == WaterResponse.Rebuild, "a saved map without samples: rebuild it");
            Check(MapBuilder.WaterAction(true, true, false, false, true) == WaterResponse.Wait, "not while a job runs (it is kept for later)");
            Check(MapBuilder.WaterAction(true, false, true, true, true) == WaterResponse.Wait, "not while a worker still holds the samples");
            Check(MapBuilder.WaterAction(false, false, false, true, true) == WaterResponse.None, "nothing when the level didn't move");
            Check(MapBuilder.WaterAction(true, false, false, false, false) == WaterResponse.Wait, "no map yet: wait for it");
        }
    }
}
