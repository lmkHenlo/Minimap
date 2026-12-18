using System;
using System.IO;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Saved overhead renders: the satellite picture and the ready-made object cut-out for a hole or detail tile,
    /// kept in <see cref="MapCache.Folder"/> (so clearing the saved maps clears them too) and keyed by detail and water level.
    /// </summary>
    internal static class RenderCache
    {
        /// <summary>Raise when the look of a render changes (camera, light or cut-out), so old files are not reused.</summary>
        internal const int RenderVersion = 1;

        internal const string SatellitePart = "satellite";
        internal const string CutoutPart = "cutout";

        /// <summary>Turns a PNG's pixels (bottom row first) into file bytes; tests replace it (Unity's encoder needs the engine).</summary>
        internal static Func<Color32[], int, int, byte[]> Encode = (pixels, w, h) =>
            ImageConversion.EncodeArrayToPNG(pixels, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, (uint)w, (uint)h);

        /// <summary>Whole-hole renders live here, kept under <see cref="FolderLimitBytes"/> by <see cref="PruneInBackground"/>.</summary>
        internal static string Folder => FolderUnder(MapCache.Folder);

        /// <summary>The render folder inside a map cache folder.</summary>
        internal static string FolderUnder(string mapFolder) => Path.Combine(mapFolder, "renders");
        internal const long FolderLimitBytes = 512L * 1024 * 1024;

        /// <summary>Everything that changes the render, as a hex hash plus the water level.</summary>
        internal static string Key(string scene, string gameVersion, Vector3 cup, float metresPerPixel, int waterKey) =>
            KeyFor(RenderVersion, scene, gameVersion, cup, metresPerPixel, waterKey);

        internal static string KeyFor(int version, string scene, string gameVersion, Vector3 cup, float metresPerPixel, int waterKey) =>
            MapCache.Key(scene, gameVersion, cup, metresPerPixel, version) + "_w" + waterKey;

        /// <summary>Where a whole-hole render pair (one file, see <see cref="SaveTo"/>) is kept.</summary>
        internal static string PathFor(string key) => PathIn(Folder, key);

        internal static string PathIn(string folder, string key) => Path.Combine(folder, key + "_r" + RenderVersion + ".png");

        /// <summary>Where a detail tile's render pair is kept (in the tile folder, so it is pruned with the tiles).</summary>
        internal static string TilePath(string holeKey, TileKey tile, int waterKey) =>
            TilePathIn(MapCache.TileFolder, holeKey, tile, waterKey);

        internal static string TilePathIn(string folder, string holeKey, TileKey tile, int waterKey) =>
            Path.Combine(folder, holeKey + "_" + tile.X + "_" + tile.Y + "_w" + waterKey + "_r" + RenderVersion + ".png");

        private static int _pending;
        private static int _warned;

        /// <summary>Saves still running on a worker (tests wait for zero).</summary>
        internal static int Pending => System.Threading.Volatile.Read(ref _pending);

        /// <summary>Saves a hole's pair on a worker; the arrays must not change until it is done.</summary>
        internal static void Save(string key, Color32[] satellite, Color32[] cutout, int width, int height) =>
            SaveTo(PathFor(key), satellite, cutout, width, height);

        /// <summary>
        /// Saves the pair as ONE file, so a load can never see half of one save and half of another: an RGBA PNG
        /// <paramref name="width"/> wide and 2 x <paramref name="height"/> tall, the satellite rows first, then the cut-out rows.
        /// </summary>
        internal static void SaveTo(string path, Color32[] satellite, Color32[] cutout, int width, int height)
        {
            if (satellite == null || cutout == null || satellite.Length != width * height || cutout.Length != width * height)
            {
                if (System.Threading.Interlocked.Exchange(ref _warned, 1) == 0)
                    Plugin.Log.LogWarning("Could not save a map render: its pixel arrays are missing or the wrong size.");
                return;
            }
            System.Threading.Interlocked.Increment(ref _pending);
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var both = new Color32[width * height * 2];
                    Array.Copy(satellite, 0, both, 0, satellite.Length);
                    Array.Copy(cutout, 0, both, satellite.Length, cutout.Length);
                    MapCache.WriteAtomic(path, Encode(both, width, height * 2));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Could not save the map render {Path.GetFileName(path)}: {e.Message}");
                }
                finally
                {
                    System.Threading.Interlocked.Decrement(ref _pending);
                }
            });
        }

        /// <summary>Starts loading a hole's render pair on a worker.</summary>
        internal static RenderLoad Start(string key, int width, int height) => RenderLoad.Start(PathFor(key), width, height);
    }

    /// <summary>
    /// A saved render pair read and decoded on a worker. When <see cref="Done"/>: both arrays are the exact size asked
    /// for, or <see cref="Missing"/> (no file, or one that is cut off, unreadable or of another size): render it again.
    /// </summary>
    internal sealed class RenderLoad
    {
        private volatile bool _done;

        internal bool Done => _done;
        internal bool Missing { get; private set; }
        internal Color32[] Satellite { get; private set; }
        internal Color32[] Cutout { get; private set; }
        /// <summary>Why it is <see cref="Missing"/> when the file was there but unusable; null for no file.</summary>
        internal string Error { get; private set; }
        internal readonly int Width, Height;
        private readonly string _path;

        private RenderLoad(string path, int width, int height)
        {
            _path = path;
            Width = width;
            Height = height;
        }

        internal static RenderLoad Start(string path, int width, int height)
        {
            var load = new RenderLoad(path, width, height);
            System.Threading.ThreadPool.QueueUserWorkItem(_ => load.Run());
            return load;
        }

        private void Run()
        {
            try
            {
                if (!File.Exists(_path))
                {
                    Missing = true;
                    return;
                }
                if (!PngDecoder.TryDecode(File.ReadAllBytes(_path), out Color32[] both, out int w, out int h))
                {
                    Error = "not a PNG the mod can read";
                    Missing = true;
                    return;
                }
                int n = Width * Height;
                if (w != Width || h != Height * 2 || both.Length != n * 2)
                {
                    Error = $"saved at {w}x{h}, wanted {Width}x{Height * 2}";
                    Missing = true;
                    return;
                }
                var sat = new Color32[n];
                var cut = new Color32[n];
                Array.Copy(both, 0, sat, 0, n);
                Array.Copy(both, n, cut, 0, n);
                Satellite = sat;
                Cutout = cut;
            }
            catch (Exception e)
            {
                Error = e.GetType().Name + ": " + e.Message;
                Missing = true; // never throws to the caller
            }
            finally
            {
                _done = true;
            }
        }
    }
}
