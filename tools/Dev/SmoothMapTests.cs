using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>Smooth, anti-aliased map edges: speckle removed, curved edges without steps, soft lines.</summary>
    internal static partial class Tests
    {
        private static float Mix(Color32 c, Color32 a, Color32 b)
        {
            // Where c sits between a (0) and b (1), using the colour channel that differs most.
            float da = b.r - a.r, dg = b.g - a.g, db = b.b - a.b;
            if (Mathf.Abs(da) >= Mathf.Abs(dg) && Mathf.Abs(da) >= Mathf.Abs(db)) return (c.r - a.r) / da;
            if (Mathf.Abs(dg) >= Mathf.Abs(db)) return (c.g - a.g) / dg;
            return (c.b - a.b) / db;
        }

        private static void SmoothMapTests()
        {
            Color32 fairway = Palette.ForLayer(TerrainLayer.Fairway, false);
            Color32 sand = Palette.ForLayer(TerrainLayer.Sand, false);

            // Speckle: lone pixels of another ground type inside a region are cleaned away.
            MapRaster speckled = Flat(20, 20, TerrainLayer.Fairway);
            speckled.Layer[5 * 20 + 5] = (byte)TerrainLayer.Rough;
            speckled.Layer[12 * 20 + 14] = (byte)TerrainLayer.Sand;
            Color32[] cleaned = Compose(speckled, Plain);
            Check(Same(cleaned[5 * 20 + 5], fairway) && Same(cleaned[12 * 20 + 14], fairway), "single-pixel speckle is removed");

            // A real region two pixels wide survives the clean-up.
            MapRaster band = Flat(20, 20, TerrainLayer.Fairway);
            for (int y = 0; y < 20; y++) { band.Layer[y * 20 + 9] = (byte)TerrainLayer.Sand; band.Layer[y * 20 + 10] = (byte)TerrainLayer.Sand; }
            Color32[] bandOut = Compose(band, Plain);
            Check(Mix(bandOut[10 * 20 + 9], fairway, sand) > 0.5f && Mix(bandOut[10 * 20 + 10], fairway, sand) > 0.5f, "a two-pixel-wide strip is kept");

            // A diagonal edge is anti-aliased: pixels on it are in between, pixels away from it are pure,
            // and the in-between amount is the same on every row (a straight edge, not steps).
            MapRaster diag = Flat(24, 24, TerrainLayer.Fairway);
            for (int y = 0; y < 24; y++)
            for (int x = 0; x < 24; x++)
                if (x > y) diag.Layer[y * 24 + x] = (byte)TerrainLayer.Sand;
            Color32[] diagOut = Compose(diag, Plain);
            bool between = true, pure = true, even = true;
            float first = Mix(diagOut[6 * 24 + 6], fairway, sand);
            for (int y = 4; y < 20; y++)
            {
                float m = Mix(diagOut[y * 24 + y], fairway, sand);
                if (m <= 0.05f || m >= 0.95f) between = false;
                if (Mathf.Abs(m - first) > 0.08f) even = false;
                if (!Same(diagOut[y * 24 + y - 3], fairway) || !Same(diagOut[y * 24 + y + 3], sand)) pure = false;
            }
            Check(between, "pixels on a diagonal edge are blended");
            Check(even, "the blend is the same on every row: a straight edge, not steps");
            Check(pure, "pixels three away from the edge are pure");

            // The shoreline is anti-aliased too: a gentle slope through the water level gives an in-between pixel.
            MapRaster slope = Flat(20, 4, TerrainLayer.Fairway);
            for (int y = 0; y < 4; y++)
            for (int x = 0; x < 20; x++)
                slope.Height[y * 20 + x] = x * 0.5f;
            MapStyle wet = Plain;
            wet.WaterHeight = 5.4f; // crosses between pixel centres 10.5 (5.0) and 11.5 (5.5), at x = 11.3
            Color32[] slopeOut = Compose(slope, wet);
            Color32 water = Palette.Water(OutOfBoundsHazard.Water, false);
            Check(Same(slopeOut[2 * 20 + 2], water) && Same(slopeOut[2 * 20 + 17], fairway), "deep water and high ground stay pure");
            float shore = Mix(slopeOut[2 * 20 + 11], fairway, Palette.Water(OutOfBoundsHazard.Water, false));
            Check(!Same(slopeOut[2 * 20 + 11], fairway) && shore > 0.05f, $"the pixel the water line crosses is partly water ({shore:0.00})");

            // The boundary is a soft line: strongest on it, fading over about a pixel, never a hard step.
            MapRaster lined = Flat(40, 40, TerrainLayer.Fairway);
            lined.DrawBoundary(new List<Vector2> { new Vector2(2, 3), new Vector2(38, 20), new Vector2(38, 38), new Vector2(2, 38), new Vector2(2, 3) });
            MapStyle withLine = Plain;
            withLine.Boundary = true;
            Color32[] linedOut = Compose(lined, withLine);
            // Along x = 20 the line crosses at y = 3 + 18 * 17 / 36 = 11.5.
            float onLine = Mix(linedOut[11 * 40 + 20], fairway, Palette.Boundary);
            float near = Mix(linedOut[12 * 40 + 20], fairway, Palette.Boundary);
            float away = Mix(linedOut[15 * 40 + 20], fairway, Palette.Boundary);
            Check(onLine > 0.6f, $"the boundary is strong on its line ({onLine:0.00})");
            Check(near > 0.05f && near < onLine && Mathf.Abs(away) < 0.02f, $"and fades over the next pixel to nothing ({near:0.00}, {away:0.00})");
        }
    }
}
