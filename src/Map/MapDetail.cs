using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// How finely a hole's map is baked. Automatic detail gives <see cref="Supersample"/> map pixels per screen pixel
    /// at the closest zoom (the zoom setting; auto-zoom only zooms out), so the map is crisp up close; mipmaps keep it
    /// smooth further out.
    /// </summary>
    internal static class MapDetail
    {
        /// <summary>Map pixels per screen pixel that automatic detail aims for (also used by the detail tiles).</summary>
        internal const float Supersample = 2f;
        internal const float Finest = 0.1f;
        internal const float Coarsest = 2f;
        internal const float Fallback = 0.75f;
        internal const int MaxSide = 4096;
        /// <summary>Automatic detail is rounded to this many metres, so small changes to the minimap don't rebuild it.</summary>
        private const float Step = 0.05f;

        /// <summary>
        /// Metres of ground per map pixel. <paramref name="overrideMpp"/> above 0 is used as set (clamped); 0 means
        /// automatic: <paramref name="zoomMetres"/> shown over <paramref name="mapHeightPx"/> screen pixels.
        /// </summary>
        internal static float MetresPerPixel(float overrideMpp, float zoomMetres, float mapHeightPx)
        {
            if (overrideMpp > 0f)
                return Mathf.Clamp(overrideMpp, Finest, Coarsest);
            if (mapHeightPx <= 0f || zoomMetres <= 0f)
                return Fallback;
            float mpp = Mathf.Round(zoomMetres / mapHeightPx / Supersample / Step) * Step;
            return Mathf.Clamp(mpp, Finest, Coarsest);
        }

        /// <summary>The zoom and minimap height automatic detail is worked out for (the settings' defaults).</summary>
        internal const float ReferenceZoomMetres = 160f, ReferenceHeightPercent = 22f;

        /// <summary>
        /// Metres per map pixel for a screen <paramref name="screenHeightPx"/> tall: the detail the default zoom and
        /// minimap height would get. It ignores the zoom and size settings on purpose, so changing them never makes
        /// every saved map stale; closer zooms and bigger minimaps get their sharpness from the detail tiles.
        /// </summary>
        internal static float ForScreen(float overrideMpp, float screenHeightPx) =>
            MetresPerPixel(overrideMpp, ReferenceZoomMetres, screenHeightPx * ReferenceHeightPercent / 100f);

        /// <summary>The detail coarsened, if needed, so the hole's longest side fits in <see cref="MaxSide"/> pixels.</summary>
        internal static float FitSide(float longestMetres, float mpp) =>
            longestMetres / mpp > MaxSide ? longestMetres / MaxSide : mpp;
    }
}
