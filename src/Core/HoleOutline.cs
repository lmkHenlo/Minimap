using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Takes long thin tails off a hole's outline. A few holes have one reaching hundreds of metres from where anything
    /// is played, and the map would be drawn small to fit it in.
    /// </summary>
    internal static class HoleOutline
    {
        /// <summary>A tail is this narrow where it is cut, and on the whole.</summary>
        internal const float TailWidth = 20f;
        /// <summary>Anything shorter is left.</summary>
        internal const float TailLength = 60f;
        /// <summary>A tail is cut only if the outline then takes up at most this much of the area it took up before.</summary>
        internal const float MustShrinkTo = 0.9f;
        private const float Step = 3f;
        private const int MostTails = 8, MostPoints = 4000;

        /// <summary>The outline without its tails; the very one given when there are none. <paramref name="keep"/>: places
        /// (the cup, the tee) never cut off.</summary>
        internal static IReadOnlyList<Vector2> WithoutTails(IReadOnlyList<Vector2> outline, IReadOnlyList<Vector2> keep)
        {
            List<Vector2> points = Resampled(outline);
            if (points.Count < 8 || points.Count > MostPoints)
                return outline;
            bool cut = false;
            for (int n = 0; n < MostTails && CutLongest(ref points, outline, keep); n++)
                cut = true;
            if (!cut)
                return outline;
            points.Add(points[0]);
            return points;
        }

        /// <summary>The same outline with no two points further apart than the step, and not closed by a repeated point.</summary>
        private static List<Vector2> Resampled(IReadOnlyList<Vector2> outline)
        {
            int count = outline.Count;
            if (count > 1 && (outline[0] - outline[count - 1]).sqrMagnitude < 1e-6f)
                count--;
            var points = new List<Vector2>(count);
            for (int i = 0; i < count; i++)
            {
                Vector2 a = outline[i], b = outline[(i + 1) % count];
                int parts = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / Step));
                for (int k = 0; k < parts && points.Count <= MostPoints; k++)
                    points.Add(Vector2.Lerp(a, b, k / (float)parts));
            }
            return points;
        }

        private static bool CutLongest(ref List<Vector2> points, IReadOnlyList<Vector2> outline, IReadOnlyList<Vector2> keep)
        {
            int n = points.Count;
            // Lengths along the outline and areas swept, summed from the first point on, so any stretch is a subtraction.
            var along = new float[n + 1];
            var swept = new double[n + 1];
            for (int i = 0; i < n; i++)
            {
                Vector2 a = points[i], b = points[(i + 1) % n];
                along[i + 1] = along[i] + (b - a).magnitude;
                swept[i + 1] = swept[i] + Cross(a, b);
            }
            float round = along[n], size = Size(points, 0, n);
            double all = System.Math.Abs(swept[n]) / 2;
            float longest = 2f * TailLength;
            List<Vector2> best = null;
            for (int i = 0; i < n; i++)
            {
                for (int j = i + 1; j < n; j++)
                {
                    float apart = (points[j] - points[i]).magnitude;
                    if (apart > TailWidth)
                    {
                        // No point before this one can be near enough.
                        j += Mathf.Max(0, (int)((apart - TailWidth) / Step) - 1);
                        continue;
                    }
                    float length = along[j] - along[i];
                    double area = System.Math.Abs(swept[j] - swept[i] + Cross(points[j], points[i])) / 2;
                    bool between = length <= round / 2f;
                    if (!between)
                    {
                        length = round - length;
                        area = all - area;
                    }
                    if (length <= longest || area > TailWidth * length / 2)
                        continue;
                    int from = between ? j : i, count = between ? n - (j - i) + 1 : j - i + 1;
                    if (Size(points, from, count) > size * MustShrinkTo)
                        continue;
                    List<Vector2> left = Part(points, from, count);
                    if (!Keeps(left, outline, keep))
                        continue;
                    longest = length;
                    best = left;
                }
            }
            if (best == null)
                return false;
            points = best;
            return true;
        }

        private static List<Vector2> Part(List<Vector2> points, int from, int count)
        {
            var part = new List<Vector2>(count + 1);
            for (int k = 0; k < count; k++)
                part.Add(points[(from + k) % points.Count]);
            return part;
        }

        /// <summary>The area of the upright rectangle around some of the points.</summary>
        private static float Size(List<Vector2> points, int from, int count)
        {
            Vector2 min = points[from % points.Count], max = min;
            for (int k = 1; k < count; k++)
            {
                Vector2 p = points[(from + k) % points.Count];
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            return (max.x - min.x) * (max.y - min.y);
        }

        private static bool Keeps(List<Vector2> left, IReadOnlyList<Vector2> outline, IReadOnlyList<Vector2> keep)
        {
            if (keep != null)
                foreach (Vector2 p in keep)
                    if (Inside(p, outline) && !Inside(p, left))
                        return false;
            return true;
        }

        internal static bool Inside(Vector2 p, IReadOnlyList<Vector2> outline)
        {
            bool inside = false;
            for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
            {
                Vector2 a = outline[i], b = outline[j];
                if (a.y > p.y != b.y > p.y && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        private static double Cross(Vector2 a, Vector2 b) => (double)a.x * b.y - (double)a.y * b.x;
    }
}
