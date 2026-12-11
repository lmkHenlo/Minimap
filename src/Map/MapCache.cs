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

        internal static bool TryLoad(string key, out Texture2D tex)
        {
            tex = null;
            string path = Path.Combine(Folder, key + ".png");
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

        internal static void Save(string key, Texture2D tex)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(Path.Combine(Folder, key + ".png"), tex.EncodeToPNG());
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Could not save the map: {e.Message}");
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
