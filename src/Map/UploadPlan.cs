using System;
using System.Collections.Generic;

namespace Minimap
{
    /// <summary>A rectangle of one mip level to copy to the GPU (pixels; level 0 is the full map, y up as stored).</summary>
    internal struct UploadBand
    {
        internal int Level, X, Y, Width, Height;
        internal long Bytes => (long)Width * Height * 4;
    }

    /// <summary>A piece of a band (at most one atlas wide) and where it sits in the frame's staging atlas.</summary>
    internal struct UploadPiece
    {
        internal UploadBand Band;
        internal int AtlasX, AtlasY;
    }

    /// <summary>
    /// Splits a map upload into bands of 32 rows (of the full map) per level, so it can go a few MB per frame.
    /// With changed blocks (the 32 x 32 blocks <see cref="MipChain.MarkDirty"/> marks), only the bands, and the
    /// columns within them, that <see cref="MipChain.Update"/> rewrites are listed.
    /// </summary>
    internal static class UploadPlan
    {
        private const int Shift = 5, Block = 1 << Shift;
        private const int Bridge = 8;

        /// <summary>Levels in a full chain down to 1 x 1 (as <see cref="MipChain.Build"/> makes, plus the map itself).</summary>
        internal static int Levels(int width, int height)
        {
            int n = 1;
            while (width > 1 || height > 1)
            {
                width = Math.Max(1, width >> 1);
                height = Math.Max(1, height >> 1);
                n++;
            }
            return n;
        }

        internal static int LevelSize(int size, int level)
        {
            for (int k = 0; k < level; k++)
                size = Math.Max(1, size >> 1);
            return size;
        }

        /// <param name="dirty">Changed blocks (row-major, <see cref="MipChain.BlocksAcross"/> wide), or null for all.</param>
        internal static List<UploadBand> Bands(int width, int height, bool[] dirty)
        {
            var bands = new List<UploadBand>();
            int across = MipChain.BlocksAcross(width), down = MipChain.BlocksAcross(height), levels = Levels(width, height);
            var seen = new HashSet<long>();
            for (int by = 0; by < down; by++)
            {
                int first = -1, last = -1;
                for (int bx = 0; bx < across; bx++)
                    if (dirty == null || dirty[by * across + bx])
                    {
                        if (first < 0) first = bx;
                        last = bx;
                    }
                if (first < 0)
                    continue;
                if (dirty != null)
                    AddRuns(bands, width, height, dirty, across, by, first, last, Math.Min(levels, Shift + 1));
                for (int level = dirty == null ? 0 : Math.Min(levels, Shift + 1); level < levels; level++)
                {
                    int lw = LevelSize(width, level), lh = LevelSize(height, level);
                    int ys = (by << Shift) >> level, ye = Math.Min(lh - 1, ((by << Shift) + Block - 1) >> level);
                    int xs = (first << Shift) >> level, xe = Math.Min(lw - 1, ((last << Shift) + Block - 1) >> level);
                    if (ys > ye || xs > xe)
                        continue;
                    // Deep levels: several block rows land on the same rows; list each rectangle once, widened if needed.
                    long key = ((long)level << 40) | ((long)ys << 20) | (uint)ye;
                    if (!seen.Add(key))
                    {
                        for (int i = bands.Count - 1; i >= 0; i--)
                        {
                            UploadBand b = bands[i];
                            if (b.Level == level && b.Y == ys && b.Height == ye - ys + 1)
                            {
                                int x0 = Math.Min(b.X, xs), x1 = Math.Max(b.X + b.Width - 1, xe);
                                b.X = x0;
                                b.Width = x1 - x0 + 1;
                                bands[i] = b;
                                break;
                            }
                        }
                        continue;
                    }
                    bands.Add(new UploadBand { Level = level, X = xs, Y = ys, Width = xe - xs + 1, Height = ye - ys + 1 });
                }
            }
            return bands;
        }

        /// <summary>
        /// One block row's changed blocks as separate runs (up to <see cref="Bridge"/> unchanged blocks between are included: each run is one more copy per level, and thousands of small copies cost far more than the bytes), for the levels
        /// where a block still has rows of its own: a shoreline touches a few blocks far apart, not all between them.
        /// </summary>
        private static void AddRuns(List<UploadBand> bands, int width, int height, bool[] dirty, int across, int by, int first, int last, int levels)
        {
            int start = first;
            while (start <= last)
            {
                int end = start;
                for (int next = end + 1; next <= last && next - end <= Bridge + 1; next++)
                    if (dirty[by * across + next])
                        end = next;
                for (int level = 0; level < levels; level++)
                {
                    int lw = LevelSize(width, level), lh = LevelSize(height, level);
                    int ys = (by << Shift) >> level, ye = Math.Min(lh - 1, ((by << Shift) + Block - 1) >> level);
                    int xs = (start << Shift) >> level, xe = Math.Min(lw - 1, ((end << Shift) + Block - 1) >> level);
                    if (ys <= ye && xs <= xe)
                        bands.Add(new UploadBand { Level = level, X = xs, Y = ys, Width = xe - xs + 1, Height = ye - ys + 1 });
                }
                start = end + 1;
                while (start <= last && !dirty[by * across + start])
                    start++;
            }
        }

        internal static long Bytes(IEnumerable<UploadBand> bands)
        {
            long total = 0;
            foreach (UploadBand b in bands)
                total += b.Bytes;
            return total;
        }

        /// <summary>The atlas height used for this many rows: one of three sizes, so staging textures are few and reused.</summary>
        internal static int AtlasRows(int rows) => rows <= 64 ? 64 : rows <= 256 ? 256 : 1024;

        /// <summary>
        /// The next bands for one frame, packed into a staging atlas <paramref name="atlasWidth"/> wide: bands wider than
        /// that are cut into pieces, laid out left to right in shelves, a band at a time while the shelves stay within
        /// <paramref name="maxRows"/> (the first band always goes). <paramref name="rows"/> is the height used.
        /// </summary>
        internal static List<UploadPiece> TakePacked(Queue<UploadBand> queue, int atlasWidth, int maxRows, out int rows)
        {
            var placed = new List<UploadPiece>();
            int shelfY = 0, shelfH = 0, x = 0;
            rows = 0;
            var pending = new List<UploadPiece>();
            while (queue.Count > 0)
            {
                UploadBand band = queue.Peek();
                // Try the whole band on a copy of the shelf state.
                int sy = shelfY, sh = shelfH, sx = x;
                pending.Clear();
                for (int from = 0; from < band.Width; from += atlasWidth)
                {
                    int w = Math.Min(atlasWidth, band.Width - from);
                    if (sx + w > atlasWidth)
                    {
                        sy += sh;
                        sh = 0;
                        sx = 0;
                    }
                    var piece = band;
                    piece.X = band.X + from;
                    piece.Width = w;
                    pending.Add(new UploadPiece { Band = piece, AtlasX = sx, AtlasY = sy });
                    sx += w;
                    sh = Math.Max(sh, band.Height);
                }
                if (sy + sh > maxRows && placed.Count > 0)
                    break;
                queue.Dequeue();
                placed.AddRange(pending);
                shelfY = sy;
                shelfH = sh;
                x = sx;
                rows = shelfY + shelfH;
            }
            return placed;
        }

        /// <summary>The next bands for one frame: up to <paramref name="budgetBytes"/>, and always at least one.</summary>
        internal static List<UploadBand> Take(Queue<UploadBand> queue, long budgetBytes)
        {
            var batch = new List<UploadBand>();
            long used = 0;
            while (queue.Count > 0 && (batch.Count == 0 || used + queue.Peek().Bytes <= budgetBytes))
            {
                UploadBand b = queue.Dequeue();
                used += b.Bytes;
                batch.Add(b);
            }
            return batch;
        }
    }
}
