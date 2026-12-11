using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>Fits a part of the game's wind badge into the strip's smaller badge, keeping its size and place.</summary>
    internal static class BadgeLayout
    {
        /// <summary>
        /// <paramref name="part"/> and <paramref name="background"/> are in the background's local units; the result is
        /// the part's size and its offset from the middle of a badge <paramref name="size"/> wide.
        /// </summary>
        internal static void Fit(Rect part, Rect background, float size, out Vector2 sizeDelta, out Vector2 offset)
        {
            float extent = Mathf.Max(background.width, background.height);
            if (extent <= 0f)
            {
                sizeDelta = new Vector2(size, size);
                offset = Vector2.zero;
                return;
            }
            float scale = size / extent;
            sizeDelta = part.size * scale;
            offset = (part.center - background.center) * scale;
        }
    }
}
