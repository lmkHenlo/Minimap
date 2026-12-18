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
                if (!ReadHeader(file, out width, out height, out int bpp, out int[] idat))
                    return false;
                var all = new Color32[width * height];
                if (!Inflate(file, idat, width, height, bpp, all, null, height))
                    return false;
                pixels = all;
                return true;
            }
            catch (Exception e) when (IsBadFile(e))
            {
                pixels = null;
                return false;
            }
        }

        /// <summary>
        /// Reads a picture saved as two stacked halves (see <see cref="PngEncoder.WriteStacked"/>): <paramref name="width"/>
        /// wide and 2 x <paramref name="height"/> tall, decoded straight into the lower half's and the upper half's arrays
        /// (each bottom row first), with no full-size buffer in between. A file of another size is refused before
        /// anything is decoded. <paramref name="error"/> says why it was refused.
        /// </summary>
        internal static bool TryDecodeStacked(byte[] file, int width, int height, out Color32[] lower, out Color32[] upper, out string error)
        {
            lower = upper = null;
            error = "not a PNG the mod can read";
            try
            {
                if (!ReadHeader(file, out int w, out int h, out int bpp, out int[] idat))
                    return false;
                if (w != width || h != height * 2)
                {
                    error = $"saved at {w}x{h}, wanted {width}x{height * 2}";
                    return false;
                }
                var lo = new Color32[width * height];
                var hi = new Color32[width * height];
                if (!Inflate(file, idat, w, h, bpp, lo, hi, height))
                    return false;
                lower = lo;
                upper = hi;
                error = null;
                return true;
            }
            catch (Exception e) when (IsBadFile(e))
            {
                return false;
            }
        }

        private static bool IsBadFile(Exception e) =>
            e is IOException || e is InvalidDataException || e is IndexOutOfRangeException || e is ArgumentException;

        /// <summary>Checks the signature and header and finds the image data chunks (as offset, length pairs), without copying them.</summary>
        private static bool ReadHeader(byte[] file, out int width, out int height, out int bpp, out int[] idat)
        {
            width = height = bpp = 0;
            idat = null;
            if (file == null || file.Length < 8)
                return false;
            for (int i = 0; i < 8; i++)
                if (file[i] != Signature[i])
                    return false;

            var chunks = new System.Collections.Generic.List<int>();
            int at = 8;
            bool ended = false;
            long idatBytes = 0;
            while (at + 8 <= file.Length)
            {
                int len = ReadBE(file, at);
                int data = at + 8;
                if (len < 0 || data + (long)len > file.Length)
                    return false;
                if (IsType(file, at + 4, 'I', 'H', 'D', 'R'))
                {
                    if (len < 13)
                        return false;
                    width = ReadBE(file, data);
                    height = ReadBE(file, data + 4);
                    byte depth = file[data + 8], colour = file[data + 9], interlace = file[data + 12];
                    if (depth != 8 || interlace != 0 || (colour != 6 && colour != 2) || width <= 0 || height <= 0)
                        return false;
                    bpp = colour == 6 ? 4 : 3;
                }
                else if (IsType(file, at + 4, 'I', 'D', 'A', 'T'))
                {
                    chunks.Add(data);
                    chunks.Add(len);
                    idatBytes += len;
                }
                else if (IsType(file, at + 4, 'I', 'E', 'N', 'D'))
                {
                    ended = true;
                    break;
                }
                at = data + len + 4; // skip the CRC
            }
            if (!ended || bpp == 0 || idatBytes < 2 || (long)width * height > int.MaxValue / 8)
                return false;
            idat = chunks.ToArray();
            return true;
        }

        private static bool IsType(byte[] b, int at, char c0, char c1, char c2, char c3) =>
            b[at] == c0 && b[at + 1] == c1 && b[at + 2] == c2 && b[at + 3] == c3;

        /// <summary>
        /// Inflates the image data one row at a time and writes the pixels: texture rows below <paramref name="split"/>
        /// into <paramref name="lower"/>, the rest into <paramref name="upper"/> (both bottom row first).
        /// </summary>
        private static bool Inflate(byte[] file, int[] idat, int width, int height, int bpp, Color32[] lower, Color32[] upper, int split)
        {
            int stride = width * bpp;
            var prev = new byte[stride];
            var line = new byte[stride + 1]; // the filter byte, then the row
            var row = new byte[stride];
            var source = new ChunkStream(file, idat);
            source.Skip(2); // the zlib header; DeflateStream reads the raw deflate data after it
            using (var inflate = new DeflateStream(source, CompressionMode.Decompress))
            {
                for (int r = 0; r < height; r++)
                {
                    int got = 0;
                    while (got < line.Length)
                    {
                        int n = inflate.Read(line, got, line.Length - got);
                        if (n <= 0)
                            return false;
                        got += n;
                    }
                    byte filter = line[0];
                    for (int i = 0; i < stride; i++)
                    {
                        int x = line[i + 1];
                        int a = i >= bpp ? row[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
                        switch (filter)
                        {
                            case 0: break;
                            case 1: x += a; break;
                            case 2: x += b; break;
                            case 3: x += (a + b) >> 1; break;
                            case 4: x += Paeth(a, b, c); break;
                            default: return false;
                        }
                        row[i] = (byte)x;
                    }
                    int texRow = height - 1 - r; // PNG rows run top down, textures bottom up
                    Color32[] dest = texRow < split ? lower : upper;
                    int start = (texRow < split ? texRow : texRow - split) * width;
                    for (int x = 0; x < width; x++)
                    {
                        int i = x * bpp;
                        dest[start + x] = new Color32(row[i], row[i + 1], row[i + 2], bpp == 4 ? row[i + 3] : (byte)255);
                    }
                    byte[] t = prev; prev = row; row = t;
                }
            }
            return true;
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        private static int ReadBE(byte[] b, int at) => (b[at] << 24) | (b[at + 1] << 16) | (b[at + 2] << 8) | b[at + 3];

        /// <summary>Reads the image data chunks of a file in place, one after another, as one stream.</summary>
        private sealed class ChunkStream : Stream
        {
            private readonly byte[] _file;
            private readonly int[] _chunks;
            private int _chunk, _at, _left;

            internal ChunkStream(byte[] file, int[] chunks)
            {
                _file = file;
                _chunks = chunks;
                _chunk = -2;
                NextChunk();
            }

            private void NextChunk()
            {
                _chunk += 2;
                if (_chunk < _chunks.Length)
                {
                    _at = _chunks[_chunk];
                    _left = _chunks[_chunk + 1];
                }
                else
                    _left = 0;
            }

            internal void Skip(int n)
            {
                var b = new byte[n];
                int got = 0;
                while (got < n)
                {
                    int r = Read(b, got, n - got);
                    if (r <= 0)
                        throw new InvalidDataException("image data cut short");
                    got += r;
                }
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                while (_left == 0 && _chunk < _chunks.Length)
                    NextChunk();
                if (_left == 0)
                    return 0;
                int n = Math.Min(count, _left);
                Buffer.BlockCopy(_file, _at, buffer, offset, n);
                _at += n;
                _left -= n;
                return n;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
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
