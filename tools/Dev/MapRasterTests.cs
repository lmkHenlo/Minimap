using System;
using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap.Dev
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

        private static MapStyle Plain => new MapStyle { WaterHeight = -1000f, WaterType = OutOfBoundsHazard.Water, Hillshade = false, Outlines = false, Boundary = false, Night = false };

        private static Color32[] Compose(MapRaster r, MapStyle style, int rowsPerStep = 10000)
        {
            var output = new Color32[r.Width * r.Rows];
            foreach (bool _ in r.ComposeSteps(style, output, rowsPerStep)) { }
            return output;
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
            Color32[] wetOut = Compose(water, wet);
            Color32 waterColour = Palette.Water(OutOfBoundsHazard.Water, false);
            Check(Same(wetOut[5 * 20 + 3], waterColour), "below the water level is water");
            Check(Same(wetOut[5 * 20 + 15], Palette.ForLayer(TerrainLayer.Fairway, false)), "above it is fairway");
            Check(!Same(wetOut[5 * 20 + 9], waterColour) && Brightness(wetOut[5 * 20 + 9]) > Brightness(waterColour), "the last water column is a lighter shoreline");

            // OutlineAtLayerChange
            MapRaster split = Flat(20, 10, TerrainLayer.Fairway);
            for (int y = 0; y < 10; y++)
            for (int x = 10; x < 20; x++)
                split.Layer[y * 20 + x] = (byte)TerrainLayer.Green;
            MapStyle outlined = Plain;
            outlined.Outlines = true;
            Color32[] splitOut = Compose(split, outlined);
            Check(!Same(splitOut[5 * 20 + 9], splitOut[5 * 20 + 6]), "the fairway pixel at the green's edge is outlined");
            Check(Same(splitOut[5 * 20 + 6], Palette.ForLayer(TerrainLayer.Fairway, false)), "fairway away from the edge is plain");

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
            MapStyle everything = new MapStyle { WaterHeight = 1f, WaterType = OutOfBoundsHazard.Lava, Hillshade = true, Outlines = true, Boundary = true, Night = true };
            Color32[] oneShot = Compose(busy, everything);
            var stepped = new Color32[oneShot.Length];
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
            Color32[] boundedOut = Compose(bounded, withBoundary);
            Check(Same(boundedOut[0], Palette.OutOfBounds) && Same(boundedOut[19 * 20 + 19], Palette.OutOfBounds), "corners outside the boundary are out of bounds");
            Check(Same(boundedOut[10 * 20 + 10], Palette.ForLayer(TerrainLayer.Fairway, false)), "the middle is fairway");
            Check(Mix(boundedOut[5 * 20 + 10], Palette.ForLayer(TerrainLayer.Fairway, false), Palette.Boundary) > 0.5f, "the boundary line is drawn");

            // Unsampled pixels (no terrain) are out of bounds.
            MapRaster holey = Flat(4, 4, TerrainLayer.Fairway);
            holey.Sampled[5] = false;
            holey.Layer[5] = MapRaster.NoTerrain;
            Check(Same(Compose(holey, Plain)[5], Palette.OutOfBounds), "no terrain is shown as out of bounds");
        }
    }
}
