using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Map colours, in a muted dark key so markers stand out. Night holes use the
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

        /// <summary>Tree and bush tops, blended over the ground.</summary>
        internal static Color32 Canopy(bool night) => Night(new Color32(30, 78, 38, 255), night);

        /// <summary>Solid structures (rocks, walls, buildings).</summary>
        internal static Color32 Structure(bool night) => Night(new Color32(104, 96, 86, 255), night);

        /// <summary>The outline round a structure.</summary>
        internal static Color32 StructureEdge(bool night) => Night(new Color32(28, 26, 24, 255), night);

        /// <summary>Tree trunks and thin poles.</summary>
        internal static Color32 Trunk(bool night) => Night(new Color32(74, 52, 34, 255), night);

        /// <summary>Low raised pieces (kerbs, steps, platforms), blended lightly over the ground.</summary>
        internal static Color32 Raised(bool night) => Night(new Color32(196, 190, 176, 255), night);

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
                case TerrainLayer.SnowFairway: return new Color32(196, 202, 206, 255);
                case TerrainLayer.SnowGreen: return new Color32(232, 240, 244, 255);
                case TerrainLayer.SnowRough: return new Color32(152, 164, 174, 255);
                case TerrainLayer.SnowOutOfBounds: return new Color32(78, 84, 92, 255);
                case TerrainLayer.Ice: return new Color32(172, 214, 238, 255);
                case TerrainLayer.BreakableIce: return new Color32(120, 168, 208, 255);
                case TerrainLayer.Road: return new Color32(120, 120, 124, 255);
                case TerrainLayer.Sidewalk: return new Color32(152, 152, 154, 255);
                case TerrainLayer.WoodenBridge: return new Color32(126, 96, 66, 255);
                case TerrainLayer.Building: return new Color32(76, 76, 82, 255);
                case TerrainLayer.LavaFairway: return new Color32(106, 80, 66, 255);
                case TerrainLayer.LavaGreen: return new Color32(140, 104, 78, 255);
                case TerrainLayer.LavaRough: return new Color32(74, 56, 50, 255);
                case TerrainLayer.LavaOutOfBounds: return new Color32(34, 22, 20, 255);
                case TerrainLayer.LavaAsh: return new Color32(92, 92, 96, 255);
                case TerrainLayer.LavaRoad: return new Color32(124, 118, 114, 255);
                case TerrainLayer.Pyramid: return new Color32(190, 166, 116, 255);
                case TerrainLayer.Metal: return new Color32(110, 116, 122, 255);
                case TerrainLayer.Brick1: return new Color32(140, 82, 66, 255);
                case TerrainLayer.Brick2: return new Color32(126, 74, 60, 255);
                case TerrainLayer.Brick3: return new Color32(112, 66, 56, 255);
                case TerrainLayer.LavaRock: return new Color32(52, 52, 66, 255);
                default: return new Color32(76, 76, 82, 255);
            }
        }
    }
}
