using System;
using System.IO;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Saved overhead renders, for a hole or detail tile: one picture whose colours are the satellite view and whose alpha
    /// says what is an object and how dark the shadows are (what Drawn lays over its map, see <see cref="SceneImage"/>),
    /// kept in <see cref="MapCache.Folder"/> (so clearing the saved maps clears them too) and keyed by detail and water level.
    /// </summary>
    internal static class RenderCache
    {
        /// <summary>Raise when the look of a render changes (camera, light, or what its alpha says), so old files are not reused.</summary>
        internal const int RenderVersion = 11; // 9: real objects and shadows, roofs cut to the pixel; 10: giant trees opened; 11: cuts well above the lava at its highest

        /// <summary>Whole-hole renders live here, kept under <see cref="FolderLimitBytes"/> after each save (see <see cref="SaveHoleTo"/>).</summary>
        internal static string Folder => FolderUnder(MapCache.Folder);

        /// <summary>The render folder inside a map cache folder.</summary>
        internal static string FolderUnder(string mapFolder) => Path.Combine(mapFolder, "renders");
        internal const long FolderLimitBytes = 1024L * 1024 * 1024; // every hole at one detail is about 600 MB

        /// <summary>Everything that changes the render, as a hex hash plus the water level.</summary>
        internal static string Key(string scene, string gameVersion, Vector3 cup, float metresPerPixel, int waterKey) =>
            KeyFor(RenderVersion, scene, gameVersion, cup, metresPerPixel, waterKey);

        internal static string KeyFor(int version, string scene, string gameVersion, Vector3 cup, float metresPerPixel, int waterKey) =>
            HoleKeyFor(version, scene, gameVersion, cup, metresPerPixel) + "_w" + waterKey;

        /// <summary>The hole's part of <see cref="Key"/>, the same at every water level: one save per hole runs at a time.</summary>
        internal static string HoleKey(string scene, string gameVersion, Vector3 cup, float metresPerPixel) =>
            HoleKeyFor(RenderVersion, scene, gameVersion, cup, metresPerPixel);

        private static string HoleKeyFor(int version, string scene, string gameVersion, Vector3 cup, float metresPerPixel) =>
            MapCache.Key(scene, gameVersion, cup, metresPerPixel, version);

        /// <summary>Where a whole-hole render is kept.</summary>
        internal static string PathFor(string key) => PathIn(Folder, key);

        internal static string PathIn(string folder, string key) => Path.Combine(folder, key + "_r" + RenderVersion + ".png");

        /// <summary>
        /// The water level of a hole's saved render: <paramref name="wanted"/> if there is one of that, else any there is,
        /// for holes where the lava is drawn live over it; <paramref name="wanted"/> too when there is none.
        /// </summary>
        internal static int StoredLevel(string folder, string holeKey, int wanted)
        {
            if (File.Exists(PathIn(folder, holeKey + "_w" + wanted)) || !Directory.Exists(folder))
                return wanted;
            string start = holeKey + "_w", end = "_r" + RenderVersion + ".png";
            foreach (string path in Directory.GetFiles(folder, start + "*" + end))
            {
                string name = Path.GetFileName(path);
                if (name.Length > start.Length + end.Length && int.TryParse(name.Substring(start.Length, name.Length - start.Length - end.Length),
                    System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int level))
                    return level;
            }
            return wanted;
        }

        /// <summary>Where a detail tile's render is kept (in the tile folder, so it is pruned with the tiles).</summary>
        internal static string TilePath(string holeKey, TileKey tile, int waterKey) =>
            TilePathIn(MapCache.TileFolder, holeKey, tile, waterKey);

        internal static string TilePathIn(string folder, string holeKey, TileKey tile, int waterKey) =>
            Path.Combine(folder, holeKey + "_" + tile.X + "_" + tile.Y + "_w" + waterKey + "_r" + RenderVersion + ".png");

        /// <summary>Where a hole's view without its lava (or water) is kept, and that of the lava alone, for holes where it rises and falls.</summary>
        internal static (string dry, string lava) LavaPaths(string folder, string holeKey) =>
            (PathIn(folder, holeKey + "_dry"), PathIn(folder, holeKey + "_lava"));

        /// <summary>Saves those two on workers; the arrays must not change until it is done.</summary>
        internal static void SaveLava(string folder, string holeKey, BigArray<Color32> dry, BigArray<Color32> lava, int width, int height, long limitBytes)
        {
            (string dryPath, string lavaPath) = LavaPaths(folder, holeKey);
            Queue(dryPath, dry, width, height, null);
            Queue(lavaPath, lava, width, height, () => MapCache.TryPruneNow(folder, limitBytes));
        }

        /// <summary>Reads them back (on a worker); false unless both are there and this size.</summary>
        internal static bool TryLoadLava(string folder, string holeKey, int width, int height, out BigArray<Color32> dry, out BigArray<Color32> lava)
        {
            lava = null;
            (string dryPath, string lavaPath) = LavaPaths(folder, holeKey);
            return TryRead(dryPath, width, height, out dry, out _) && TryRead(lavaPath, width, height, out lava, out _);
        }

        /// <summary>A saved render, or false and why it is no use (null when there is none).</summary>
        internal static bool TryRead(string path, int width, int height, out BigArray<Color32> picture, out string why)
        {
            picture = null;
            why = null;
            if (!File.Exists(path))
                return false;
            using FileStream file = PngDecoder.Open(path);
            return PngDecoder.TryDecode(file, width, height, out picture, out why);
        }

        private static int _pending;
        private static int _warned;
        private static readonly System.Collections.Generic.HashSet<string> SavingHoles = new System.Collections.Generic.HashSet<string>();

        /// <summary>Saves still running on a worker (tests wait for zero).</summary>
        internal static int Pending => System.Threading.Volatile.Read(ref _pending);

        /// <summary>
        /// Saves a hole's whole-map render on a worker, then prunes the render folder; the array must not change until it
        /// is done. Returns false (nothing saved) while an earlier save for the same hole is still running.
        /// </summary>
        internal static bool SaveHole(string holeKey, string key, BigArray<Color32> picture, int width, int height) =>
            SaveHoleTo(Folder, holeKey, key, picture, width, height, FolderLimitBytes);

        /// <summary>
        /// <see cref="SaveHole"/> into <paramref name="folder"/>: written as <see cref="PathIn"/>, then the folder is pruned to
        /// <paramref name="limitBytes"/> (skipped if a prune is already running; the next save tidies it).
        /// </summary>
        internal static bool SaveHoleTo(string folder, string holeKey, string key, BigArray<Color32> picture, int width, int height, long limitBytes)
        {
            lock (SavingHoles)
            {
                if (SavingHoles.Contains(holeKey))
                    return false;
                SavingHoles.Add(holeKey);
            }
            bool queued = Queue(PathIn(folder, key), picture, width, height, () =>
            {
                try { MapCache.TryPruneNow(folder, limitBytes); }
                finally { lock (SavingHoles) SavingHoles.Remove(holeKey); }
            });
            if (!queued)
                lock (SavingHoles) SavingHoles.Remove(holeKey);
            return queued;
        }

        /// <summary>Saves a render as one RGBA PNG, on a worker; the array must not change until it is done.</summary>
        internal static void SaveTo(string path, BigArray<Color32> picture, int width, int height) =>
            Queue(path, picture, width, height, null);

        private static bool Queue(string path, BigArray<Color32> picture, int width, int height, Action after)
        {
            if (picture == null || picture.Length != width * height)
            {
                if (System.Threading.Interlocked.Exchange(ref _warned, 1) == 0)
                    Plugin.Log?.LogWarning("Could not save a map render: its pixels are missing or the wrong size.");
                return false;
            }
            System.Threading.Interlocked.Increment(ref _pending);
            Workers.Run(() =>
            {
                try
                {
                    MapCache.WriteAtomic(path, s => PngEncoder.Write(s, picture, width, height));
                }
                catch (Exception e)
                {
                    Plugin.Log?.LogWarning($"Could not save the map render {Path.GetFileName(path)}: {e.Message}");
                }
                try
                {
                    after?.Invoke();
                }
                catch (Exception e)
                {
                    Plugin.Log?.LogWarning($"Could not tidy the saved map renders: {e.Message}");
                }
                finally
                {
                    System.Threading.Interlocked.Decrement(ref _pending);
                }
            });
            return true;
        }

        /// <summary>Starts loading a hole's render on a worker.</summary>
        internal static RenderLoad Start(string key, int width, int height) => RenderLoad.Start(PathFor(key), width, height);
    }

    /// <summary>
    /// A saved render read and decoded on a worker. When <see cref="Done"/>: <see cref="Picture"/> is the exact size asked
    /// for, or <see cref="Missing"/> (no file, or one that is cut off, unreadable or of another size): render it again.
    /// </summary>
    internal sealed class RenderLoad
    {
        private volatile bool _done;

        internal bool Done => _done;
        internal bool Missing { get; private set; }
        internal BigArray<Color32> Picture { get; private set; }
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
            Workers.Run(() => load.Run());
            return load;
        }

        private void Run()
        {
            try
            {
                Missing = !RenderCache.TryRead(_path, Width, Height, out BigArray<Color32> picture, out string why);
                Error = why;
                Picture = picture;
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
