using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>Keeps markers that are off the map on its rim, pointing towards them.</summary>
    internal static class EdgeClamp
    {
        /// <summary>
        /// False when <paramref name="p"/> is inside the rect shrunk by <paramref name="inset"/>. Otherwise moves it
        /// along the ray from the centre onto that rect, and gives the ray's angle (degrees, counter-clockwise from +x).
        /// </summary>
        internal static bool Clamp(Vector2 p, Vector2 halfSize, float inset, out Vector2 onRim, out float angleDeg)
        {
            float hx = Mathf.Max(0f, halfSize.x - inset);
            float hy = Mathf.Max(0f, halfSize.y - inset);
            angleDeg = Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg;
            if (Mathf.Abs(p.x) <= hx && Mathf.Abs(p.y) <= hy)
            {
                onRim = p;
                return false;
            }
            float tx = Mathf.Abs(p.x) > 1e-6f ? hx / Mathf.Abs(p.x) : float.PositiveInfinity;
            float ty = Mathf.Abs(p.y) > 1e-6f ? hy / Mathf.Abs(p.y) : float.PositiveInfinity;
            onRim = p * Mathf.Min(tx, ty);
            return true;
        }
    }
}
