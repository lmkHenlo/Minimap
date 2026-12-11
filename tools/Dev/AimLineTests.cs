using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>The watched player's aim line: dashes from their ball the way they aim, to the map's edge.</summary>
    internal static partial class Tests
    {
        private static void AimLineTests()
        {
            // North up, 100 m across shown over 200 x 200 px (2 px a metre), centred on the origin.
            var f = new MapFrame { CentreWorld = Vector2.zero, YawDeg = 0f, MetresAcross = 100f, SizePx = new Vector2(200f, 200f) };
            var buf = new Vector2[64];

            int n = AimLine.Dashes(f, Vector2.zero, 0f, 10f, 5f, buf);
            Check(n == 7, $"dashes every 15 px from the ball to the top edge ({n})");
            Check(Near(buf[0].x, 0f) && Near(buf[0].y, 0f) && Near(buf[1].y, 10f), "the first dash starts at the ball");
            Check(Near(buf[2 * n - 1].y, 100f) && Near(buf[2 * n - 2].y, 90f), "the last dash is cut at the map's edge");

            n = AimLine.Dashes(f, Vector2.zero, 90f, 10f, 5f, buf);
            Check(n == 7 && Near(buf[2 * n - 1].x, 100f) && Near(buf[2 * n - 1].y, 0f), "aiming east goes right on a north-up map");

            var turned = f;
            turned.YawDeg = 90f;
            n = AimLine.Dashes(turned, Vector2.zero, 90f, 10f, 5f, buf);
            Check(n == 7 && Near(buf[2 * n - 1].x, 0f, 0.01f) && Near(buf[2 * n - 1].y, 100f, 0.01f), "aiming the way the map faces goes straight up");

            Check(AimLine.Dashes(f, new Vector2(0f, -80f), 180f, 10f, 5f, buf) == 0, "a ball off the map aiming away draws nothing");
            n = AimLine.Dashes(f, new Vector2(0f, -80f), 0f, 10f, 5f, buf);
            Check(n > 0 && Near(buf[0].y, -100f) && Near(buf[1].y, -90f), "a ball off the map aiming across it starts at the edge, dashes kept in step with the ball");

            var offset = f;
            offset.CentreOffsetY = 40f; // the followed point sits 40 px below the middle
            n = AimLine.Dashes(offset, Vector2.zero, 0f, 10f, 5f, buf);
            Check(n > 0 && Near(buf[0].y, -40f) && Near(buf[2 * n - 1].y, 100f), "the centre offset is respected");

            Check(AimLine.Dashes(f, Vector2.zero, 0f, 10f, 5f, new Vector2[4]) == 2, "never more dashes than the buffer holds");
        }
    }
}
