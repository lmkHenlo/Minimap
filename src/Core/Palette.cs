using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// Map colours, in a muted dark key so markers stand out (the GTA V minimap's look). Night holes use the
    /// same colours 35% darker.
    /// </summary>
    internal static class Palette
    {
        internal static readonly Color32 Boundary = new Color32(235, 235, 228, 255);
        internal static readonly Color32 OutOfBounds = new Color32(18, 20, 22, 255);

        private const float NightFactor = 0.65f;

        internal static Color32 ForLayer(TerrainLayer layer, bool night) => Night(Day(layer), night);

        internal static Color32 Water(OutOfBoundsHazard type, bool night)
        {
            Color32 c;
            switch (type)
            {
                case OutOfBoundsHazard.Lava: c = new Color32(220, 92, 32, 255); break;
                case OutOfBoundsHazard.Fog: c = new Color32(118, 120, 130, 255); break;
                default: c = new Color32(58, 108, 160, 255); break;
            }
            return Night(c, night);
        }

        private static Color32 Night(Color32 c, bool night)
        {
            if (!night)
                return c;
            return new Color32((byte)(c.r * NightFactor), (byte)(c.g * NightFactor), (byte)(c.b * NightFactor), c.a);
        }

        private static Color32 Day(TerrainLayer layer)
        {
            switch (layer)
            {
                case TerrainLayer.Fairway: return new Color32(86, 128, 70, 255);
                case TerrainLayer.Green: return new Color32(112, 172, 82, 255);
                case TerrainLayer.Rough: return new Color32(58, 86, 56, 255);
                case TerrainLayer.OutOfBounds: return new Color32(30, 34, 32, 255);
                case TerrainLayer.Sand: return new Color32(202, 184, 136, 255);
                case TerrainLayer.DirtPath: return new Color32(132, 112, 86, 255);
                case TerrainLayer.DryFairway: return new Color32(122, 128, 72, 255);
                case TerrainLayer.DryGreen: return new Color32(142, 162, 82, 255);
                case TerrainLayer.SandRough: return new Color32(150, 140, 100, 255);
                case TerrainLayer.SandOutOfBounds: return new Color32(70, 64, 50, 255);
                case TerrainLayer.DesertSand: return new Color32(206, 176, 122, 255);
                case TerrainLayer.SnowFairway: return new Color32(198, 208, 214, 255);
                case TerrainLayer.SnowGreen: return new Color32(220, 230, 234, 255);
                case TerrainLayer.SnowRough: return new Color32(168, 178, 184, 255);
                case TerrainLayer.SnowOutOfBounds: return new Color32(90, 95, 100, 255);
                case TerrainLayer.Ice: return new Color32(168, 204, 224, 255);
                case TerrainLayer.BreakableIce: return new Color32(148, 188, 212, 255);
                case TerrainLayer.Road: return new Color32(120, 120, 124, 255);
                case TerrainLayer.Sidewalk: return new Color32(152, 152, 154, 255);
                case TerrainLayer.WoodenBridge: return new Color32(126, 96, 66, 255);
                case TerrainLayer.Building: return new Color32(76, 76, 82, 255);
                case TerrainLayer.LavaFairway: return new Color32(92, 72, 62, 255);
                case TerrainLayer.LavaGreen: return new Color32(112, 86, 70, 255);
                case TerrainLayer.LavaRough: return new Color32(70, 56, 50, 255);
                case TerrainLayer.LavaOutOfBounds: return new Color32(40, 28, 25, 255);
                case TerrainLayer.LavaAsh: return new Color32(86, 80, 78, 255);
                case TerrainLayer.LavaRoad: return new Color32(102, 92, 86, 255);
                case TerrainLayer.Pyramid: return new Color32(190, 166, 116, 255);
                case TerrainLayer.Metal: return new Color32(110, 116, 122, 255);
                case TerrainLayer.Brick1: return new Color32(140, 82, 66, 255);
                case TerrainLayer.Brick2: return new Color32(126, 74, 60, 255);
                case TerrainLayer.Brick3: return new Color32(112, 66, 56, 255);
                case TerrainLayer.LavaRock: return new Color32(56, 46, 42, 255);
                default: return new Color32(76, 76, 82, 255);
            }
        }
    }
}
