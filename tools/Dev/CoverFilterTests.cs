using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Dropping small structures (pebbles, rubble, short posts) from the cover.</summary>
    internal static partial class Tests
    {
        private static void CoverFilterTests()
        {
            // Pebbles go, a rock next to them stays.
            {
                var (cover, top) = FilterGrid(12, 12);
                FilterPut(cover, top, 12, 0, 0, 0, 0, 0.3f);
                FilterPut(cover, top, 12, 5, 0, 5, 0, 0.3f);
                FilterPut(cover, top, 12, 0, 5, 0, 5, 0.3f);
                FilterPut(cover, top, 12, 7, 7, 9, 9, 1f);
                int dropped = CoverFilter.DropSmallStructures(cover, top, 12, 12, 0.5f);
                Check(dropped == 3 && cover[0] == 0 && cover[5] == 0 && cover[5 * 12] == 0, $"pebbles go ({dropped})");
                Check(cover[8 * 12 + 8] == (byte)CoverKind.Structure && top[8 * 12 + 8] == CoverRules.EncodeTop(1f), "a 2.25 m2 rock stays beside them");
            }
            {
                var (cover, top) = FilterGrid(8, 8);
                FilterPut(cover, top, 8, 3, 3, 3, 3, 3f);
                Check(CoverFilter.DropSmallStructures(cover, top, 8, 8, 0.5f) == 0 && cover[3 * 8 + 3] == (byte)CoverKind.Structure, "a tall thin thing stays");
            }
            {
                var (cover, top) = FilterGrid(8, 8);
                FilterPut(cover, top, 8, 1, 1, 2, 2, 1f);
                Check(CoverFilter.DropSmallStructures(cover, top, 8, 8, 1f) == 0, "coarse map: 4 px stays");
                (cover, top) = FilterGrid(8, 8);
                FilterPut(cover, top, 8, 1, 1, 2, 1, 1f);
                Check(CoverFilter.DropSmallStructures(cover, top, 8, 8, 1f) == 2 && cover[9] == 0, "coarse map: 2 px goes");
            }
            {
                // Only structures are filtered; diagonal neighbours are separate groups.
                var (cover, top) = FilterGrid(6, 6);
                FilterPut(cover, top, 6, 0, 0, 0, 0, 0.3f, CoverKind.Raised);
                FilterPut(cover, top, 6, 2, 0, 2, 0, 0.3f, CoverKind.Foliage);
                FilterPut(cover, top, 6, 4, 0, 4, 0, 0.3f, CoverKind.Pole);
                FilterPut(cover, top, 6, 0, 2, 0, 2, 0.3f, CoverKind.Trunk);
                FilterPut(cover, top, 6, 3, 3, 3, 3, 0.3f);
                FilterPut(cover, top, 6, 4, 4, 4, 4, 3f);
                int dropped = CoverFilter.DropSmallStructures(cover, top, 6, 6, 0.5f);
                Check(dropped == 1 && cover[0] == (byte)CoverKind.Raised && cover[2] == (byte)CoverKind.Foliage
                    && cover[4] == (byte)CoverKind.Pole && cover[12] == (byte)CoverKind.Trunk, "only structures are filtered");
                Check(cover[4 * 6 + 4] == (byte)CoverKind.Structure && cover[3 * 6 + 3] == 0, "diagonal pixels are separate groups");
            }

            Check(!CoverSampler.IsPole(new Vector3(0.3f, 1.2f, 0.3f), 0.5f) && CoverSampler.IsPole(new Vector3(0.3f, 4f, 0.3f), 0.5f), "only posts 2 m or taller");

            // The raster runs the filter once per cover change, before the canopy sees it.
            {
                var r = FlatAt(16, 0.5f);
                Fill(r, 2, 2, 2, 2, CoverKind.Structure, 0.5f);
                Fill(r, 8, 8, 11, 11, CoverKind.Structure, 3f);
                var style = new MapStyle { WaterHeight = -1000f, WaterType = OutOfBoundsHazard.Water, Foliage = true, Structures = true };
                var output = new Color32[16 * 16];
                foreach (bool _ in r.ComposeSteps(style, output, 4)) { }
                Check(r.Cover[2 * 16 + 2] == 0 && r.Cover[9 * 16 + 9] == (byte)CoverKind.Structure, "compose drops the pebble, keeps the building");
            }
        }

        private static (byte[], byte[]) FilterGrid(int w, int h) => (new byte[w * h], new byte[w * h]);

        private static void FilterPut(byte[] cover, byte[] top, int w, int x0, int y0, int x1, int y1, float metres, CoverKind kind = CoverKind.Structure)
        {
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                cover[y * w + x] = (byte)kind;
                top[y * w + x] = CoverRules.EncodeTop(metres);
            }
        }
    }
}
