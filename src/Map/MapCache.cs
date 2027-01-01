using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using UnityEngine;

namespace Minimap
{
    /// <summary>Finished hole maps saved as PNGs, so each hole is built only once.</summary>
    internal static class MapCache
    {
        internal static string Folder => Path.Combine(Paths.CachePath, "lmkHenlo-Minimap");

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
                    WriteAtomic(path, png);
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
                WriteAtomic(path, tex.EncodeToPNG());
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Could not save the map: {e.Message}");
            }
        }

        /// <summary>
        /// Writes a whole file or nothing: to a temp file first, then moved over the old one. A quit or crash mid-save
        /// leaves the old file (or none), never a cut-off one; a leftover temp file is tidied by <see cref="PruneTiles"/>.
        /// </summary>
        internal static void WriteAtomic(string path, byte[] bytes) =>
            WriteAtomic(path, s => s.Write(bytes, 0, bytes.Length));

        /// <summary>As <see cref="WriteAtomic(string, byte[])"/>, with the file's bytes written by <paramref name="write"/> as they are made.</summary>
        internal static void WriteAtomic(string path, Action<Stream> write)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + TempSuffix;
            try
            {
                using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 64 * 1024))
                    write(file);
                if (!File.Exists(path))
                {
                    File.Move(temp, path);
                    return;
                }
                try
                {
                    File.Replace(temp, path, null);
                }
                catch (Exception e) when (!(e is UnauthorizedAccessException))
                {
                    // A runtime or file system without an atomic replace: swap as quickly as possible instead.
                    File.Delete(path);
                    File.Move(temp, path);
                }
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (Exception) { /* tidied later */ }
            }
        }

        internal const string TempSuffix = ".tmp";

        /// <summary>Deletes temp files left by a save cut short (older than an hour, so none still being written).</summary>
        private static void DeleteStaleTemps(string folder)
        {
            if (!Directory.Exists(folder))
                return;
            DateTime cutoff = DateTime.UtcNow.AddHours(-1);
            foreach (FileInfo f in new DirectoryInfo(folder).GetFiles("*" + TempSuffix))
                if (f.LastWriteTimeUtc < cutoff)
                    f.Delete();
        }

        private static int _pruning;

        /// <summary>Runs <see cref="PruneTiles"/> on a worker (scanning a full folder takes a while); one at a time.</summary>
        internal static void PruneTilesInBackground(long limitBytes)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _pruning, 1, 0) != 0)
                return;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { PruneTiles(limitBytes); PruneFolder(RenderCache.Folder, RenderCache.FolderLimitBytes); }
                finally { System.Threading.Interlocked.Exchange(ref _pruning, 0); }
            });
        }

        /// <summary>
        /// Prunes <paramref name="folder"/> on the calling worker, unless a prune is already running (one at a time,
        /// shared with <see cref="PruneTilesInBackground"/>). Returns whether it ran.
        /// </summary>
        internal static bool TryPruneNow(string folder, long limitBytes)
        {
            if (System.Threading.Interlocked.CompareExchange(ref _pruning, 1, 0) != 0)
                return false;
            try { PruneFolder(folder, limitBytes); }
            finally { System.Threading.Interlocked.Exchange(ref _pruning, 0); }
            return true;
        }

        /// <summary>Deletes the oldest saved tiles until the tile folder is under <paramref name="limitBytes"/>.</summary>
        internal static void PruneTiles(long limitBytes)
        {
            try { DeleteStaleTemps(Folder); }
            catch (Exception) { /* tidied next time */ }
            PruneFolder(TileFolder, limitBytes);
        }

        /// <summary>Deletes the oldest PNGs (and stale temp files) in <paramref name="folder"/> until it is under <paramref name="limitBytes"/>.</summary>
        internal static void PruneFolder(string folder, long limitBytes)
        {
            try
            {
                DeleteStaleTemps(folder);
                if (!Directory.Exists(folder))
                    return;
                FileInfo[] files = new DirectoryInfo(folder).GetFiles("*.png");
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
                Plugin.Log?.LogInfo($"Deleted {deleted} old saved map files from {Path.GetFileName(folder)}.");
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"Could not tidy the saved maps in {Path.GetFileName(folder)}: {e.Message}");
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
