using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>
    /// Saved maps load without stalling the game (seen in game: 64 ms for a 2554 x 2479 map, decoded by LoadImage on
    /// the main thread): the PNG is decoded on a worker and only uploaded on the main thread.
    /// </summary>
    internal static partial class Tests
    {
        private static void PngLoadTests()
        {
            const int w = 7, h = 5;
            BigArray<Color32> src = new Color32[w * h]; // bottom row first, like a texture
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                src[y * w + x] = new Color32((byte)(x * 30 + y), (byte)(y * 40), (byte)(x * y * 7), (byte)(255 - x * 3));

            foreach (int filter in new[] { 0, 1, 2, 3, 4, -1 })
            {
                byte[] png = TestPng(src, w, h, filter, alpha: true);
                bool ok = Bytes.ReadPng(png, out BigArray<Color32> got, out int gw, out int gh);
                Check(ok && gw == w && gh == h && SameAll(src, got), $"RGBA PNG with {(filter < 0 ? "mixed" : "filter " + filter)} rows decodes exactly");
            }
            byte[] rgb = TestPng(src, w, h, -1, alpha: false);
            Check(Bytes.ReadPng(rgb, out BigArray<Color32> rgbPixels, out _, out _) && rgbPixels[3 * w + 2].a == 255 && rgbPixels[3 * w + 2].r == src[3 * w + 2].r,
                  "RGB PNG decodes with full alpha");
            Check(!Bytes.ReadPng(new byte[] { 1, 2, 3 }, out _, out _, out _), "not a PNG: refused, so the caller can fall back");
            byte[] broken = TestPng(src, w, h, 0, true);
            Array.Resize(ref broken, broken.Length - 30);
            Check(!Bytes.ReadPng(broken, out _, out _, out _), "a cut-off PNG: refused");

            // In the background: read, decode and mipmaps; the caller only waits and uploads.
            string path = Path.Combine(Path.GetTempPath(), "hm_pngload_test.png");
            File.WriteAllBytes(path, TestPng(src, w, h, -1, true));
            MapLoad load = MapLoad.Start(path, w, h);
            var wait = Stopwatch.StartNew();
            while (!load.Done && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            Check(load.Done && load.Pixels != null && SameAll(src, load.Pixels), "a saved map loads on a worker with the right pixels");
            Check(load.Mips != null && load.Mips.Length == 2, $"with its mipmaps (7 x 5 -> 3 x 2 -> 1 x 1: {load.Mips?.Length} levels)");
            MapLoad wrongSize = MapLoad.Start(path, w + 1, h);
            wait.Restart();
            while (!wrongSize.Done && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            Check(wrongSize.Done && wrongSize.Pixels == null && !wrongSize.Missing, "a saved map of another size is not used");
            MapLoad missing = MapLoad.Start(path + ".none", w, h);
            wait.Restart();
            while (!missing.Done && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            Check(missing.Done && missing.Missing, "no saved map: reported as missing (so it is built)");
            File.Delete(path);
        }

        private static bool SameAll(BigArray<Color32> a, BigArray<Color32> b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (!Same(a[i], b[i]) || a[i].a != b[i].a) return false;
            return true;
        }

        /// <summary>A PNG like Unity writes: top row first. filter -1 cycles through all five filter types.</summary>
        private static byte[] TestPng(BigArray<Color32> bottomFirst, int w, int h, int filter, bool alpha)
        {
            int bpp = alpha ? 4 : 3;
            var raw = new List<byte>();
            byte[] prev = new byte[w * bpp];
            for (int r = 0; r < h; r++)
            {
                int f = filter < 0 ? r % 5 : filter;
                var line = new byte[w * bpp];
                for (int x = 0; x < w; x++)
                {
                    Color32 c = bottomFirst[(h - 1 - r) * w + x];
                    line[x * bpp] = c.r; line[x * bpp + 1] = c.g; line[x * bpp + 2] = c.b;
                    if (alpha) line[x * bpp + 3] = c.a;
                }
                raw.Add((byte)f);
                for (int i = 0; i < line.Length; i++)
                {
                    int a = i >= bpp ? line[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
                    int pred = f == 1 ? a : f == 2 ? b : f == 3 ? (a + b) / 2 : f == 4 ? Paeth(a, b, c) : 0;
                    raw.Add((byte)(line[i] - pred));
                }
                prev = line;
            }
            var z = new MemoryStream();
            z.WriteByte(0x78); z.WriteByte(0x9C);
            using (var d = new DeflateStream(z, System.IO.Compression.CompressionLevel.Optimal, true))
                d.Write(raw.ToArray(), 0, raw.Count);
            z.Write(new byte[4], 0, 4); // adler-32 (not checked)
            var png = new MemoryStream();
            png.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            var ihdr = new byte[13];
            WriteBE(ihdr, 0, w); WriteBE(ihdr, 4, h); ihdr[8] = 8; ihdr[9] = (byte)(alpha ? 6 : 2);
            Chunk(png, "IHDR", ihdr);
            byte[] data = z.ToArray();
            int half = data.Length / 2; // split over two IDAT chunks, as encoders may
            Chunk(png, "IDAT", data.AsSpan(0, half).ToArray());
            Chunk(png, "IDAT", data.AsSpan(half).ToArray());
            Chunk(png, "IEND", new byte[0]);
            return png.ToArray();
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        private static void WriteBE(byte[] b, int at, int v) { b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v; }

        private static void Chunk(Stream s, string type, byte[] data)
        {
            var len = new byte[4]; WriteBE(len, 0, data.Length);
            s.Write(len, 0, 4);
            s.Write(System.Text.Encoding.ASCII.GetBytes(type), 0, 4);
            s.Write(data, 0, data.Length);
            s.Write(new byte[4], 0, 4); // CRC (not checked)
        }
    }
}
