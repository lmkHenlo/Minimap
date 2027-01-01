using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Pools: separate water or lava areas with their own surface height (the game's secondary hazards).</summary>
    internal static partial class Tests
    {
        /// <summary>A pool turned <paramref name="yawDeg"/> about its centre, size x by z in its own space.</summary>
        private static WaterPool Pool(Vector2 centre, float yawDeg, Vector2 size, float height, OutOfBoundsHazard type)
        {
            // worldToLocal = rotate(-yaw) * translate(-centre), built by hand (no engine calls in tests).
            float r = -yawDeg * Mathf.Deg2Rad, c = Mathf.Cos(r), s = Mathf.Sin(r);
            var m = new Matrix4x4(
                new Vector4(c, 0f, -s, 0f),
                new Vector4(0f, 1f, 0f, 0f),
                new Vector4(s, 0f, c, 0f),
                new Vector4(-(c * centre.x + s * centre.y), 0f, -(-s * centre.x + c * centre.y), 1f));
            return new WaterPool(m, -size / 2f, size / 2f, height, type);
        }

        private static void WaterPoolTests()
        {
            WaterPool square = Pool(new Vector2(10f, 10f), 0f, new Vector2(4f, 4f), 5f, OutOfBoundsHazard.Water);
            Check(square.Contains(new Vector3(11f, 0f, 9f)) && !square.Contains(new Vector3(13f, 0f, 10f)), "inside and outside a pool's area");
            Check(square.Contains(new Vector3(12f, 0f, 12f)), "the area's edge counts as inside, as in the game");
            WaterPool turned = Pool(new Vector2(10f, 10f), 45f, new Vector2(4f, 4f), 5f, OutOfBoundsHazard.Water);
            Check(turned.Contains(new Vector3(10f, 0f, 12.6f)) && !turned.Contains(new Vector3(11.9f, 0f, 11.9f)), "a turned pool's area turns with it");

            // A field at height 4, a lava pool over x 8..12 with its surface at 6, main water at 5.
            var style = Plain;
            style.WaterHeight = 5f;
            style.Pools = new List<WaterPool> { Pool(new Vector2(10f, 10f), 0f, new Vector2(4f, 4f), 6f, OutOfBoundsHazard.Lava) };
            MapRaster field = Flat(20, 20, TerrainLayer.Fairway, 4f);
            for (int y = 0; y < 20; y++)
            for (int x = 15; x < 20; x++)
                field.Height[y * 20 + x] = 7f; // high ground in the east, also inside nothing
            BigArray<Color32> o = Compose(field, style);
            Color32 lava = Palette.Water(OutOfBoundsHazard.Lava, false), water = Palette.Water(OutOfBoundsHazard.Water, false);
            Check(Same(o[10 * 20 + 10], lava), "ground below a pool's surface inside its area is the pool (lava here)");
            Check(Same(o[2 * 20 + 2], water), "outside every pool, the main water level applies as before");
            Check(Same(o[10 * 20 + 18], Palette.ForLayer(TerrainLayer.Fairway, false)), "ground above every level is ground");

            // Inside a pool's area the main level doesn't apply (the game's rule): ground below main water but above the pool is dry.
            var dryPool = Plain;
            dryPool.WaterHeight = 5f;
            dryPool.Pools = new List<WaterPool> { Pool(new Vector2(10f, 10f), 0f, new Vector2(6f, 6f), 3f, OutOfBoundsHazard.Water) };
            Check(Same(Compose(Flat(20, 20, TerrainLayer.Fairway, 4f), dryPool)[10 * 20 + 10], Palette.ForLayer(TerrainLayer.Fairway, false)),
                "inside a pool's area only that pool's level counts");
        }
    }
}
