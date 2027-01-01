using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Moving, snapping and resizing the minimap, and keeping it on screen.</summary>
    internal static partial class Tests
    {
        private static bool OnScreen(Rect r, Vector2 screen) =>
            r.xMin >= -0.01f && r.yMin >= -0.01f && r.xMax <= screen.x + 0.01f && r.yMax <= screen.y + 0.01f;

        private static void LayoutTests()
        {
            var screen = new Vector2(2560f, 1440f);

            // DragClampsOnScreen
            Vector2 a = new Vector2(0.5f, 0.5f);
            foreach (Vector2 delta in new[] { new Vector2(-10000f, 0f), new Vector2(10000f, 0f), new Vector2(0f, -10000f), new Vector2(0f, 10000f), new Vector2(9000f, 9000f) })
            {
                Vector2 moved = LayoutMath.Drag(a, delta, 22f, 1.3333f, screen);
                Check(OnScreen(LayoutMath.ToScreen(moved, 22f, 1.3333f, screen), screen), $"dragging by {delta} keeps it on screen");
            }
            // The game's quick chat at 1080p, and the minimap (with the line under it) where it starts and elsewhere.
            var chat = new Rect(48f, 144f, 413f, 376f);
            Check(LayoutMath.Touch(new Rect(38f, 346f, 317f, 238f), chat, 30f), "the minimap in its default place is in the quick chat's way");
            Check(!LayoutMath.Touch(new Rect(38f, 760f, 317f, 238f), chat, 30f) && !LayoutMath.Touch(new Rect(1500f, 346f, 317f, 238f), chat, 30f), "above it or on the other side it is not");
            Check(LayoutMath.Touch(new Rect(38f, 540f, 317f, 238f), chat, 30f) && !LayoutMath.Touch(new Rect(38f, 560f, 317f, 238f), chat, 30f), "the line under the map counts too");

            Vector2 small = LayoutMath.Drag(a, new Vector2(256f, 144f), 22f, 1.3333f, screen);
            Check(Near(small.x, 0.6f) && Near(small.y, 0.6f), "a small drag moves by the dragged fraction");

            // SnapToEdge
            Rect r8 = LayoutMath.ToScreen(new Vector2(8f / 2560f, 0.3f), 22f, 1.3333f, screen);
            Check(Near(LayoutMath.Snap(new Vector2(8f / 2560f, 0.3f), r8, screen).x, 0f), "8 px from the left edge snaps to it");
            Rect r20 = LayoutMath.ToScreen(new Vector2(20f / 2560f, 0.3f), 22f, 1.3333f, screen);
            Check(LayoutMath.Snap(new Vector2(20f / 2560f, 0.3f), r20, screen).x > 0f, "20 px away does not");
            Vector2 grid = LayoutMath.Snap(new Vector2(0.4234f, 0.3071f), LayoutMath.ToScreen(new Vector2(0.4234f, 0.3071f), 22f, 1.3333f, screen), screen);
            Check(Near(grid.x, 0.42f) && Near(grid.y, 0.31f), $"elsewhere it snaps to a 1% grid ({grid})");
            float rightEdgeX = 1f - LayoutMath.ToScreen(Vector2.zero, 22f, 1.3333f, screen).width / screen.x;
            Vector2 nearRight = new Vector2(rightEdgeX - 5f / 2560f, 0.3f);
            Check(Near(LayoutMath.Snap(nearRight, LayoutMath.ToScreen(nearRight, 22f, 1.3333f, screen), screen).x, rightEdgeX), "near the right edge it snaps flush right");

            // ResizeClamps
            Check(Near(LayoutMath.Resize(22f, -5000f, screen), 10f), "shrinking stops at 10%");
            Check(Near(LayoutMath.Resize(22f, 5000f, screen), 60f), "growing stops at 60%");
            Check(Near(LayoutMath.Resize(22f, 144f, screen), 32f), "144 px taller at 1440 high is 10% more");

            // LayoutStaysOnScreenAfterResize (Review Focus 3)
            var anchor = new Vector2(0.7f, 0.6f);
            Rect big = LayoutMath.ToScreen(anchor, 22f, 1.3333f, screen);
            Check(OnScreen(big, screen), "valid at 2560 x 1440");
            foreach (Vector2 other in new[] { new Vector2(1280f, 720f), new Vector2(3440f, 1440f) })
            {
                Rect moved = LayoutMath.ToScreen(anchor, 22f, 1.3333f, other);
                Check(OnScreen(moved, other), $"still on screen at {other.x} x {other.y}");
                Check(Near(moved.xMin / other.x, 0.7f) && Near(moved.yMin / other.y, 0.6f), $"and in the same place at {other.x} x {other.y}");
            }
            Rect squeezed = LayoutMath.ToScreen(new Vector2(0.95f, 0.95f), 60f, 2f, new Vector2(1000f, 1000f));
            Check(OnScreen(squeezed, new Vector2(1000f, 1000f)), "a layout too big for a small screen is pulled back on screen");

            // ResetRestoresDefaults
            Check(LayoutMath.Reset() == new Vector2(0.02f, 0.32f) && Near(LayoutMath.DefaultHeightPercent, 22f), "reset puts it back at the middle of the left edge at 22%");
        }
    }
}
