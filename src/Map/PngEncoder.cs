using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Writes the mod's render pairs as PNGs without Unity and without a combined copy of the two pictures: rows are
    /// filtered and compressed one at a time straight into the output, so a worker can save a 4096 x 4096 pair while
    /// holding only a few rows. Read back by <see cref="PngDecoder"/> (or any PNG reader).
    /// </summary>
    internal static class PngEncoder
    {
        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
        private static readonly uint[] CrcTable = MakeCrcTable();
        private const int ChunkBytes = 256 * 1024;

        /// <summary>
        /// Writes an 8-bit RGBA PNG <paramref name="width"/> wide and 2 x <paramref name="height"/> tall whose bottom half is
        /// <paramref name="lower"/> and top half <paramref name="upper"/> (both bottom row first, as textures hold them): the
        /// same file as one picture of <paramref name="lower"/> followed by <paramref name="upper"/>.
        /// </summary>
        internal static void WriteStacked(Stream output, Color32[] lower, Color32[] upper, int width, int height)
        {
            if (lower == null || upper == null || width <= 0 || height <= 0 ||
                lower.Length != width * height || upper.Length != width * height)
                throw new ArgumentException("the two pictures must both be width x height");
            output.Write(Signature, 0, Signature.Length);
            var header = new byte[13];
            WriteBE(header, 0, width);
            WriteBE(header, 4, height * 2);
            header[8] = 8; // bits per channel
            header[9] = 6; // RGBA
            WriteChunk(output, "IHDR", header, header.Length);

            int stride = width * 4;
            var line = new byte[stride + 1];
            var prev = new byte[stride];
            var cur = new byte[stride];
            uint adlerA = 1, adlerB = 0;
            using (var idat = new IdatStream(output))
            {
                idat.WriteByte(0x78); // zlib header: deflate, 32 KB window
                idat.WriteByte(0x9C);
                using (var deflate = new DeflateStream(idat, System.IO.Compression.CompressionLevel.Optimal, true))
                {
                    // PNG rows run top down: the upper picture's top row first.
                    for (int r = 0; r < height * 2; r++)
                    {
                        int texRow = height * 2 - 1 - r;
                        Color32[] src = texRow >= height ? upper : lower;
                        int start = (texRow >= height ? texRow - height : texRow) * width;
                        for (int x = 0; x < width; x++)
                        {
                            Color32 c = src[start + x];
                            int i = x * 4;
                            cur[i] = c.r;
                            cur[i + 1] = c.g;
                            cur[i + 2] = c.b;
                            cur[i + 3] = c.a;
                        }
                        // The Up filter on all but the first row: cheap, and photos and flat cut-outs both shrink well with it.
                        line[0] = r == 0 ? (byte)0 : (byte)2;
                        for (int i = 0; i < stride; i++)
                            line[i + 1] = (byte)(cur[i] - (r == 0 ? 0 : prev[i]));
                        Adler(line, ref adlerA, ref adlerB);
                        deflate.Write(line, 0, line.Length);
                        byte[] t = prev; prev = cur; cur = t;
                    }
                }
                var adler = new byte[4];
                WriteBE(adler, 0, (int)((adlerB << 16) | adlerA));
                idat.Write(adler, 0, 4);
            }
            WriteChunk(output, "IEND", Array.Empty<byte>(), 0);
        }

        private static void Adler(byte[] data, ref uint a, ref uint b)
        {
            const uint Mod = 65521;
            int i = 0;
            while (i < data.Length)
            {
                int end = Math.Min(data.Length, i + 5552); // the longest run that can't overflow before the modulo
                for (; i < end; i++)
                {
                    a += data[i];
                    b += a;
                }
                a %= Mod;
                b %= Mod;
            }
        }

        private static void WriteChunk(Stream output, string type, byte[] data, int length)
        {
            var head = new byte[8];
            WriteBE(head, 0, length);
            for (int i = 0; i < 4; i++)
                head[4 + i] = (byte)type[i];
            output.Write(head, 0, 8);
            output.Write(data, 0, length);
            uint crc = Crc(0xFFFFFFFFu, head, 4, 4);
            crc = Crc(crc, data, 0, length) ^ 0xFFFFFFFFu;
            var tail = new byte[4];
            WriteBE(tail, 0, (int)crc);
            output.Write(tail, 0, 4);
        }

        private static uint Crc(uint crc, byte[] data, int offset, int length)
        {
            for (int i = offset; i < offset + length; i++)
                crc = CrcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        private static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                table[n] = c;
            }
            return table;
        }

        private static void WriteBE(byte[] b, int at, int v)
        {
            b[at] = (byte)(v >> 24);
            b[at + 1] = (byte)(v >> 16);
            b[at + 2] = (byte)(v >> 8);
            b[at + 3] = (byte)v;
        }

        /// <summary>Collects the compressed data into IDAT chunks of a fixed size, written as each fills (and the rest on dispose).</summary>
        private sealed class IdatStream : Stream
        {
            private readonly Stream _output;
            private readonly byte[] _buffer = new byte[ChunkBytes];
            private int _used;

            internal IdatStream(Stream output) => _output = output;

            public override void Write(byte[] buffer, int offset, int count)
            {
                while (count > 0)
                {
                    int n = Math.Min(count, _buffer.Length - _used);
                    Buffer.BlockCopy(buffer, offset, _buffer, _used, n);
                    _used += n;
                    offset += n;
                    count -= n;
                    if (_used == _buffer.Length)
                        Emit();
                }
            }

            public override void WriteByte(byte value) => Write(new[] { value }, 0, 1);

            private void Emit()
            {
                if (_used == 0)
                    return;
                WriteChunk(_output, "IDAT", _buffer, _used);
                _used = 0;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    Emit();
                base.Dispose(disposing);
            }

            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
        }
    }
}
