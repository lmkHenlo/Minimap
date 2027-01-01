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

        /// <summary>The image's pixels, bottom row first (as a texture holds them), or false. Any size.</summary>
        internal static bool TryDecode(Stream file, out BigArray<Color32> pixels, out int width, out int height)
        {
            width = height = 0;
            return Decode(file, ref width, ref height, out pixels, out _);
        }

        /// <summary>
        /// As <see cref="TryDecode(Stream, out BigArray{Color32}, out int, out int)"/> for a picture that must be this size: another is
        /// refused before anything is decoded. <paramref name="error"/> says why it was refused.
        /// </summary>
        internal static bool TryDecode(Stream file, int width, int height, out BigArray<Color32> pixels, out string error) =>
            Decode(file, ref width, ref height, out pixels, out error);

        /// <summary>Opens a saved picture to be read from start to end.</summary>
        internal static FileStream Open(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 64 * 1024, FileOptions.SequentialScan);

        private static bool Decode(Stream file, ref int width, ref int height, out BigArray<Color32> pixels, out string error)
        {
            pixels = null;
            error = "not a PNG the mod can read";
            try
            {
                var chunks = new ChunkStream(file);
                if (!chunks.ReadHeader(out int w, out int h, out int bpp))
                    return false;
                if (width != 0 && (w != width || h != height))
                {
                    error = $"saved at {w}x{h}, wanted {width}x{height}";
                    return false;
                }
                BigArray<Color32> all = PictureArrays.Rent(w * h);
                if (!Inflate(chunks, w, h, bpp, all) || !chunks.EndsWell())
                    return false;
                width = w;
                height = h;
                pixels = all;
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

        /// <summary>Inflates the image data one row at a time and writes the pixels, bottom row first.</summary>
        private static bool Inflate(ChunkStream source, int width, int height, int bpp, BigArray<Color32> pixels)
        {
            int stride = width * bpp;
            var prev = new byte[stride];
            var line = new byte[stride + 1]; // the filter byte, then the row
            var row = new byte[stride];
            source.Skip(2); // the zlib header; DeflateStream reads the raw deflate data after it
            using (var inflate = new DeflateStream(source, CompressionMode.Decompress, true))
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
                    int start = (height - 1 - r) * width; // PNG rows run top down, textures bottom up
                    for (int x = 0; x < width; x++)
                    {
                        int i = x * bpp;
                        pixels[start + x] = new Color32(row[i], row[i + 1], row[i + 2], bpp == 4 ? row[i + 3] : (byte)255);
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

        /// <summary>A PNG read from start to end: its header, then the image data of all its chunks as one stream.</summary>
        private sealed class ChunkStream : Stream
        {
            private readonly Stream _file;
            private readonly byte[] _small = new byte[16];
            private int _left;
            private bool _over;
            private string _type;

            internal ChunkStream(Stream file) => _file = file;

            /// <summary>Checks the signature and header and goes to the image data; false for anything the mod doesn't write.</summary>
            internal bool ReadHeader(out int width, out int height, out int bpp)
            {
                width = height = bpp = 0;
                if (!Fill(8))
                    return false;
                for (int i = 0; i < 8; i++)
                    if (_small[i] != Signature[i])
                        return false;
                while (NextChunk())
                {
                    if (_type == "IDAT")
                        return bpp != 0;
                    if (_type == "IEND")
                        return false;
                    int length = _left;
                    if (_type == "IHDR")
                    {
                        if (length < 13 || !Fill(13))
                            return false;
                        width = ReadBE(_small, 0);
                        height = ReadBE(_small, 4);
                        byte depth = _small[8], colour = _small[9], interlace = _small[12];
                        if (depth != 8 || interlace != 0 || (colour != 6 && colour != 2) || width <= 0 || height <= 0 || (long)width * height > int.MaxValue / 8)
                            return false;
                        bpp = colour == 6 ? 4 : 3;
                        length -= 13;
                    }
                    if (!Pass(length + 4)) // with its check sum
                        return false;
                }
                return false;
            }

            /// <summary>After the last row: the rest of the file is there too, so it was not cut short.</summary>
            internal bool EndsWell()
            {
                while (!_over)
                {
                    if (!Pass(_left))
                        return false;
                    _left = 0;
                    AfterData();
                }
                return _type == "IEND";
            }

            /// <summary>Reads a chunk's length and type.</summary>
            private bool NextChunk()
            {
                _type = null;
                if (!Fill(8))
                    return false;
                _left = ReadBE(_small, 0);
                _type = "" + (char)_small[4] + (char)_small[5] + (char)_small[6] + (char)_small[7];
                return _left >= 0;
            }

            private void AfterData()
            {
                if (Pass(4) && NextChunk() && _type == "IDAT")
                    return;
                _left = 0;
                _over = true;
            }

            private bool Fill(int count)
            {
                int got = 0;
                while (got < count)
                {
                    int r = _file.Read(_small, got, count - got);
                    if (r <= 0)
                        return false;
                    got += r;
                }
                return true;
            }

            private bool Pass(int count)
            {
                while (count > 0)
                {
                    int step = Math.Min(count, _small.Length);
                    if (!Fill(step))
                        return false;
                    count -= step;
                }
                return true;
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
                while (_left == 0 && !_over)
                    AfterData();
                if (_left == 0 || count == 0)
                    return 0;
                int n = _file.Read(buffer, offset, Math.Min(count, _left));
                if (n <= 0)
                {
                    _over = true;
                    _left = 0;
                    _type = null;
                    return 0;
                }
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
        internal BigArray<Color32> Pixels { get; private set; }
        internal BigArray<Color32>[] Mips { get; private set; }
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
                BigArray<Color32> pixels;
                int w, h;
                using (FileStream file = PngDecoder.Open(Path))
                    if (!PngDecoder.TryDecode(file, out pixels, out w, out h))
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
                if (File.Exists(samples))
                    using (FileStream file = PngDecoder.Open(samples))
                        if (SampleFile.TryRead(file, w, h, out BigArray<byte> layer, out BigArray<float> height, out BigArray<byte> cover, out BigArray<byte> coverTop, out float water, out int pools))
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
