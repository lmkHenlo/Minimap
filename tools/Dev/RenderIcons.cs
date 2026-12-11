using System;
using System.IO;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    internal static partial class Tests
    {
        /// <summary>
        /// Dev aid: writes every <see cref="Icon"/> as the mod draws it (64 px, 4x4 supersampled, white and black,
        /// before tinting), side by side as raw RGBA, so the set can be checked against the icon sheet.
        /// </summary>
        internal static int RenderIcons(string outPath)
        {
            const int size = 64;
            Icon[] icons = (Icon[])Enum.GetValues(typeof(Icon));
            int width = size * icons.Length;
            var bytes = new byte[width * size * 4];
            for (int k = 0; k < icons.Length; k++)
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++)
                {
                    float ux = (x + (sx + 0.5f) / 4f) / size * 2.4f - 1.2f, uy = (y + (sy + 0.5f) / 4f) / size * 2.4f - 1.2f;
                    Color32 c = Sprites.IconPixel(icons[k], ux, uy);
                    r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                }
                int i = (y * width + k * size + x) * 4;
                if (a > 0) { bytes[i] = (byte)(r / a); bytes[i + 1] = (byte)(g / a); bytes[i + 2] = (byte)(b / a); }
                bytes[i + 3] = (byte)(a / 16);
            }
            File.WriteAllBytes(outPath, bytes);
            Console.WriteLine($"{icons.Length} icons, {width}x{size} RGBA: {string.Join(", ", icons)}");
            return 0;
        }
    }
}
