using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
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
            BigArray<Color32> cleaned = Compose(speckled, Plain);
            Check(Same(cleaned[5 * 20 + 5], fairway) && Same(cleaned[12 * 20 + 14], fairway), "single-pixel speckle is removed");

            // A real region two pixels wide survives the clean-up.
            MapRaster band = Flat(20, 20, TerrainLayer.Fairway);
            for (int y = 0; y < 20; y++) { band.Layer[y * 20 + 9] = (byte)TerrainLayer.Sand; band.Layer[y * 20 + 10] = (byte)TerrainLayer.Sand; }
            BigArray<Color32> bandOut = Compose(band, Plain);
            Check(Mix(bandOut[10 * 20 + 9], fairway, sand) > 0.5f && Mix(bandOut[10 * 20 + 10], fairway, sand) > 0.5f, "a two-pixel-wide strip is kept");

            // A diagonal edge is anti-aliased: pixels on it are in between, pixels away from it are pure,
            // and the in-between amount is the same on every row (a straight edge, not steps).
            MapRaster diag = Flat(24, 24, TerrainLayer.Fairway);
            for (int y = 0; y < 24; y++)
            for (int x = 0; x < 24; x++)
                if (x > y) diag.Layer[y * 24 + x] = (byte)TerrainLayer.Sand;
            BigArray<Color32> diagOut = Compose(diag, Plain);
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
            BigArray<Color32> slopeOut = Compose(slope, wet);
            Color32 water = Palette.Water(OutOfBoundsHazard.Water, false);
            Check(Same(slopeOut[2 * 20 + 2], water) && Same(slopeOut[2 * 20 + 17], fairway), "deep water and high ground stay pure");
            float shore = Mix(slopeOut[2 * 20 + 11], fairway, Palette.Water(OutOfBoundsHazard.Water, false));
            Check(!Same(slopeOut[2 * 20 + 11], fairway) && shore > 0.05f, $"the pixel the water line crosses is partly water ({shore:0.00})");

            // The playable edge: no white line; a soft shadow just inside it that fades out within about 1.5 m.
            MapRaster lined = Flat(40, 40, TerrainLayer.Fairway);
            lined.DrawBoundary(new List<Vector2> { new Vector2(2, 3), new Vector2(38, 3), new Vector2(38, 38), new Vector2(2, 38), new Vector2(2, 3) });
            MapStyle withEdge = Plain;
            withEdge.Boundary = true;
            BigArray<Color32> linedOut = Compose(lined, withEdge);
            float justInside = Brightness(linedOut[4 * 40 + 20]), deeper = Brightness(linedOut[8 * 40 + 20]);
            Check(justInside < Brightness(fairway) - 2f, $"just inside the edge the ground is shaded ({justInside:0} vs {Brightness(fairway):0})");
            Check(Same(linedOut[8 * 40 + 20], fairway), $"a few metres in, no shadow ({deeper:0})");
            bool neverLighter = true;
            for (int y = 0; y < 40; y++)
                if (Brightness(linedOut[y * 40 + 20]) > Brightness(fairway) + 1f) neverLighter = false;
            Check(neverLighter, "nothing at the edge is lighter than the ground (no white line)");
            MapStyle noEdge = Plain;
            noEdge.Boundary = false;
            Check(Same(Compose(lined, noEdge)[4 * 40 + 20], fairway), "with the edge setting off, no shadow");

            // Blends are measured in metres: a straight edge is blended over the same ground width at any detail.
            float coarse = BlendWidthMetres(0.5f), fine = BlendWidthMetres(0.125f);
            Check(coarse >= 0.7f && coarse <= 1.6f && fine >= 0.7f && fine <= 1.6f && Mathf.Abs(coarse - fine) < 0.4f,
                $"blended over about a metre at any detail ({coarse:0.00} m at 0.5 m/px, {fine:0.00} m at 0.125 m/px)");

            // So is shading: bumpy ground shades the same at both details.
            float shadeCoarse = ShadeAt(0.5f), shadeFine = ShadeAt(0.125f);
            Check(Mathf.Abs(shadeCoarse - shadeFine) < 6f, $"the same bump shades alike at both details ({shadeCoarse:0} vs {shadeFine:0})");

            // Without outlines, ground you play across must differ in colour: CIE76 difference of at least 12.
            var families = new[]
            {
                new[] { TerrainLayer.Fairway, TerrainLayer.Green, TerrainLayer.Rough, TerrainLayer.OutOfBounds, TerrainLayer.Sand, TerrainLayer.DirtPath, TerrainLayer.Road },
                new[] { TerrainLayer.DryFairway, TerrainLayer.DryGreen, TerrainLayer.SandRough, TerrainLayer.SandOutOfBounds, TerrainLayer.DesertSand, TerrainLayer.DirtPath, TerrainLayer.Road },
                new[] { TerrainLayer.SnowFairway, TerrainLayer.SnowGreen, TerrainLayer.SnowRough, TerrainLayer.SnowOutOfBounds, TerrainLayer.Ice, TerrainLayer.BreakableIce, TerrainLayer.Road },
                new[] { TerrainLayer.LavaFairway, TerrainLayer.LavaGreen, TerrainLayer.LavaRough, TerrainLayer.LavaOutOfBounds, TerrainLayer.LavaAsh, TerrainLayer.LavaRoad, TerrainLayer.LavaRock },
            };
            string close = "";
            foreach (TerrainLayer[] family in families)
                for (int i = 0; i < family.Length; i++)
                for (int j = i + 1; j < family.Length; j++)
                {
                    float d = DeltaE(Palette.ForLayer(family[i], false), Palette.ForLayer(family[j], false));
                    if (d < 12f) close += $" {family[i]}/{family[j]} {d:0.0};";
                }
            Check(close.Length == 0, "every pair of playing surfaces on a course is clearly different" + close);
        }

        /// <summary>Ground metres across a fairway/sand edge (at x = 10 m) whose colour is neither pure side.</summary>
        private static float BlendWidthMetres(float mpp)
        {
            int w = Mathf.RoundToInt(20f / mpp);
            var r = new MapRaster(w, 4, mpp, Vector2.zero);
            for (int y = 0; y < 4; y++)
            for (int x = 0; x < w; x++)
            {
                r.Layer[y * w + x] = (byte)((x + 0.5f) * mpp < 10f ? TerrainLayer.Fairway : TerrainLayer.Sand);
                r.Height[y * w + x] = 10f;
                r.Sampled[y * w + x] = true;
            }
            BigArray<Color32> o = Compose(r, Plain);
            Color32 a = Palette.ForLayer(TerrainLayer.Fairway, false), b = Palette.ForLayer(TerrainLayer.Sand, false);
            int mixed = 0;
            for (int x = 0; x < w; x++)
            {
                float m = Mix(o[2 * w + x], a, b);
                if (m > 0.02f && m < 0.98f) mixed++;
            }
            return mixed * mpp;
        }

        /// <summary>Brightness at world (10.25, 10.25) of a field of fine bumps 1.5 m apart, composed at <paramref name="mpp"/>.</summary>
        private static float ShadeAt(float mpp)
        {
            int n = Mathf.RoundToInt(20f / mpp);
            var r = new MapRaster(n, n, mpp, Vector2.zero);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                Vector2 p = r.PixelCentreWorld(x, y);
                r.Layer[y * n + x] = (byte)TerrainLayer.Fairway;
                r.Height[y * n + x] = 0.15f * Mathf.Sin(p.x * 2f * Mathf.PI / 1.5f) * Mathf.Cos(p.y * 2f * Mathf.PI / 1.5f);
                r.Sampled[y * n + x] = true;
            }
            MapStyle shaded = Plain;
            shaded.Hillshade = true;
            BigArray<Color32> o = Compose(r, shaded);
            int px = Mathf.FloorToInt(10.25f / mpp);
            return Brightness(o[px * n + px]);
        }

        private static float DeltaE(Color32 a, Color32 b)
        {
            Vector3 la = Lab(a), lb = Lab(b);
            return (la - lb).magnitude;
        }

        private static Vector3 Lab(Color32 c)
        {
            float Lin(float v) { v /= 255f; return v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f); }
            float r = Lin(c.r), g = Lin(c.g), b = Lin(c.b);
            float x = (0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f;
            float y = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float z = (0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f;
            float F(float t) => t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f;
            return new Vector3(116f * F(y) - 16f, 500f * (F(x) - F(y)), 200f * (F(y) - F(z)));
        }
    }
}
