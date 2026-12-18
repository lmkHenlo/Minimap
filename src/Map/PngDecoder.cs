using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Decodes the PNGs the mod saves (8-bit RGB or RGBA, not interlaced) without Unity, so saved maps can be read
    /// on a worker thread; Unity's own LoadImage only runs on the main thread. Anything else is refused and the
    /// caller falls back to LoadImage.
    /// </summary>
    internal static class PngDecoder
    {
        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        /// <summary>The image's pixels, bottom row first (as a texture holds them), or false.</summary>
        internal static bool TryDecode(byte[] file, out Color32[] pixels, out int width, out int height)
        {
            pixels = null;
            width = height = 0;
            try
            {
                return Decode(file, out pixels, out width, out height);
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is IndexOutOfRangeException || e is ArgumentException)
            {
                pixels = null;
                return false;
            }
        }

        private static bool Decode(byte[] file, out Color32[] pixels, out int width, out int height)
        {
            pixels = null;
            width = height = 0;
            if (file == null || file.Length < 8)
                return false;
            for (int i = 0; i < 8; i++)
                if (file[i] != Signature[i])
                    return false;

            int bpp = 0;
            var idat = new MemoryStream();
            int at = 8;
            bool ended = false;
            while (at + 8 <= file.Length)
            {
                int len = ReadBE(file, at);
                string type = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);
                int data = at + 8;
                if (len < 0 || data + len > file.Length)
                    return false;
                if (type == "IHDR")
                {
                    width = ReadBE(file, data);
                    height = ReadBE(file, data + 4);
                    byte depth = file[data + 8], colour = file[data + 9], interlace = file[data + 12];
                    if (depth != 8 || interlace != 0 || (colour != 6 && colour != 2) || width <= 0 || height <= 0)
                        return false;
                    bpp = colour == 6 ? 4 : 3;
                }
                else if (type == "IDAT")
                {
                    idat.Write(file, data, len);
                }
                else if (type == "IEND")
                {
                    ended = true;
                    break;
                }
                at = data + len + 4; // skip the CRC
            }
            if (!ended || bpp == 0 || idat.Length < 2)
                return false;

            int stride = width * bpp;
            var raw = new byte[(long)height * (stride + 1)];
            idat.Position = 2; // the zlib header; DeflateStream reads the raw deflate data after it
            using (var inflate = new DeflateStream(idat, CompressionMode.Decompress))
            {
                int got = 0;
                while (got < raw.Length)
                {
                    int n = inflate.Read(raw, got, raw.Length - got);
                    if (n <= 0)
                        return false;
                    got += n;
                }
            }

            pixels = new Color32[width * height];
            var prev = new byte[stride];
            var line = new byte[stride];
            for (int r = 0; r < height; r++)
            {
                int start = r * (stride + 1);
                byte filter = raw[start];
                for (int i = 0; i < stride; i++)
                {
                    int x = raw[start + 1 + i];
                    int a = i >= bpp ? line[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
                    switch (filter)
                    {
                        case 0: break;
                        case 1: x += a; break;
                        case 2: x += b; break;
                        case 3: x += (a + b) >> 1; break;
                        case 4: x += Paeth(a, b, c); break;
                        default: return false;
                    }
                    line[i] = (byte)x;
                }
                int row = (height - 1 - r) * width; // PNG rows run top down, textures bottom up
                for (int x = 0; x < width; x++)
                {
                    int i = x * bpp;
                    pixels[row + x] = new Color32(line[i], line[i + 1], line[i + 2], bpp == 4 ? line[i + 3] : (byte)255);
                }
                byte[] t = prev; prev = line; line = t;
            }
            return true;
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        private static int ReadBE(byte[] b, int at) => (b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3];
    }

    /// <summary>
    /// A saved map read, decoded and mipmapped on a worker. When <see cref="Done"/>: <see cref="Pixels"/> and
    /// <see cref="Mips"/> are ready, or <see cref="Missing"/> (no file), or neither (wrong size, or the worker
    /// couldn't decode it: <see cref="Error"/> says why, and the caller can try Unity's LoadImage instead).
    /// </summary>
    internal sealed class MapLoad
    {
        private volatile bool _done;

        internal bool Done => _done;
        internal bool Missing { get; private set; }
        internal Color32[] Pixels { get; private set; }
        internal Color32[][] Mips { get; private set; }
        internal string Error { get; private set; }
        /// <summary>The worker failed because this runtime lacks something (zlib, a type or method), not because of the file.</summary>
        internal bool RuntimeFailure { get; private set; }
        /// <summary>The saved terrain samples as a raster ready to recolour, when they were saved; else null.</summary>
        internal MapRaster Raster { get; private set; }
        /// <summary>With samples: the water level and pools the saved picture shows.</summary>
        internal float? SavedWater { get; private set; }
        internal int SavedPoolsKey { get; private set; }
        internal readonly string Path;
        internal readonly int Width, Height;
        private readonly float _mpp;
        private readonly Vector2 _origin;

        private MapLoad(string path, int width, int height, float mpp, Vector2 origin)
        {
            Path = path;
            Width = width;
            Height = height;
            _mpp = mpp;
            _origin = origin;
        }

        internal static MapLoad Start(string path, int width, int height, float metresPerPixel = 1f, Vector2 originWorld = default)
        {
            var load = new MapLoad(path, width, height, metresPerPixel, originWorld);
            System.Threading.ThreadPool.QueueUserWorkItem(_ => load.Run());
            return load;
        }

        /// <summary>Whether an exception means this runtime can't decode on a worker at all (rather than a bad file).</summary>
        internal static bool IsRuntimeError(Exception e) =>
            e is TypeLoadException || e is MissingMemberException || e is DllNotFoundException
            || e is EntryPointNotFoundException || e is NotSupportedException || e is TypeInitializationException
            || e is BadImageFormatException;

        private void Run()
        {
            try
            {
                if (!File.Exists(Path))
                {
                    Missing = true;
                    return;
                }
                if (!PngDecoder.TryDecode(File.ReadAllBytes(Path), out Color32[] pixels, out int w, out int h))
                {
                    Error = "not a PNG the mod can read off the main thread";
                    return;
                }
                if (w != Width || h != Height)
                {
                    Error = $"saved at {w}x{h}, wanted {Width}x{Height}";
                    return;
                }
                Mips = MipChain.Build(pixels, w, h);
                string samples = SampleFile.PathFor(Path);
                if (File.Exists(samples) &&
                    SampleFile.TryDecode(File.ReadAllBytes(samples), w, h, out byte[] layer, out float[] height, out byte[] cover, out byte[] coverTop, out float water, out int pools))
                {
                    var raster = new MapRaster(w, h, _mpp, _origin, layer, height, cover, coverTop);
                    raster.EnsureSamples();
                    Raster = raster;
                    SavedWater = water;
                    SavedPoolsKey = pools;
                }
                Pixels = pixels;
            }
            catch (Exception e)
            {
                Error = e.GetType().Name + ": " + e.Message;
                RuntimeFailure = IsRuntimeError(e); // e.g. no zlib in this runtime
            }
            finally
            {
                _done = true;
            }
        }
    }
}
