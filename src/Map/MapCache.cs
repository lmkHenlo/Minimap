using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>Finished hole maps saved as PNGs, so each hole is built only once.</summary>
    internal static class MapCache
    {
        internal static string Folder => Path.Combine(Paths.CachePath, "HenlosMinimap");

        /// <summary>A hex SHA-1 of everything that changes the image; the cup is rounded to 0.1 m.</summary>
        internal static string Key(string sceneName, string gameVersion, Vector3 cup, float metresPerPixel, int styleVersion)
        {
            string text = string.Join("|",
                sceneName ?? "",
                gameVersion ?? "",
                Round(cup.x), Round(cup.y), Round(cup.z),
                metresPerPixel.ToString("0.###", CultureInfo.InvariantCulture),
                styleVersion.ToString(CultureInfo.InvariantCulture));
            using (SHA1 sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                var sb = new StringBuilder(40);
                foreach (byte b in hash) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static string Round(float v) => (Mathf.Round(v * 10f) / 10f).ToString("0.0", CultureInfo.InvariantCulture);

        internal static bool TryLoad(string key, out Texture2D tex) => TryLoadFile(Path.Combine(Folder, key + ".png"), out tex);

        internal static void Save(string key, Texture2D tex) => SaveFile(MapPath(key), tex);

        internal static string MapPath(string key) => Path.Combine(Folder, key + ".png");

        /// <summary>Saved detail tiles live here, kept under <see cref="TileFolderLimitBytes"/> by <see cref="PruneTiles"/>.</summary>
        internal static string TileFolder => Path.Combine(Folder, "tiles");
        internal const long TileFolderLimitBytes = 256L * 1024 * 1024;

        internal static string TilePath(string holeKey, TileKey tile, int waterKey) =>
            Path.Combine(TileFolder, holeKey + "_" + tile.X + "_" + tile.Y + "_w" + waterKey + ".png");

        internal static bool TryLoadFile(string path, out Texture2D tex)
        {
            tex = null;
            if (!File.Exists(path))
                return false;
            try
            {
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (!t.LoadImage(File.ReadAllBytes(path)))
                {
                    UnityEngine.Object.Destroy(t);
                    return false;
                }
                if (t.mipmapCount <= 1 && (t.width > 1 || t.height > 1))
                {
                    // The loaded image came without a mip chain: copy it into one that has it.
                    var mipped = new Texture2D(t.width, t.height, TextureFormat.RGBA32, true);
                    mipped.SetPixels32(t.GetPixels32());
                    mipped.Apply(true, false);
                    UnityEngine.Object.Destroy(t);
                    t = mipped;
                }
                Prepare(t);
                tex = t;
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Could not read the saved map {path}: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// Saves pixels (bottom row first, like a texture) as a PNG; encoding takes tens of milliseconds for a big map,
        /// so it and the write happen on a worker. <paramref name="pixels"/> must not change until it is done.
        /// </summary>
        internal static void SaveInBackground(string path, Color32[] pixels, int width, int height)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    byte[] png = ImageConversion.EncodeArrayToPNG(pixels, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, (uint)width, (uint)height);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, png);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Could not save the map {Path.GetFileName(path)}: {e.Message}");
                }
            });
        }

        internal static void SaveFile(string path, Texture2D tex)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Could not save the map: {e.Message}");
            }
        }

        /// <summary>Deletes the oldest saved tiles until the tile folder is under <paramref name="limitBytes"/>.</summary>
        internal static void PruneTiles(long limitBytes)
        {
            try
            {
                if (!Directory.Exists(TileFolder))
                    return;
                FileInfo[] files = new DirectoryInfo(TileFolder).GetFiles("*.png");
                long total = 0;
                foreach (FileInfo f in files)
                    total += f.Length;
                if (total <= limitBytes)
                    return;
                Array.Sort(files, (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
                int deleted = 0;
                for (int i = 0; i < files.Length && total > limitBytes; i++, deleted++)
                {
                    total -= files[i].Length;
                    files[i].Delete();
                }
                Plugin.Log.LogInfo($"Deleted {deleted} old saved map tiles.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Could not tidy the saved map tiles: {e.Message}");
            }
        }

        internal static void Clear()
        {
            try
            {
                if (Directory.Exists(Folder))
                    Directory.Delete(Folder, true);
                Plugin.Log.LogInfo("Saved hole maps deleted.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Could not delete the saved maps: {e.Message}");
            }
        }

        internal static void Prepare(Texture2D t)
        {
            // Trilinear: blends between mip levels, so no shimmer or sudden sharpening while zooming.
            t.filterMode = FilterMode.Trilinear;
            t.wrapMode = TextureWrapMode.Clamp;
            t.anisoLevel = 1; // the map is only ever seen face-on
            t.mipMapBias = -0.25f; // a touch sharper than the default level choice
        }
    }
}
