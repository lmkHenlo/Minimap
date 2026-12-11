using System;
using System.IO;
using System.IO.Compression;

namespace HenlosMinimap
{
    /// <summary>
    /// A hole's terrain samples saved next to its map (same name, .samples), so a later visit can recolour the saved
    /// map when water or lava rises. Only written for holes whose level moves. Ground types are kept exactly; heights
    /// to 2 cm steps (at most 1 cm off), stored as differences along each row and deflated.
    /// </summary>
    internal static class SampleFile
    {
        private const int Magic = 0x31534D48; // "HMS1"
        private const int HeaderBytes = 7 * 4;
        private const float Step = 0.02f;

        internal static string PathFor(string mapPath) => Path.ChangeExtension(mapPath, ".samples");

        /// <param name="waterHeight">The main water level the saved picture shows.</param>
        /// <param name="poolsKey">Which pool levels the saved picture shows (<see cref="HoleContext.PoolsKey"/>).</param>
        internal static byte[] Encode(byte[] layer, float[] height, int width, int rows, float waterHeight, int poolsKey)
        {
            int n = width * rows;
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < n; i++)
                if (layer[i] != MapRaster.NoTerrain)
                {
                    if (height[i] < min) min = height[i];
                    if (height[i] > max) max = height[i];
                }
            if (min > max) { min = 0f; max = 0f; }
            float step = Math.Max(Step, (max - min) / 65535f);

            var payload = new byte[n * 3];
            Buffer.BlockCopy(layer, 0, payload, 0, n);
            int at = n;
            for (int y = 0; y < rows; y++)
            {
                int prev = 0;
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    int q = layer[i] == MapRaster.NoTerrain ? prev : (int)Math.Round((height[i] - min) / step);
                    ushort d = (ushort)(q - prev);
                    payload[at++] = (byte)d;
                    payload[at++] = (byte)(d >> 8);
                    prev = q;
                }
            }

            var output = new MemoryStream();
            var header = new BinaryWriter(output);
            header.Write(Magic);
            header.Write(width);
            header.Write(rows);
            header.Write(min);
            header.Write(step);
            header.Write(waterHeight);
            header.Write(poolsKey);
            header.Flush();
            using (var deflate = new DeflateStream(output, CompressionLevel.Fastest, true))
                deflate.Write(payload, 0, payload.Length);
            return output.ToArray();
        }

        internal static bool TryDecode(byte[] file, int width, int rows, out byte[] layer, out float[] height,
                                       out float waterHeight, out int poolsKey)
        {
            layer = null;
            height = null;
            waterHeight = 0f;
            poolsKey = 0;
            try
            {
                if (file == null || file.Length < HeaderBytes)
                    return false;
                var header = new BinaryReader(new MemoryStream(file, 0, HeaderBytes));
                if (header.ReadInt32() != Magic || header.ReadInt32() != width || header.ReadInt32() != rows)
                    return false;
                float min = header.ReadSingle(), step = header.ReadSingle();
                float water = header.ReadSingle();
                int pools = header.ReadInt32();

                int n = width * rows;
                var payload = new byte[n * 3];
                using (var inflate = new DeflateStream(new MemoryStream(file, HeaderBytes, file.Length - HeaderBytes), CompressionMode.Decompress))
                {
                    int got = 0;
                    while (got < payload.Length)
                    {
                        int r = inflate.Read(payload, got, payload.Length - got);
                        if (r <= 0)
                            return false;
                        got += r;
                    }
                }
                var l = new byte[n];
                var h = new float[n];
                Buffer.BlockCopy(payload, 0, l, 0, n);
                int at = n;
                for (int y = 0; y < rows; y++)
                {
                    int prev = 0;
                    for (int x = 0; x < width; x++)
                    {
                        int q = (ushort)(prev + (payload[at] | (payload[at + 1] << 8)));
                        at += 2;
                        h[y * width + x] = min + q * step;
                        prev = q;
                    }
                }
                layer = l;
                height = h;
                waterHeight = water;
                poolsKey = pools;
                return true;
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is EndOfStreamException || e is ArgumentException)
            {
                return false;
            }
        }

        /// <summary>Encodes and writes on a worker; the arrays must not change until it is done (samples never do).</summary>
        internal static void SaveInBackground(string path, byte[] layer, float[] height, int width, int rows, float waterHeight, int poolsKey)
        {
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    byte[] data = Encode(layer, height, width, rows, waterHeight, poolsKey);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllBytes(path, data);
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Could not save the map's samples {Path.GetFileName(path)}: {e.Message}");
                }
            });
        }
    }
}
