using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace Minimap.Dev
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

            byte[] file = Bytes.Samples(layer, height, null, null, w, h, 3.25f, 1234);
            Check(Bytes.ReadSamples(file, w, h, out BigArray<byte> l2, out BigArray<float> h2, out BigArray<byte> c2, out BigArray<byte> t2, out float water, out int pools),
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
            Check(!Bytes.ReadSamples(file, w + 1, h, out _, out _, out _, out _, out _, out _), "samples for another size are refused");
            byte[] cut = new byte[file.Length - 10];
            System.Array.Copy(file, cut, cut.Length);
            Check(!Bytes.ReadSamples(cut, w, h, out _, out _, out _, out _, out _, out _), "a cut-off file is refused");

            Check(c2 == null && t2 == null, "a file saved without cover decodes with none");

            // Cover and its tops ride along in the same file.
            var cover = new byte[w * h];
            var coverTop = new byte[w * h];
            for (int i = 0; i < cover.Length; i++) { cover[i] = (byte)(i % 5); coverTop[i] = (byte)(i * 7 % 251); }
            byte[] withCover = Bytes.Samples(layer, height, cover, coverTop, w, h, 3.25f, 1234);
            bool coverBack = Bytes.ReadSamples(withCover, w, h, out BigArray<byte> l3, out _, out BigArray<byte> c3, out BigArray<byte> t3, out _, out _)
                             && c3 != null && t3 != null && c3.Length == cover.Length && t3.Length == coverTop.Length && l3[7] == layer[7];
            for (int i = 0; coverBack && i < cover.Length; i++)
                coverBack = c3[i] == cover[i] && t3[i] == coverTop[i];
            Check(coverBack, "cover and tops survive saving");
            byte[] cutCover = new byte[withCover.Length - 10];
            System.Array.Copy(withCover, cutCover, cutCover.Length);
            Check(!Bytes.ReadSamples(cutCover, w, h, out _, out _, out _, out _, out _, out _), "a cut-off file with cover is refused");

            // A 0.1.x file ("HMS1", no flags field) is stale and not used.
            var old = new byte[file.Length];
            System.Array.Copy(file, old, old.Length);
            old[0] = 0x31; old[1] = 0x53; old[2] = 0x4D; old[3] = 0x48;
            Check(!Bytes.ReadSamples(old, w, h, out _, out _, out _, out _, out _, out _), "0.1.x sample files are not used");

            // A raster refuses cover that does not fit (a corrupt or mismatched file fails at load, not on the worker).
            bool threw1 = false, threw2 = false, threw3 = false;
            try { new MapRaster(w, h, 1f, Vector2.zero, layer, height, cover, null); } catch (System.ArgumentException) { threw1 = true; }
            try { new MapRaster(w, h, 1f, Vector2.zero, layer, height, null, coverTop); } catch (System.ArgumentException) { threw2 = true; }
            try { new MapRaster(w, h, 1f, Vector2.zero, layer, height, cover, new byte[3]); } catch (System.ArgumentException) { threw3 = true; }
            Check(threw1 && threw2 && threw3, "a raster needs cover and tops together, each one byte a pixel");
            Check(new MapRaster(w, h, 1f, Vector2.zero, layer, height, cover, coverTop).HasCover, "matching cover is accepted");

            // Loading a saved map brings its samples (as a raster ready to recolour) when they were saved.
            string dir = Path.Combine(Path.GetTempPath(), "hm_samples_test");
            Directory.CreateDirectory(dir);
            string png = Path.Combine(dir, "map.png");
            BigArray<Color32> pixels = new Color32[w * h];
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
            File.WriteAllBytes(SampleFile.PathFor(png), withCover);
            MapLoad coverLoad = MapLoad.Start(png, w, h, 0.5f, Vector2.zero);
            wait.Restart();
            while (!coverLoad.Done && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            bool coverLoaded = coverLoad.Pixels != null && coverLoad.Raster != null && coverLoad.Raster.HasCover;
            for (int i = 0; coverLoaded && i < cover.Length; i++)
                coverLoaded = coverLoad.Raster.Cover[i] == cover[i] && coverLoad.Raster.CoverTop[i] == coverTop[i];
            Check(coverLoaded, "a saved map whose samples carry cover loads with that cover (through the worker load)");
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
