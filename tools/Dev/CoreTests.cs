using System;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>World-to-map transform, distance text and rim clamping.</summary>
    internal static partial class Tests
    {
        private static void CoreTests()
        {
            var frame = new MapFrame { CentreWorld = new Vector2(100f, 200f), YawDeg = 0f, MetresAcross = 100f, SizePx = new Vector2(400f, 300f), CentreOffsetY = 0f };
            float ppm = 300f / 100f;

            Vector2 north = frame.WorldToMap(new Vector2(100f, 210f));
            Check(Near(north.x, 0f) && Near(north.y, 10f * ppm), $"north-up: 10 m along +Z maps straight up ({north})");

            frame.YawDeg = 90f;
            Vector2 east = frame.WorldToMap(new Vector2(110f, 200f));
            Check(Near(east.x, 0f) && Near(east.y, 10f * ppm), $"facing +X: 10 m along +X maps straight up ({east})");
            Vector2 zWhenFacingX = frame.WorldToMap(new Vector2(100f, 210f));
            Check(zWhenFacingX.x < -1f && Near(zWhenFacingX.y, 0f), $"facing +X: +Z is to the left ({zWhenFacingX})");

            var rng = new System.Random(7);
            bool roundTrips = true;
            for (int i = 0; i < 20; i++)
            {
                var f = new MapFrame
                {
                    CentreWorld = new Vector2((float)rng.NextDouble() * 500f, (float)rng.NextDouble() * 500f),
                    YawDeg = (float)rng.NextDouble() * 720f - 360f,
                    MetresAcross = 60f + (float)rng.NextDouble() * 500f,
                    SizePx = new Vector2(320f, 240f),
                    CentreOffsetY = 48f,
                };
                var p = new Vector2((float)rng.NextDouble() * 500f, (float)rng.NextDouble() * 500f);
                Vector2 back = f.MapToWorld(f.WorldToMap(p));
                if (!Near(back.x, p.x) || !Near(back.y, p.y)) roundTrips = false;
            }
            Check(roundTrips, "MapToWorld undoes WorldToMap");

            frame.CentreOffsetY = 60f;
            Vector2 self = frame.WorldToMap(frame.CentreWorld);
            Check(Near(self.x, 0f) && Near(self.y, -60f), $"the player sits CentreOffsetY below the centre ({self})");

            Check(Near(MapFrame.FitMetres(160f, 50f, 0.2f), 160f), "a short shot keeps the base zoom");
            Check(MapFrame.FitMetres(160f, 300f, 0.2f) > 300f, "a long shot zooms out past its length");

            Check(Units.Format(353f, DistanceUnit.Metres) == "353 m", "353 m");
            Check(Units.Format(353f, DistanceUnit.Yards) == "386 yd", $"353 m is 386 yd ({Units.Format(353f, DistanceUnit.Yards)})");
            Check(Units.Format(9.46f, DistanceUnit.Metres) == "9.5 m", "one decimal under 10");
            Check(Units.Format(0f, DistanceUnit.Metres) == "0.0 m", "zero");

            var half = new Vector2(100f, 80f);
            Check(!EdgeClamp.Clamp(new Vector2(10f, 10f), half, 8f, out _, out _), "an inside point is not clamped");
            bool clamped = EdgeClamp.Clamp(new Vector2(1000f, 1000f), half, 8f, out Vector2 rim, out float angle);
            Check(clamped && Near(angle, 45f), $"a far up-right point points up-right ({angle})");
            Check(Mathf.Abs(rim.x) <= half.x && Mathf.Abs(rim.y) <= half.y && (Near(rim.x, 92f) || Near(rim.y, 72f)), $"and lands on the inset rim ({rim})");
            EdgeClamp.Clamp(new Vector2(-5000f, 30f), half, 8f, out Vector2 left, out _);
            Check(Near(left.x, -92f) && Mathf.Abs(left.y) < 1f, $"a far left point lands on the left rim ({left})");
        }
    }
}
