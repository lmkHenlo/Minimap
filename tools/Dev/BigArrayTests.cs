using System;

namespace Minimap.Dev
{
    internal static partial class Tests
    {
        private static void BigArrayTests()
        {
            long before = BigArrays.Bytes;
            var a = new BigArray<float>(1000);
            Check(a.Length == 1000 && a[0] == 0f && a[999] == 0f, "big arrays: start at zero");
            a[7] = 2.5f;
            a[7] += 1f;
            BigArray<float> b = a.Copy();
            a[7] = 0f;
            Check(b[7] == 3.5f && b.ToArray()[7] == 3.5f, "big arrays: written in place, and copied");
            bool Out(Action use)
            {
                try { use(); }
                catch (IndexOutOfRangeException) { return true; }
                return false;
            }
            Check(Out(() => a[1000] = 1f) && Out(() => a[-1] = 1f), "big arrays: nothing outside can be touched");
            Check(BigArrays.Bytes == before + 8000, $"big arrays: counted ({BigArrays.Bytes - before})");
            a.Dispose();
            a.Dispose();
            b.Dispose();
            Check(a.Length == 0 && Out(() => a[0] = 1f) && BigArrays.Bytes == before, "big arrays: once freed they are empty, not freed memory");

            long collected = GC.CollectionCount(0), made = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 50; k++)
                using (var big = new BigArray<int>(4_000_000)) big[k] = k;
            Check(GC.GetAllocatedBytesForCurrentThread() - made < 20_000 && GC.CollectionCount(0) == collected, "big arrays: 800 MB of them make no work for the collector");

            BigArrays.StartCounting();
            long least = BigArrays.Most;
            new BigArray<int>(1000).Dispose();
            Check(BigArrays.Most == least + 4000, "big arrays: the most there were at once is known");
            PictureArrays.Clear();
            var kept = new BigArray<UnityEngine.Color32>[10];
            for (int k = 0; k < kept.Length; k++) kept[k] = PictureArrays.Rent(PictureArrays.Smallest + k / 5);
            foreach (BigArray<UnityEngine.Color32> back in kept) PictureArrays.Return(back);
            Check(kept[0].Length == 0 && kept[1].Length == 0 && kept[2].Length != 0 && kept[9].Length != 0, "pictures: when enough are kept, one of another size makes room and is freed at once");
            PictureArrays.Trim();
            Check(Array.FindAll(kept, k => k.Length != 0).Length == 3, "pictures: few are kept between renders");
            PictureArrays.Clear();
            Check(Array.TrueForAll(kept, k => k.Length == 0) && BigArrays.Bytes <= least, "pictures: and none once the hole is left");

            using var list = new BigList<int>(16);
            for (int k = 0; k < 100; k++) list.Add(k);
            Check(list.Count == 100 && list[99] == 99 && Out(() => list[100] = 1), "big lists: grow");
            int sum = 0;
            for (int k = 0; k < 60; k++) sum += list.Take();
            for (int k = 100; k < 200; k++) list.Add(k);
            Check(sum == 1770 && list.Count == 140 && list[0] == 60 && list[139] == 199, "big lists: as a queue, the first first");
            while (list.Count > 0) sum = list.Take();
            Check(sum == 199 && Out(() => list.Take()), "big lists: until it is empty");
            for (int k = 0; k < 10; k++) list.Add(k);
            list.CutTo(4);
            Check(list.ToArray().Length == 4 && Out(() => list.CutTo(5)), "big lists: cut short");

            var c = new RoofColumns(UnityEngine.Vector2.zero, 1f, 5, 4);
            const int L = RoofColumns.Layers;
            c.SetWall(6 * L + 2, 7 * L + 5);
            c.SetWall(11 * L + 1, 6 * L + 3);
            Check(c.Walled(6 * L + 2, 7 * L + 5) && c.Walled(7 * L + 5, 6 * L + 2) && c.Walled(6 * L + 3, 11 * L + 1), "roofs: a wall stands between both, whichever comes first");
            Check(!c.Walled(6 * L + 5, 7 * L + 2) && !c.Walled(6 * L + 1, 11 * L + 3) && !c.Walled(6 * L + 2, 11 * L + 5), "roofs: and between no others");
            var one = new RoofColumns(UnityEngine.Vector2.zero, 1f, 1, 3);
            one.SetWall(0, L);
            Check(one.Walled(L, 0) && !one.Walled(L, 2 * L), "roofs: also on a grid one cell wide");
        }
    }
}
