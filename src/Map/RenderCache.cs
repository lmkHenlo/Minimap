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

        /// <summary>Everything that changes the render, as a hex hash plus the water level.</summary>
        internal static string Key(string scene, string gameVersion, Vector3 cup, float metresPerPixel, int waterKey) =>
            MapCache.Key(scene, gameVersion, cup, metresPerPixel, RenderVersion) + "_w" + waterKey;

        /// <summary>Where a whole-hole render part ("satellite" or "cutout") is kept.</summary>
        internal static string PathFor(string key, string part) =>
            Path.Combine(MapCache.Folder, key + "_r" + RenderVersion + "_" + part + ".png");

        /// <summary>Where a detail tile's render part is kept (in the tile folder, so it is pruned with the tiles).</summary>
        internal static string TilePath(string holeKey, TileKey tile, int waterKey, string part) =>
            TilePathIn(MapCache.TileFolder, holeKey, tile, waterKey, part);

        internal static string TilePathIn(string folder, string holeKey, TileKey tile, int waterKey, string part) =>
            Path.Combine(folder, holeKey + "_" + tile.X + "_" + tile.Y + "_w" + waterKey + "_r" + RenderVersion + "_" + part + ".png");

        /// <summary>Saves both parts on a worker; the arrays must not change until it is done.</summary>
        internal static void Save(string key, Color32[] satellite, Color32[] cutout, int width, int height) =>
            Save(PathFor(key, SatellitePart), PathFor(key, CutoutPart), satellite, cutout, width, height);

        internal static void Save(string satellitePath, string cutoutPath, Color32[] satellite, Color32[] cutout, int width, int height)
        {
            if (satellite == null || cutout == null || satellite.Length != width * height || cutout.Length != width * height)
                return;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    // Cut-out first: a load needs both, so a half-saved pair reads as missing.
                    MapCache.WriteAtomic(cutoutPath, Encode(cutout, width, height));
                    MapCache.WriteAtomic(satellitePath, Encode(satellite, width, height));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Could not save the map render {Path.GetFileName(satellitePath)}: {e.Message}");
                }
            });
        }

        /// <summary>Starts loading both parts of a hole's render on a worker.</summary>
        internal static RenderLoad Start(string key, int width, int height) =>
            RenderLoad.Start(PathFor(key, SatellitePart), PathFor(key, CutoutPart), width, height);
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
        internal readonly int Width, Height;
        private readonly string _satellitePath, _cutoutPath;

        private RenderLoad(string satellitePath, string cutoutPath, int width, int height)
        {
            _satellitePath = satellitePath;
            _cutoutPath = cutoutPath;
            Width = width;
            Height = height;
        }

        internal static RenderLoad Start(string satellitePath, string cutoutPath, int width, int height)
        {
            var load = new RenderLoad(satellitePath, cutoutPath, width, height);
            System.Threading.ThreadPool.QueueUserWorkItem(_ => load.Run());
            return load;
        }

        private void Run()
        {
            try
            {
                Color32[] sat = Read(_satellitePath), cut = sat == null ? null : Read(_cutoutPath);
                if (sat == null || cut == null)
                {
                    Missing = true;
                    return;
                }
                Satellite = sat;
                Cutout = cut;
            }
            catch (Exception)
            {
                Missing = true; // never throws to the caller
            }
            finally
            {
                _done = true;
            }
        }

        /// <summary>The decoded pixels when the file exists, decodes and has exactly the wanted size; else null.</summary>
        private Color32[] Read(string path)
        {
            if (!File.Exists(path))
                return null;
            if (!PngDecoder.TryDecode(File.ReadAllBytes(path), out Color32[] pixels, out int w, out int h))
                return null;
            return w == Width && h == Height && pixels.Length == Width * Height ? pixels : null;
        }
    }
}
