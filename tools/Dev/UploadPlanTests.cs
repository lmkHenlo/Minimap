using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>
    /// The map goes to the GPU in bands of 32 rows a few MB per frame (log Dec 11: a 25-36 MB upload cost one
    /// 8-14 ms frame): every pixel that changed must be copied at every mip level, and each frame stays in budget.
    /// </summary>
    internal static partial class Tests
    {
        private static void UploadPlanTests()
        {
            const int w = 300, h = 170; // odd sizes on purpose
            int levels = UploadPlan.Levels(w, h);
            Check(levels == 9, $"a 300 x 170 map has 9 levels down to 1 x 1 ({levels})");

            // A whole map: every pixel of every level once.
            List<UploadBand> all = UploadPlan.Bands(w, h, null);
            bool once = true;
            for (int level = 0; level < levels; level++)
            {
                int lw = UploadPlan.LevelSize(w, level), lh = UploadPlan.LevelSize(h, level);
                var hits = new int[lw * lh];
                foreach (UploadBand b in all)
                    if (b.Level == level)
                        for (int y = b.Y; y < b.Y + b.Height; y++)
                        for (int x = b.X; x < b.X + b.Width; x++)
                            hits[y * lw + x]++;
                foreach (int n in hits)
                    once &= n == 1;
            }
            Check(once, "a whole map is copied exactly once, every level");

            // Changed blocks: whatever MipChain.Update rewrites is copied, at every level.
            BigArray<Color32> pic = new Color32[w * h];
            BigArray<Color32>[] mips = MipChain.Build(pic, w, h);
            var dirty = new bool[MipChain.BlocksAcross(w) * MipChain.BlocksAcross(h)];
            MipChain.MarkDirty(dirty, w, 70, 40, 90, 44);
            MipChain.MarkDirty(dirty, w, 250, 130, 299, 169);
            for (int y = 40; y <= 44; y++) for (int x = 70; x <= 90; x++) pic[y * w + x] = new Color32(9, 9, 9, 255);
            for (int y = 130; y < 170; y++) for (int x = 250; x < 300; x++) pic[y * w + x] = new Color32(7, 7, 7, 255);
            BigArray<Color32>[] before = new BigArray<Color32>[mips.Length];
            for (int k = 0; k < mips.Length; k++) before[k] = mips[k].Copy();
            MipChain.Update(mips, pic, w, h, dirty);
            List<UploadBand> some = UploadPlan.Bands(w, h, dirty);
            bool covered = true;
            for (int level = 0; level < levels; level++)
            {
                int lw = UploadPlan.LevelSize(w, level), lh = UploadPlan.LevelSize(h, level);
                var copied = new bool[lw * lh];
                foreach (UploadBand b in some)
                    if (b.Level == level)
                        for (int y = b.Y; y < b.Y + b.Height; y++)
                        for (int x = b.X; x < b.X + b.Width; x++)
                            copied[y * lw + x] = true;
                BigArray<Color32> now = level == 0 ? pic : mips[level - 1];
                BigArray<Color32> old = level == 0 ? new Color32[w * h] : before[level - 1];
                for (int i = 0; i < now.Length; i++)
                    if (!now[i].Equals(old[i]) && !copied[i])
                        covered = false;
            }
            Check(covered, "every pixel that changed, at every level, is in a band");
            long allBytes = UploadPlan.Bytes(all), someBytes = UploadPlan.Bytes(some);
            Check(someBytes * 3 < allBytes, $"and only the changed bands go ({someBytes} of {allBytes} bytes)");

            // Each frame's bands go into one staging atlas 1024 wide: pieces inside it, not overlapping, covering the
            // bands exactly, within the row limit; so only a few fixed staging sizes are ever needed.
            var packQueue = new Queue<UploadBand>(UploadPlan.Bands(2788, 3255, null));
            var shrunk = new Queue<UploadBand>(some);
            bool packedOk = true;
            int packFrames = 0;
            foreach (Queue<UploadBand> q in new[] { packQueue, shrunk })
                while (q.Count > 0)
                {
                    int before2 = q.Count;
                    var placed = UploadPlan.TakePacked(q, 1024, 1024, out int rows);
                    packFrames++;
                    packedOk &= placed.Count > 0 && rows <= 1024 && q.Count < before2;
                    var cells = new HashSet<long>();
                    foreach (UploadPiece p in placed)
                    {
                        packedOk &= p.AtlasX >= 0 && p.AtlasX + p.Band.Width <= 1024 && p.AtlasY >= 0 && p.AtlasY + p.Band.Height <= rows;
                        for (int y = 0; y < p.Band.Height; y++)
                        for (int x = 0; x < p.Band.Width; x++)
                            packedOk &= cells.Add((long)(p.AtlasY + y) * 4096 + p.AtlasX + x);
                    }
                }
            Check(packedOk, $"bands pack into a 1024-wide atlas without overlap, within 1024 rows ({packFrames} frames)");
            // Pieces of one band cover it exactly.
            var one = new Queue<UploadBand>(new[] { new UploadBand { Level = 0, X = 10, Y = 64, Width = 2500, Height = 32 } });
            var pieces = UploadPlan.TakePacked(one, 1024, 1024, out int oneRows);
            int area = 0;
            bool inside = true;
            foreach (UploadPiece p in pieces)
            {
                area += p.Band.Width * p.Band.Height;
                inside &= p.Band.X >= 10 && p.Band.X + p.Band.Width <= 2510 && p.Band.Y == 64 && p.Band.Height == 32;
            }
            Check(pieces.Count == 3 && area == 2500 * 32 && inside && oneRows == 96, $"a 2500 px band splits into 3 pieces ({pieces.Count}, {oneRows} rows)");
            Check(UploadPlan.AtlasRows(1) == 64 && UploadPlan.AtlasRows(64) == 64 && UploadPlan.AtlasRows(65) == 256 && UploadPlan.AtlasRows(300) == 1024,
                  "atlas heights come in three sizes");

            // The shown map is written over when the new one is the same size (no second 40 MB texture), changed
            // blocks or not; a lost texture, or another size or level count, gets a new one.
            Check(MapUploader.ReuseShown(true, 300, 170, 9, 300, 170), "same size and levels: write into the shown map");
            Check(!MapUploader.ReuseShown(false, 300, 170, 9, 300, 170), "a lost texture is not reused");
            Check(!MapUploader.ReuseShown(true, 300, 171, 9, 300, 170) && !MapUploader.ReuseShown(true, 300, 170, 8, 300, 170),
                  "another size or level count gets a new texture");

            // Per-frame batches stay within budget (one band may stand alone if it is bigger).
            var queue = new Queue<UploadBand>(UploadPlan.Bands(2788, 3255, null));
            long total = 0;
            int frames = 0;
            bool inBudget = true;
            while (queue.Count > 0)
            {
                List<UploadBand> batch = UploadPlan.Take(queue, 4 << 20);
                long bytes = UploadPlan.Bytes(batch);
                inBudget &= batch.Count > 0 && (bytes <= 4 << 20 || batch.Count == 1);
                total += bytes;
                frames++;
            }
            Check(inBudget && frames >= 12 && frames <= 20, $"a 2788 x 3255 map goes up in about 4 MB a frame ({frames} frames, {total >> 20} MB)");
        }
    }
}
