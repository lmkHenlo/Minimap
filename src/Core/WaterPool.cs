using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// A separate pool of water, fog or lava with its own surface height (the game's secondary out-of-bounds hazard):
    /// a rectangle in its own space. Inside the rectangle, ground at or below <see cref="Height"/> is in the pool,
    /// and the main water level does not apply (BoundsJobHelper.IsInOutOfBoundsHazard, 1.5.0-850).
    /// </summary>
    internal readonly struct WaterPool
    {
        internal readonly Matrix4x4 WorldToLocal;
        internal readonly Vector2 Min, Max;
        internal readonly float Height;
        internal readonly OutOfBoundsHazard Type;

        internal WaterPool(Matrix4x4 worldToLocal, Vector2 min, Vector2 max, float height, OutOfBoundsHazard type)
        {
            WorldToLocal = worldToLocal;
            Min = min;
            Max = max;
            Height = height;
            Type = type;
        }

        /// <summary>The same pool with its surface at another height.</summary>
        internal WaterPool At(float height) => new WaterPool(WorldToLocal, Min, Max, height, Type);

        /// <summary>Whether a world point is inside the pool's area (the game's IsInSecondaryHazardBounds: x and z, edges included).</summary>
        internal bool Contains(Vector3 world)
        {
            Vector3 l = WorldToLocal.MultiplyPoint3x4(world);
            return l.x >= Min.x && l.x <= Max.x && l.z >= Min.y && l.z <= Max.y;
        }
    }
}
