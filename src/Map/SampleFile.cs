using System;
using System.IO;
using System.IO.Compression;

namespace Minimap
{
    /// <summary>
    /// A hole's terrain samples saved next to its map (same name, .samples), so a later visit can recolour the saved
    /// map when water or lava rises. Only written for holes whose level moves. Ground types are kept exactly; heights
    /// to 2 cm steps (at most 1 cm off), stored as differences along each row and deflated. The per-pixel cover kinds and tops, when the map has cover, follow raw in the same deflated stream.
    /// </summary>
    internal static class SampleFile
    {
        private const int Magic = 0x32534D48; // "HMS2" ("HMS1" files from 0.1.x are stale and not used)
        private const int HasCoverFlag = 1;
        private const float Step = 0.02f;

        internal static string PathFor(string mapPath) => Path.ChangeExtension(mapPath, ".samples");

        /// <param name="cover">Per-pixel cover kind, or null for a map without cover (then <paramref name="coverTop"/> is null too).</param>
        /// <param name="coverTop">Per-pixel cover top height code.</param>
        /// <param name="waterHeight">The main water level the saved picture shows.</param>
        /// <param name="poolsKey">Which pool levels the saved picture shows (<see cref="HoleContext.PoolsKey"/>).</param>
        internal static void Write(Stream output, BigArray<byte> layer, BigArray<float> height, BigArray<byte> cover, BigArray<byte> coverTop, int width, int rows, float waterHeight, int poolsKey)
        {
            int n = width * rows;
            bool hasCover = cover != null && coverTop != null;
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < n; i++)
                if (layer[i] != MapRaster.NoTerrain)
                {
                    if (height[i] < min) min = height[i];
                    if (height[i] > max) max = height[i];
                }
            if (min > max) { min = 0f; max = 0f; }
            float step = Math.Max(Step, (max - min) / 65535f);

            var header = new BinaryWriter(output);
            header.Write(Magic);
            header.Write(width);
            header.Write(rows);
            header.Write(min);
            header.Write(step);
            header.Write(waterHeight);
            header.Write(poolsKey);
            header.Write(hasCover ? HasCoverFlag : 0);
            header.Flush();

            // A row at a time, so that nothing as big as the map is made on the way.
            var line = new byte[width * 2];
            using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, true))
            {
                WriteRows(deflate, layer, width, rows, line);
                for (int y = 0; y < rows; y++)
                {
                    int prev = 0;
                    for (int x = 0; x < width; x++)
                    {
                        int i = y * width + x;
                        int q = layer[i] == MapRaster.NoTerrain ? prev : (int)Math.Round((height[i] - min) / step);
                        ushort d = (ushort)(q - prev);
                        line[x * 2] = (byte)d;
                        line[x * 2 + 1] = (byte)(d >> 8);
                        prev = q;
                    }
                    deflate.Write(line, 0, width * 2);
                }
                if (hasCover)
                {
                    WriteRows(deflate, cover, width, rows, line);
                    WriteRows(deflate, coverTop, width, rows, line);
                }
            }
        }

        private static void WriteRows(Stream output, BigArray<byte> from, int width, int rows, byte[] line)
        {
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < width; x++)
                    line[x] = from[y * width + x];
                output.Write(line, 0, width);
            }
        }

        private static BigArray<byte> ReadRows(Stream input, int width, int rows, byte[] line)
        {
            var into = BigArray<byte>.Unset(width * rows);
            for (int y = 0; y < rows; y++)
            {
                ReadLine(input, line, width);
                for (int x = 0; x < width; x++)
                    into[y * width + x] = line[x];
            }
            return into;
        }

        private static void ReadLine(Stream input, byte[] line, int count)
        {
            int got = 0;
            while (got < count)
            {
                int r = input.Read(line, got, count - got);
                if (r <= 0)
                    throw new EndOfStreamException();
                got += r;
            }
        }

        internal static bool TryRead(Stream input, int width, int rows, out BigArray<byte> layer, out BigArray<float> height,
                                     out BigArray<byte> cover, out BigArray<byte> coverTop, out float waterHeight, out int poolsKey)
        {
            layer = null;
            height = null;
            cover = null;
            coverTop = null;
            waterHeight = 0f;
            poolsKey = 0;
            try
            {
                var header = new BinaryReader(input);
                if (header.ReadInt32() != Magic || header.ReadInt32() != width || header.ReadInt32() != rows)
                    return false;
                float min = header.ReadSingle(), step = header.ReadSingle();
                float water = header.ReadSingle();
                int pools = header.ReadInt32();
                bool hasCover = (header.ReadInt32() & HasCoverFlag) != 0;

                var line = new byte[width * 2];
                using (var inflate = new DeflateStream(input, CompressionMode.Decompress, true))
                {
                    BigArray<byte> l = ReadRows(inflate, width, rows, line);
                    var h = BigArray<float>.Unset(width * rows);
                    for (int y = 0; y < rows; y++)
                    {
                        ReadLine(inflate, line, width * 2);
                        int prev = 0;
                        for (int x = 0; x < width; x++)
                        {
                            int q = (ushort)(prev + (line[x * 2] | (line[x * 2 + 1] << 8)));
                            h[y * width + x] = min + q * step;
                            prev = q;
                        }
                    }
                    if (hasCover)
                    {
                        BigArray<byte> c = ReadRows(inflate, width, rows, line);
                        coverTop = ReadRows(inflate, width, rows, line);
                        cover = c;
                    }
                    layer = l;
                    height = h;
                }
                waterHeight = water;
                poolsKey = pools;
                return true;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException)
            {
                cover = null;
                return false;
            }
        }

        /// <summary>
        /// Encodes and writes on a worker; the arrays must not change until it is done (samples never do once sampled,
        /// nor the cover arrays once their pass has finished, so call it only after the cover job, never during it).
        /// </summary>
        internal static void SaveInBackground(string path, BigArray<byte> layer, BigArray<float> height, BigArray<byte> cover, BigArray<byte> coverTop, int width, int rows, float waterHeight, int poolsKey)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    MapCache.WriteAtomic(path, s => Write(s, layer, height, cover, coverTop, width, rows, waterHeight, poolsKey));
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Could not save the map's samples {Path.GetFileName(path)}: {e.Message}");
                }
            });
        }
    }
}
