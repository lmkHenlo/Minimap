using System.IO;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Saved files as byte arrays, for the tests: the mod itself only reads and writes them as streams.</summary>
    internal static class Bytes
    {
        internal static byte[] Samples(BigArray<byte> layer, BigArray<float> height, BigArray<byte> cover, BigArray<byte> coverTop, int width, int rows, float waterHeight, int poolsKey)
        {
            using var file = new MemoryStream();
            SampleFile.Write(file, layer, height, cover, coverTop, width, rows, waterHeight, poolsKey);
            return file.ToArray();
        }

        internal static bool ReadSamples(byte[] file, int width, int rows, out BigArray<byte> layer, out BigArray<float> height,
                                         out BigArray<byte> cover, out BigArray<byte> coverTop, out float waterHeight, out int poolsKey) =>
            SampleFile.TryRead(new MemoryStream(file), width, rows, out layer, out height, out cover, out coverTop, out waterHeight, out poolsKey);

        internal static bool ReadPng(byte[] file, out BigArray<Color32> pixels, out int width, out int height) =>
            PngDecoder.TryDecode(new MemoryStream(file), out pixels, out width, out height);

        internal static bool ReadPng(byte[] file, int width, int height, out BigArray<Color32> pixels, out string error) =>
            PngDecoder.TryDecode(new MemoryStream(file), width, height, out pixels, out error);
    }
}
