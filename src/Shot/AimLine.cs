using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// The watched player's aim line: dashes from their ball the way they aim, to the map's edge. Other players'
    /// swing pitch never reaches this game, so it shows the direction only, with no distances.
    /// </summary>
    internal static class AimLine
    {
        internal const float DashPx = 9f;
        internal const float GapPx = 6f;

        /// <summary>
        /// Fills <paramref name="output"/> with dash ends in map pixels (start, end, start, end...) and returns the
        /// number of dashes. The dashes keep step with the ball, so they don't crawl as the line is clipped.
        /// </summary>
        internal static int Dashes(MapFrame frame, Vector2 startWorld, float yawDeg, float dashPx, float gapPx, Vector2[] output)
        {
            if (frame.PixelsPerMetre <= 0f || dashPx <= 0f || output == null || output.Length < 2)
                return 0;
            float rad = yawDeg * Mathf.Deg2Rad;
            Vector2 p0 = frame.WorldToMap(startWorld);
            Vector2 d = frame.WorldToMap(startWorld + new Vector2(Mathf.Sin(rad), Mathf.Cos(rad))) - p0;
            if (d.sqrMagnitude < 1e-8f)
                return 0;
            d.Normalize();

            // Where the ray is inside the map's rectangle.
            Vector2 half = frame.SizePx * 0.5f;
            float enter = 0f, exit = float.MaxValue;
            if (!Slab(p0.x, d.x, half.x, ref enter, ref exit) || !Slab(p0.y, d.y, half.y, ref enter, ref exit) || exit <= enter)
                return 0;

            float period = dashPx + Mathf.Max(0f, gapPx);
            int count = 0, capacity = output.Length / 2;
            for (float s = Mathf.Floor(enter / period) * period; s < exit && count < capacity; s += period)
            {
                float a = Mathf.Max(s, enter), b = Mathf.Min(s + dashPx, exit);
                if (b <= a)
                    continue;
                output[2 * count] = p0 + d * a;
                output[2 * count + 1] = p0 + d * b;
                count++;
            }
            return count;
        }

        /// <summary>Narrows [enter, exit] to where p + t d lies within [-half, half] on one axis; false when it never does.</summary>
        private static bool Slab(float p, float d, float half, ref float enter, ref float exit)
        {
            if (Mathf.Abs(d) < 1e-6f)
                return p >= -half && p <= half;
            float t1 = (-half - p) / d, t2 = (half - p) / d;
            if (t1 > t2)
                (t1, t2) = (t2, t1);
            enter = Mathf.Max(enter, t1);
            exit = Mathf.Min(exit, t2);
            return true;
        }
    }
}
