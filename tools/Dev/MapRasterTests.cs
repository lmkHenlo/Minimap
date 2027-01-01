using System;
using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The map compositor: palette, water, outlines, hillshade, boundary, and stepping.</summary>
    internal static partial class Tests
    {
        private static MapRaster Flat(int w, int h, TerrainLayer layer, float height = 10f)
        {
            var r = new MapRaster(w, h, 1f, Vector2.zero);
            for (int i = 0; i < w * h; i++)
            {
                r.Layer[i] = (byte)layer;
                r.Height[i] = height;
                r.Sampled[i] = true;
            }
            return r;
        }

        private static MapStyle Plain => new MapStyle { WaterHeight = -1000f, WaterType = OutOfBoundsHazard.Water, Hillshade = false, Boundary = false, Night = false };

        private static BigArray<Color32> Compose(MapRaster r, MapStyle style, int rowsPerStep = 10000)
        {
            BigArray<Color32> output = new Color32[r.Width * r.Rows];
            foreach (bool _ in r.ComposeSteps(style, output, rowsPerStep)) { }
            return output;
        }

        private static bool SameBytes(BigArray<byte> a, BigArray<byte> b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static int Brightness(Color32 c) => c.r + c.g + c.b;
        private static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        private static void MapRasterTests()
        {
            // PaletteCoversAllLayers
            var seen = new HashSet<int>();
            bool allMapped = true;
            foreach (TerrainLayer layer in Enum.GetValues(typeof(TerrainLayer)))
            {
                Color32 c = Palette.ForLayer(layer, false);
                if (c.a == 0) allMapped = false;
            }
            Check(allMapped, "every terrain layer has a colour");
            foreach (TerrainLayer layer in new[] { TerrainLayer.Fairway, TerrainLayer.Green, TerrainLayer.Rough, TerrainLayer.Sand })
            {
                Color32 c = Palette.ForLayer(layer, false);
                seen.Add(c.r << 16 | c.g << 8 | c.b);
            }
            Check(seen.Count == 4, "fairway, green, rough and sand are four different colours");
            Check(Brightness(Palette.ForLayer(TerrainLayer.Fairway, true)) < Brightness(Palette.ForLayer(TerrainLayer.Fairway, false)), "night is darker");

            // WaterBelowLevel
            MapRaster water = Flat(20, 10, TerrainLayer.Fairway);
            for (int y = 0; y < 10; y++)
            for (int x = 0; x < 10; x++)
                water.Height[y * 20 + x] = 0f;
            MapStyle wet = Plain;
            wet.WaterHeight = 2f;
            BigArray<Color32> wetOut = Compose(water, wet);
            Color32 waterColour = Palette.Water(OutOfBoundsHazard.Water, false);
            Check(Same(wetOut[5 * 20 + 3], waterColour), "below the water level is water");
            Check(Same(wetOut[5 * 20 + 15], Palette.ForLayer(TerrainLayer.Fairway, false)), "above it is fairway");
            Color32 fairwayColour = Palette.ForLayer(TerrainLayer.Fairway, false);
            bool noBand = true;
            for (int x = 0; x < 20; x++)
                if (Brightness(wetOut[5 * 20 + x]) > Mathf.Max(Brightness(waterColour), Brightness(fairwayColour)) + 1f) noBand = false;
            Check(noBand, "no light band along the shore: land blends straight into water");

            // OutlineAtLayerChange
            MapRaster split = Flat(20, 10, TerrainLayer.Fairway);
            for (int y = 0; y < 10; y++)
            for (int x = 10; x < 20; x++)
                split.Layer[y * 20 + x] = (byte)TerrainLayer.Green;
            BigArray<Color32> splitOut = Compose(split, Plain);
            Color32 fw = Palette.ForLayer(TerrainLayer.Fairway, false), gr = Palette.ForLayer(TerrainLayer.Green, false);
            float m9 = Mix(splitOut[5 * 20 + 9], fw, gr), m10 = Mix(splitOut[5 * 20 + 10], fw, gr);
            Check(m9 > 0.05f && m9 < 0.95f && m10 > 0.05f && m10 < 0.95f && m9 < m10, $"where fairway meets green the colours blend ({m9:0.00}, {m10:0.00})");
            bool noOutline = true;
            for (int x = 0; x < 20; x++)
                if (Brightness(splitOut[5 * 20 + x]) > Brightness(gr) + 1f) noOutline = false;
            Check(noOutline, "no light outline where ground types meet");
            Check(Same(splitOut[5 * 20 + 6], fw), "fairway away from the edge is plain");

            // HillshadeFacesLight (light from the north-west)
            MapStyle shaded = Plain;
            shaded.Hillshade = true;
            Color32 flatShade = Compose(Flat(10, 10, TerrainLayer.Fairway), shaded)[55];
            MapRaster awayFromLight = Flat(10, 10, TerrainLayer.Fairway);
            MapRaster towardLight = Flat(10, 10, TerrainLayer.Fairway);
            for (int y = 0; y < 10; y++)
            for (int x = 0; x < 10; x++)
            {
                awayFromLight.Height[y * 10 + x] = -x + y;   // rises to the north-west: faces south-east
                towardLight.Height[y * 10 + x] = x - y;      // rises to the south-east: faces north-west
            }
            Check(Brightness(Compose(awayFromLight, shaded)[55]) < Brightness(flatShade), "a slope facing away from the light is darker");
            Check(Brightness(Compose(towardLight, shaded)[55]) > Brightness(flatShade), "a slope facing the light is brighter");
            Check(Same(flatShade, Palette.ForLayer(TerrainLayer.Fairway, false)), "flat ground is unshaded");

            // StepsEqualOneShot
            MapRaster busy = Flat(37, 41, TerrainLayer.Rough);
            for (int i = 0; i < busy.Height.Length; i++)
            {
                busy.Height[i] = (i * 7919 % 13) * 0.3f;
                busy.Layer[i] = (byte)(i % 5 == 0 ? TerrainLayer.Sand : TerrainLayer.Rough);
            }
            busy.DrawBoundary(new List<Vector2> { new Vector2(3, 3), new Vector2(33, 4), new Vector2(30, 37), new Vector2(4, 35), new Vector2(3, 3) });
            MapStyle everything = new MapStyle { WaterHeight = 1f, WaterType = OutOfBoundsHazard.Lava, Hillshade = true, Boundary = true, Night = true };
            BigArray<Color32> oneShot = Compose(busy, everything);
            BigArray<Color32> stepped = new Color32[oneShot.Length];
            int steps = 0;
            foreach (bool _ in busy.ComposeSteps(everything, stepped, 7)) steps++;
            bool equal = true;
            for (int i = 0; i < oneShot.Length; i++)
                if (!Same(oneShot[i], stepped[i])) equal = false;
            Check(equal, "composing in 7-row steps gives the same image as composing at once");
            Check(steps > 1, $"and it did come in steps ({steps})");

            // OutsideBoundaryIsOob
            MapRaster bounded = Flat(20, 20, TerrainLayer.Fairway);
            bounded.DrawBoundary(new List<Vector2> { new Vector2(5, 5), new Vector2(15, 5), new Vector2(15, 15), new Vector2(5, 15), new Vector2(5, 5) });
            MapStyle withBoundary = Plain;
            withBoundary.Boundary = true;
            BigArray<Color32> boundedOut = Compose(bounded, withBoundary);
            Check(Same(boundedOut[0], Palette.OutOfBounds) && Same(boundedOut[19 * 20 + 19], Palette.OutOfBounds), "corners outside the boundary are out of bounds");
            Check(Same(boundedOut[10 * 20 + 10], Palette.ForLayer(TerrainLayer.Fairway, false)), "the middle is fairway");
            Color32 plainFairway = Palette.ForLayer(TerrainLayer.Fairway, false);
            Check(Brightness(boundedOut[6 * 20 + 10]) < Brightness(plainFairway) && Brightness(boundedOut[5 * 20 + 10]) <= Brightness(plainFairway) + 1f,
                "no white line at the edge: just inside it the ground is shaded darker");

            // EdgeShade: the band's darkening factor (x255), 255 elsewhere, null without the boundary shadow
            BigArray<Color32> offOut = Compose(bounded, Plain);
            Check(bounded.EdgeShade == null, "no boundary shadow: EdgeShade is null");
            Compose(bounded, withBoundary);
            BigArray<byte> shade = bounded.EdgeShade.Copy();
            Check(shade.Length == 20 * 20 && shade[10 * 20 + 10] == 255 && shade[0] == 255, "EdgeShade is Width x Rows and 255 away from the edge");
            int banded = 0, wrong = 0;
            for (int i = 0; i < boundedOut.Length; i++)
            {
                if (shade[i] < 255) banded++;
                // inside the band the drawn picture is the boundary-off picture times the shade
                if (shade[i] < 255 && Math.Abs(boundedOut[i].g - offOut[i].g * shade[i] / 255f) > 1.5f) wrong++;
                if (shade[i] == 255 && Math.Abs(boundedOut[i].g - offOut[i].g) > 1) wrong++;
            }
            Check(banded > 0 && wrong == 0, $"EdgeShade matches the darkening the drawn map applies (band pixels {banded}, mismatches {wrong})");
            Check(shade[6 * 20 + 10] < 255 && shade[5 * 20 + 10] <= shade[6 * 20 + 10], "the band is darkest at the edge");

            // in-place recolour keeps EdgeShade equal to a full compose
            MapRaster Wavy()
            {
                MapRaster m = Flat(30, 30, TerrainLayer.Fairway);
                for (int j = 0; j < m.Height.Length; j++) m.Height[j] = (j % 30) * 0.2f;
                m.DrawBoundary(new List<Vector2> { new Vector2(3, 3), new Vector2(27, 3), new Vector2(27, 27), new Vector2(3, 27), new Vector2(3, 3) });
                return m;
            }
            MapStyle low = Plain; low.Boundary = true; low.WaterHeight = 1f;
            MapStyle high = low; high.WaterHeight = 3f;
            MapRaster patched = Wavy();
            BigArray<Color32> patchedOut = Compose(patched, low);
            bool canPatch = patched.CanRecolourInPlace(high, patchedOut);
            int turned = canPatch ? patched.RecolourInPlace(high, patchedOut, null) : -1;
            MapRaster fullRaster = Wavy();
            Compose(fullRaster, high);
            Check(canPatch && turned > 0 && SameBytes(patched.EdgeShade, fullRaster.EdgeShade), $"in-place recolour keeps EdgeShade equal to a full compose (in place {canPatch}, turned {turned})");

            // Unsampled pixels (no terrain) are out of bounds.
            MapRaster holey = Flat(4, 4, TerrainLayer.Fairway);
            holey.Sampled[5] = false;
            holey.Layer[5] = MapRaster.NoTerrain;
            Check(Same(Compose(holey, Plain)[5], Palette.OutOfBounds), "no terrain is shown as out of bounds");
        }
    }
}
