using System;

namespace Minimap
{
    /// <summary>
    /// Leaves small structures (pebbles, rubble, short posts) off the map: they only read as speckle at map scale.
    /// </summary>
    internal static class CoverFilter
    {
        /// <summary>A structure smaller than this many square metres (or 3 pixels, if larger) may be dropped.</summary>
        internal const float MinAreaMetres2 = 2f;

        /// <summary>A structure with any pixel at least this tall always stays.</summary>
        internal const float KeepTopMetres = 2f;

        // Scratch buffers, one set per thread (compose runs on a worker), kept between calls so a pass allocates nothing
        // once they have grown to the raster's size.
        [ThreadStatic] private static bool[] _seen;
        [ThreadStatic] private static int[] _stack;
        [ThreadStatic] private static int[] _members;

        /// <summary>
        /// Sets to <see cref="CoverKind.None"/> (top 0) every group of 4-connected <see cref="CoverKind.Structure"/>
        /// pixels whose area is under max(2 m², 3 pixels) and whose tallest top is under 2 m. Other kinds are untouched.
        /// Returns the number of pixels dropped.
        /// </summary>
        internal static int DropSmallStructures(byte[] cover, byte[] coverTop, int width, int rows, float metresPerPixel)
        {
            int n = width * rows;
            if (n == 0)
                return 0;
            float pixelArea = metresPerPixel * metresPerPixel;
            float minArea = Math.Max(MinAreaMetres2, 3f * pixelArea);
            if (_seen == null || _seen.Length < n)
            {
                _seen = new bool[n];
                _stack = new int[Math.Max(64, n / 16)];
                _members = new int[Math.Max(64, n / 16)];
            }
            else
                Array.Clear(_seen, 0, n);
            bool[] seen = _seen;
            int dropped = 0;
            for (int start = 0; start < n; start++)
            {
                if (seen[start] || cover[start] != (byte)CoverKind.Structure)
                    continue;
                int sp = 0, count = 0;
                byte tallest = 0;
                Push(ref _stack, ref sp, start);
                seen[start] = true;
                while (sp > 0)
                {
                    int i = _stack[--sp];
                    Push(ref _members, ref count, i);
                    if (coverTop[i] > tallest)
                        tallest = coverTop[i];
                    int x = i % width;
                    if (x > 0) Visit(i - 1, cover, seen, ref sp);
                    if (x < width - 1) Visit(i + 1, cover, seen, ref sp);
                    if (i >= width) Visit(i - width, cover, seen, ref sp);
                    if (i < n - width) Visit(i + width, cover, seen, ref sp);
                }
                if (count * pixelArea < minArea && CoverRules.DecodeTop(tallest) < KeepTopMetres)
                {
                    for (int k = 0; k < count; k++)
                    {
                        cover[_members[k]] = (byte)CoverKind.None;
                        coverTop[_members[k]] = 0;
                    }
                    dropped += count;
                }
            }
            return dropped;
        }

        private static void Visit(int j, byte[] cover, bool[] seen, ref int sp)
        {
            if (seen[j] || cover[j] != (byte)CoverKind.Structure)
                return;
            seen[j] = true;
            Push(ref _stack, ref sp, j);
        }

        private static void Push(ref int[] buffer, ref int count, int value)
        {
            if (count == buffer.Length)
                Array.Resize(ref buffer, buffer.Length * 2);
            buffer[count++] = value;
        }
    }
}
