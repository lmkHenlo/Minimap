using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// Where the world sits on the minimap. Map pixels are measured from the centre of the map rect, +y up.
    /// The local player (<see cref="CentreWorld"/>) sits <see cref="CentreOffsetY"/> pixels below the centre, so
    /// more of what lies ahead is visible. <see cref="YawDeg"/> is the direction shown as up (Unity yaw: 0 = +Z).
    /// </summary>
    internal struct MapFrame
    {
        internal Vector2 CentreWorld;
        internal float YawDeg;
        /// <summary>Metres of ground shown from the bottom of the map to the top.</summary>
        internal float MetresAcross;
        internal Vector2 SizePx;
        internal float CentreOffsetY;

        internal float PixelsPerMetre => MetresAcross > 0f ? SizePx.y / MetresAcross : 0f;

        internal Vector2 WorldToMap(Vector2 worldXZ)
        {
            Vector2 d = worldXZ - CentreWorld;
            float rad = YawDeg * Mathf.Deg2Rad;
            float s = Mathf.Sin(rad), c = Mathf.Cos(rad);
            // forward = (sin, cos), right = (cos, -sin) in world x/z.
            float right = d.x * c - d.y * s;
            float ahead = d.x * s + d.y * c;
            float ppm = PixelsPerMetre;
            return new Vector2(right * ppm, ahead * ppm - CentreOffsetY);
        }

        internal Vector2 MapToWorld(Vector2 px)
        {
            float ppm = PixelsPerMetre;
            float right = px.x / ppm;
            float ahead = (px.y + CentreOffsetY) / ppm;
            float rad = YawDeg * Mathf.Deg2Rad;
            float s = Mathf.Sin(rad), c = Mathf.Cos(rad);
            return CentreWorld + new Vector2(right * c + ahead * s, -right * s + ahead * c);
        }

        /// <summary>
        /// The zoom (metres top to bottom) that fits a shot of <paramref name="ribbonMaxMetres"/> above the player,
        /// with headroom; never closer than <paramref name="baseMetres"/>. <paramref name="offsetFraction"/> is
        /// <see cref="CentreOffsetY"/> divided by the map height.
        /// </summary>
        internal static float FitMetres(float baseMetres, float ribbonMaxMetres, float offsetFraction, float headroom = 1.25f)
        {
            float aboveFraction = 0.5f + offsetFraction;
            if (aboveFraction <= 0f)
                return baseMetres;
            return Mathf.Max(baseMetres, ribbonMaxMetres * headroom / aboveFraction);
        }
    }
}
