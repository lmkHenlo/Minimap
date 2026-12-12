using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>Where the full map (held, or tapped open) looks and how big its panel is (canvas units).</summary>
    internal struct FullMapView
    {
        internal Vector2 CentreWorld;
        /// <summary>The direction shown as up: from the tee to the pin (Unity yaw), or north without a tee.</summary>
        internal float YawDeg;
        internal float MetresAcross;
        internal Vector2 PanelSize;
    }

    /// <summary>Where the full map's panel sits across the screen.</summary>
    internal enum FullMapPosition
    {
        Left,
        Centre,
        Right,
    }

    /// <summary>Fits the whole hole into a large panel, turned so the tee sits straight below the pin.</summary>
    internal static class FullMap
    {
        internal const float MaxHeightFraction = 0.88f;
        internal const float MaxWidthFraction = 0.92f;
        private const float MarginFraction = 0.04f;
        private const float MinMetres = 20f;
        /// <summary>Gap between the panel and the screen's side when it sits on the left or right (as for the minimap).</summary>
        private const float SideMarginFraction = 0.02f;

        /// <summary>The panel's rectangle in canvas units from the bottom-left: centred top to bottom, across as <paramref name="position"/> says.</summary>
        internal static Rect PanelRect(Vector2 panel, Vector2 canvas, FullMapPosition position)
        {
            float margin = SideMarginFraction * canvas.x;
            float x = position == FullMapPosition.Left ? margin
                    : position == FullMapPosition.Right ? canvas.x - margin - panel.x
                    : 0.5f * (canvas.x - panel.x);
            x = Mathf.Clamp(x, 0f, Mathf.Max(0f, canvas.x - panel.x));
            return new Rect(new Vector2(x, 0.5f * (canvas.y - panel.y)), panel);
        }

        internal static FullMapView Fit(Vector2? tee, Vector2 cup, IReadOnlyList<IReadOnlyList<Vector2>> polygons, Rect mapRect, Vector2 canvas)
        {
            float yaw = 0f;
            if (tee.HasValue && (cup - tee.Value).sqrMagnitude > 1f)
                yaw = Mathf.Atan2(cup.x - tee.Value.x, cup.y - tee.Value.y) * Mathf.Rad2Deg;
            float rad = yaw * Mathf.Deg2Rad, s = Mathf.Sin(rad), c = Mathf.Cos(rad);

            // The extent in the turned frame (right, ahead) of the playable area, else the map, plus tee and pin.
            float minR = float.MaxValue, maxR = float.MinValue, minA = float.MaxValue, maxA = float.MinValue;
            void Add(Vector2 p)
            {
                float r = p.x * c - p.y * s, a = p.x * s + p.y * c;
                if (r < minR) minR = r;
                if (r > maxR) maxR = r;
                if (a < minA) minA = a;
                if (a > maxA) maxA = a;
            }
            bool any = false;
            if (polygons != null)
                foreach (IReadOnlyList<Vector2> poly in polygons)
                    for (int i = 0; i < poly.Count; i++)
                    {
                        Add(poly[i]);
                        any = true;
                    }
            if (!any && mapRect.width > 0f && mapRect.height > 0f)
            {
                Add(mapRect.min);
                Add(mapRect.max);
                Add(new Vector2(mapRect.xMin, mapRect.yMax));
                Add(new Vector2(mapRect.xMax, mapRect.yMin));
            }
            Add(cup);
            if (tee.HasValue)
                Add(tee.Value);

            float width = Mathf.Max(MinMetres, (maxR - minR) * (1f + 2f * MarginFraction));
            float height = Mathf.Max(MinMetres, (maxA - minA) * (1f + 2f * MarginFraction));
            float midR = 0.5f * (minR + maxR), midA = 0.5f * (minA + maxA);

            float maxH = MaxHeightFraction * canvas.y, maxW = MaxWidthFraction * canvas.x;
            float aspect = width / height;
            Vector2 panel = aspect * maxH <= maxW ? new Vector2(aspect * maxH, maxH) : new Vector2(maxW, maxW / aspect);
            return new FullMapView
            {
                CentreWorld = new Vector2(midR * c + midA * s, -midR * s + midA * c),
                YawDeg = yaw,
                MetresAcross = height,
                PanelSize = panel,
            };
        }

        /// <summary>
        /// <paramref name="fit"/> zoomed in <paramref name="zoom"/> times toward <paramref name="focusWorld"/> (you, or the
        /// player you watch), moved only as far as keeps the view inside the fitted one. The panel and turn stay.
        /// </summary>
        internal static FullMapView Zoomed(FullMapView fit, float zoom, Vector2 focusWorld)
        {
            if (zoom <= 1f || fit.PanelSize.y <= 0f)
                return fit;
            float rad = fit.YawDeg * Mathf.Deg2Rad, s = Mathf.Sin(rad), c = Mathf.Cos(rad);
            float fitH = fit.MetresAcross, fitW = fitH * fit.PanelSize.x / fit.PanelSize.y;
            float h = fitH / zoom, w = fitW / zoom;
            // The focus relative to the fitted centre, in the turned frame (right, ahead).
            Vector2 d = focusWorld - fit.CentreWorld;
            float r = Mathf.Clamp(d.x * c - d.y * s, -0.5f * (fitW - w), 0.5f * (fitW - w));
            float a = Mathf.Clamp(d.x * s + d.y * c, -0.5f * (fitH - h), 0.5f * (fitH - h));
            fit.CentreWorld += new Vector2(r * c + a * s, -r * s + a * c);
            fit.MetresAcross = h;
            return fit;
        }
    }
}
