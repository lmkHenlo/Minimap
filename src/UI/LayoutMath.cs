using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Where the minimap sits. The anchor is its bottom-left corner as a fraction of the screen; its height is a
    /// percentage of the screen height and its width follows from the aspect. Everything is kept on screen.
    /// </summary>
    internal static class LayoutMath
    {
        internal const float DefaultHeightPercent = 22f;
        internal const float MinHeightPercent = 10f;
        internal const float MaxHeightPercent = 60f;
        private const float EdgeSnapPixels = 12f;
        private const float Grid = 0.01f;

        /// <summary>Whether <paramref name="map"/>, with this much room around it, lies over <paramref name="other"/>.</summary>
        internal static bool Touch(Rect map, Rect other, float room) =>
            map.xMin - room < other.xMax && map.xMax + room > other.xMin && map.yMin - room < other.yMax && map.yMax + room > other.yMin;

        /// <summary>
        /// The fresh-install spot: the middle of the left edge, between the game's progress bar (top-left) and its
        /// control prompts (bottom-left), and left of the swing power meter.
        /// </summary>
        internal static Vector2 Reset() => new Vector2(0.02f, 0.32f);

        internal static Vector2 Size(float heightPercent, float aspect, Vector2 screen)
        {
            float h = screen.y * Mathf.Clamp(heightPercent, MinHeightPercent, MaxHeightPercent) / 100f;
            float w = h * aspect;
            if (w > screen.x)
            {
                w = screen.x;
                h = w / aspect;
            }
            return new Vector2(w, h);
        }

        /// <summary>The minimap's rectangle in screen (canvas) units, pulled back on screen if it would hang off.</summary>
        internal static Rect ToScreen(Vector2 anchor, float heightPercent, float aspect, Vector2 screen)
        {
            Vector2 size = Size(heightPercent, aspect, screen);
            float x = Mathf.Clamp(anchor.x * screen.x, 0f, screen.x - size.x);
            float y = Mathf.Clamp(anchor.y * screen.y, 0f, screen.y - size.y);
            return new Rect(x, y, size.x, size.y);
        }

        /// <summary>The anchor after dragging by <paramref name="deltaPx"/>, clamped so the minimap stays fully on screen.</summary>
        internal static Vector2 Drag(Vector2 anchor, Vector2 deltaPx, float heightPercent, float aspect, Vector2 screen)
        {
            Vector2 size = Size(heightPercent, aspect, screen);
            float x = Mathf.Clamp(anchor.x + deltaPx.x / screen.x, 0f, 1f - size.x / screen.x);
            float y = Mathf.Clamp(anchor.y + deltaPx.y / screen.y, 0f, 1f - size.y / screen.y);
            return new Vector2(x, y);
        }

        /// <summary>Snaps to a screen edge within 12 px, otherwise to a 1% grid.</summary>
        internal static Vector2 Snap(Vector2 anchor, Rect rect, Vector2 screen)
        {
            float maxX = 1f - rect.width / screen.x, maxY = 1f - rect.height / screen.y;
            float x, y;
            if (rect.xMin <= EdgeSnapPixels) x = 0f;
            else if (screen.x - rect.xMax <= EdgeSnapPixels) x = maxX;
            else x = Mathf.Clamp(Mathf.Round(anchor.x / Grid) * Grid, 0f, maxX);
            if (rect.yMin <= EdgeSnapPixels) y = 0f;
            else if (screen.y - rect.yMax <= EdgeSnapPixels) y = maxY;
            else y = Mathf.Clamp(Mathf.Round(anchor.y / Grid) * Grid, 0f, maxY);
            return new Vector2(x, y);
        }

        /// <summary>The height after dragging a corner up by <paramref name="deltaPx"/>, kept between 10% and 60%.</summary>
        internal static float Resize(float heightPercent, float deltaPx, Vector2 screen) =>
            Mathf.Clamp(heightPercent + deltaPx / screen.y * 100f, MinHeightPercent, MaxHeightPercent);
    }
}
