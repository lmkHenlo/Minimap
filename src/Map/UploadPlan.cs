using System;
using System.Collections.Generic;

namespace HenlosMinimap
{
    /// <summary>A rectangle of one mip level to copy to the GPU (pixels; level 0 is the full map, y up as stored).</summary>
    internal struct UploadBand
    {
        internal int Level, X, Y, Width, Height;
        internal long Bytes => (long)Width * Height * 4;
    }

    /// <summary>
    /// Splits a map upload into bands of 32 rows (of the full map) per level, so it can go a few MB per frame.
    /// With changed blocks (the 32 x 32 blocks <see cref="MipChain.MarkDirty"/> marks), only the bands, and the
    /// columns within them, that <see cref="MipChain.Update"/> rewrites are listed.
    /// </summary>
    internal static class UploadPlan
    {
        private const int Shift = 5, Block = 1 << Shift;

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
                for (int level = 0; level < levels; level++)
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

        internal static long Bytes(IEnumerable<UploadBand> bands)
        {
            long total = 0;
            foreach (UploadBand b in bands)
                total += b.Bytes;
            return total;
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
