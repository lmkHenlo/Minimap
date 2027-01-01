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

        /// <summary>
        /// Sets to <see cref="CoverKind.None"/> (top 0) every group of 4-connected <see cref="CoverKind.Structure"/>
        /// pixels whose area is under max(2 m², 3 pixels) and whose tallest top is under 2 m. Other kinds are untouched.
        /// A group touching the raster's outer edge always stays: it may go on past the edge, so its size isn't known
        /// (this keeps a tile built with a border the same as that area of one big map).
        /// Returns the number of pixels dropped.
        /// </summary>
        internal static int DropSmallStructures(BigArray<byte> cover, BigArray<byte> coverTop, int width, int rows, float metresPerPixel)
        {
            int n = width * rows;
            if (n == 0)
                return 0;
            float pixelArea = metresPerPixel * metresPerPixel;
            float minArea = Math.Max(MinAreaMetres2, 3f * pixelArea);
            // Scratch memory is made per call (this runs once per cover change) so nothing stays held by a worker thread.
            using var seen = new BigArray<bool>(n);
            int[] stack = new int[64];
            int[] members = new int[64];
            int dropped = 0;
            for (int start = 0; start < n; start++)
            {
                if (seen[start] || cover[start] != (byte)CoverKind.Structure)
                    continue;
                int sp = 0, count = 0, total = 0;
                byte tallest = 0;
                bool atEdge = false, big = false;
                Push(ref stack, ref sp, start);
                seen[start] = true;
                while (sp > 0)
                {
                    int i = stack[--sp];
                    total++;
                    if (coverTop[i] > tallest)
                        tallest = coverTop[i];
                    int x = i % width;
                    if (x == 0 || x == width - 1 || i < width || i >= n - width)
                        atEdge = true;
                    // Once the group is known to stay, stop listing its pixels (it only needs marking as seen).
                    big = big || atEdge || total * pixelArea >= minArea || CoverRules.DecodeTop(tallest) >= KeepTopMetres;
                    if (!big)
                        Push(ref members, ref count, i);
                    if (x > 0) Visit(i - 1, cover, seen, ref stack, ref sp);
                    if (x < width - 1) Visit(i + 1, cover, seen, ref stack, ref sp);
                    if (i >= width) Visit(i - width, cover, seen, ref stack, ref sp);
                    if (i < n - width) Visit(i + width, cover, seen, ref stack, ref sp);
                }
                if (!big)
                {
                    for (int k = 0; k < count; k++)
                    {
                        cover[members[k]] = (byte)CoverKind.None;
                        coverTop[members[k]] = 0;
                    }
                    dropped += count;
                }
            }
            return dropped;
        }

        private static void Visit(int j, BigArray<byte> cover, BigArray<bool> seen, ref int[] stack, ref int sp)
        {
            if (seen[j] || cover[j] != (byte)CoverKind.Structure)
                return;
            seen[j] = true;
            Push(ref stack, ref sp, j);
        }

        private static void Push(ref int[] buffer, ref int count, int value)
        {
            if (count == buffer.Length)
                Array.Resize(ref buffer, buffer.Length * 2);
            buffer[count++] = value;
        }
    }
}
