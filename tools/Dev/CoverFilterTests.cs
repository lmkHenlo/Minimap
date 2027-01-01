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
                FilterPut(cover, top, 12, 1, 1, 1, 1, 0.3f);
                FilterPut(cover, top, 12, 5, 1, 5, 1, 0.3f);
                FilterPut(cover, top, 12, 1, 5, 1, 5, 0.3f);
                FilterPut(cover, top, 12, 7, 7, 9, 9, 1f);
                int dropped = CoverFilter.DropSmallStructures(cover, top, 12, 12, 0.5f);
                Check(dropped == 3 && cover[13] == 0 && cover[17] == 0 && cover[5 * 12 + 1] == 0, $"pebbles go ({dropped})");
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

            {
                // A small group touching the raster's edge is kept (it may go on past it); the same group inside is dropped.
                var (cover, top) = FilterGrid(8, 8);
                FilterPut(cover, top, 8, 0, 3, 1, 3, 0.3f);
                FilterPut(cover, top, 8, 7, 0, 7, 1, 0.3f);
                FilterPut(cover, top, 8, 3, 7, 4, 7, 0.3f);
                FilterPut(cover, top, 8, 2, 0, 3, 0, 0.3f);
                FilterPut(cover, top, 8, 4, 4, 5, 4, 0.3f);
                int dropped = CoverFilter.DropSmallStructures(cover, top, 8, 8, 0.5f);
                Check(dropped == 2 && cover[4 * 8 + 4] == 0 && cover[3 * 8] == (byte)CoverKind.Structure && cover[7] == (byte)CoverKind.Structure
                    && cover[7 * 8 + 3] == (byte)CoverKind.Structure && cover[2] == (byte)CoverKind.Structure, $"a small group touching the raster edge stays, an interior one goes ({dropped})");
            }

            // Thresholds: area is in square metres (pixels x mpp^2), top is strict (2.0 m stays).
            Check(Strip(8, 0.5f, 0.3f) == 0 && Strip(7, 0.5f, 0.3f) == 7, "0.5 m/px: 8 px (2.0 m2) stays, 7 px goes");
            Check(Strip(3, 1f, 0.3f) == 0 && Strip(2, 1f, 0.3f) == 2, "1 m/px: 3 px stays, 2 px goes");
            Check(Strip(1, 2f, 0.3f) == 1 && Strip(2, 2f, 0.3f) == 2 && Strip(3, 2f, 0.3f) == 0, "2 m/px: 1 and 2 px go, 3 px (12 m2) stays");
            Check(Strip(1, 0.5f, 1.75f) == 1 && Strip(1, 0.5f, 2f) == 0, "top 1.75 m goes, exactly 2.0 m stays");
            // Growth path: a component over 64 px (full slab) and a tall one stay; a long small-top strip of 2 m2 does too.
            {
                var (cover, top) = FilterGrid(16, 16);
                FilterPut(cover, top, 16, 0, 0, 15, 15, 1f);
                Check(CoverFilter.DropSmallStructures(cover, top, 16, 16, 0.5f) == 0 && cover[255] == (byte)CoverKind.Structure, "a 16x16 slab (64 m2) stays");
                (cover, top) = FilterGrid(16, 16);
                FilterPut(cover, top, 16, 0, 0, 15, 15, 0.3f);
                FilterPut(cover, top, 16, 8, 8, 8, 8, 3f);
                Check(CoverFilter.DropSmallStructures(cover, top, 16, 16, 0.08f) == 0, "a big small-top slab with one tall pixel stays");
                (cover, top) = FilterGrid(16, 16);
                (cover, top) = FilterGrid(18, 18);
                FilterPut(cover, top, 18, 1, 1, 16, 16, 0.3f);
                Check(CoverFilter.DropSmallStructures(cover, top, 18, 18, 0.08f) == 256 && cover[16 * 18 + 16] == 0, "a 256 px component under 2 m2 goes (growth path)");
            }

            Check(!CoverSampler.IsPole(new Vector3(0.3f, 1.2f, 0.3f), 0.5f) && CoverSampler.IsPole(new Vector3(0.3f, 4f, 0.3f), 0.5f), "only posts 2 m or taller");

            // The raster runs the filter once per cover change, before the canopy and block ranges see it.
            {
                var style = new MapStyle { WaterHeight = -1000f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Foliage = true, Structures = true };
                var with = FlatAt(16, 0.5f);
                Fill(with, 2, 2, 2, 2, CoverKind.Structure, 0.5f);
                Fill(with, 8, 8, 11, 11, CoverKind.Structure, 3f);
                var without = FlatAt(16, 0.5f);
                Fill(without, 8, 8, 11, 11, CoverKind.Structure, 3f);
                BigArray<Color32> outWith = new Color32[256];
                BigArray<Color32> outWithout = new Color32[256];
                foreach (bool _ in with.ComposeSteps(style, outWith, 4)) { }
                foreach (bool _ in without.ComposeSteps(style, outWithout, 4)) { }
                Check(with.Cover[2 * 16 + 2] == 0 && with.Cover[9 * 16 + 9] == (byte)CoverKind.Structure, "compose drops the pebble, keeps the building");
                bool same = true;
                for (int i = 0; i < 256; i++)
                    same &= outWith[i].r == outWithout[i].r && outWith[i].g == outWithout[i].g && outWith[i].b == outWithout[i].b;
                Check(same, "the picture matches a map that never had the pebble");

                // A second compose with no cover change doesn't filter again (a pebble written straight into the array stays).
                with.Cover[5 * 16 + 5] = (byte)CoverKind.Structure;
                with.CoverTop[5 * 16 + 5] = CoverRules.EncodeTop(0.3f);
                foreach (bool _ in with.ComposeSteps(style, outWith, 4)) { }
                Check(with.Cover[5 * 16 + 5] == (byte)CoverKind.Structure, "no cover change, no second filter pass");

                // With cover off nothing is filtered, and it runs once cover is shown.
                var off = FlatAt(16, 0.5f);
                Fill(off, 2, 2, 2, 2, CoverKind.Structure, 0.5f);
                var hidden = new MapStyle { WaterHeight = -1000f, WaterType = OutOfBoundsHazard.Water, Hillshade = true };
                foreach (bool _ in off.ComposeSteps(hidden, new Color32[256], 4)) { }
                Check(off.Cover[2 * 16 + 2] == (byte)CoverKind.Structure, "cover not drawn: not filtered");
                foreach (bool _ in off.ComposeSteps(style, new Color32[256], 4)) { }
                Check(off.Cover[2 * 16 + 2] == 0, "filtered once cover is shown");
            }
        }

        /// <summary>Drops from a 1-row strip of this many structure pixels; returns how many were dropped.</summary>
        private static int Strip(int pixels, float mpp, float topMetres)
        {
            // In the middle row, clear of the raster's edge (a group touching it always stays).
            var (cover, top) = FilterGrid(16, 3);
            FilterPut(cover, top, 16, 1, 1, pixels, 1, topMetres);
            return CoverFilter.DropSmallStructures(cover, top, 16, 3, mpp);
        }

        private static (BigArray<byte>, BigArray<byte>) FilterGrid(int w, int h) => (new byte[w * h], new byte[w * h]);

        private static void FilterPut(BigArray<byte> cover, BigArray<byte> top, int w, int x0, int y0, int x1, int y1, float metres, CoverKind kind = CoverKind.Structure)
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
