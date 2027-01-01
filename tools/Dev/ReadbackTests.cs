using UnityEngine;

namespace Minimap.Dev
{
    internal static partial class Tests
    {
        private static void ReadbackTests()
        {
            Check(Readbacks.BytesFor(4f) == 2 << 20 && Readbacks.BytesFor(16f) == 4 << 20 && Readbacks.BytesFor(100f) == 6 << 20, "a render comes back 2 to 6 MB a frame, more in longer frames");
            Check(Readbacks.RowsFor(2 << 20, 1024, 5000) == 512 && Readbacks.RowsFor(2 << 20, 1024, 100) == 100 && Readbacks.RowsFor(1000, 4096, 9) == 1, "in whole rows, never none");

            // What the graphics card gives for a part of a picture is looked at once, in a small one.
            const int w = 4, h = 16, row = 3, rows = 5;
            BigArray<Color32> whole = new Color32[w * h], part = new Color32[w * rows];
            for (int i = 0; i < whole.Length; i++) whole[i] = new Color32((byte)(i / w * 15), (byte)(255 - i / w * 15), 0, 255);
            void Part(int from) { for (int i = 0; i < part.Length; i++) part[i] = whole[from * w + i]; }
            Part(row);
            Check(Readbacks.Compare(whole, part, w, h, row, rows) == Readbacks.Rows.AsAsked, "the rows asked for");
            Part(h - row - rows);
            Check(Readbacks.Compare(whole, part, w, h, row, rows) == Readbacks.Rows.FromTop, "or the same many from the other end");
            Part(row + 1);
            Check(Readbacks.Compare(whole, part, w, h, row, rows) == Readbacks.Rows.OnlyAll, "anything else: pictures are read whole");

            Check(SceneRender.ScanBudgetMs(2f, false) == 0.5f && SceneRender.ScanBudgetMs(8f, false) == 2f && SceneRender.ScanBudgetMs(25f, true) == 25f, "the roof search takes half a millisecond a frame in play");
        }
    }
}
