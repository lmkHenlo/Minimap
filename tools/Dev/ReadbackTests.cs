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

            // The roof search gets the same share of a frame at any frame rate, so fewer, longer frames don't make it take longer.
            float At(float fps, float setting = 2f) => SceneRender.ScanBudgetMs(setting, 1000f / fps, false);
            Check(Near(At(240f), 0.5f), "the roof search takes half a millisecond a frame at 240 fps");
            Check(Near(At(120f), 1f) && Near(At(60f), 2f), "1 ms at 120 fps and 2 at 60: as much in a second as at 240");
            Check(Near(At(30f), 2f) && Near(At(1f), 2f), "never more than the setting, however long a frame was");
            Check(Near(At(500f), 0.5f) && Near(SceneRender.ScanBudgetMs(2f, 0f, false), 0.5f), "nor less than a quarter of it");
            Check(Near(At(240f, 8f), 2f) && Near(At(60f, 8f), 2f) && Near(At(20f, 8f), 6f), "a higher setting raises both ends");
            Check(Near(At(60f, 0.5f), 0.5f) && Near(At(240f, 0.5f), 0.5f), "the lowest setting is half a millisecond at any frame rate");
            Check(SceneRender.ScanBudgetMs(25f, 1000f / 60f, true) == 25f, "and all of it while every hole is being saved");
        }
    }
}
