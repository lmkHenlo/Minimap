using System;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>The minimap's sprites, drawn in code once (no asset bundle). All white, so they can be tinted.</summary>
    internal static class Sprites
    {
        internal static Sprite Arrow { get; private set; }
        internal static Sprite Dot { get; private set; }
        internal static Sprite Ring { get; private set; }
        internal static Sprite Flag { get; private set; }
        /// <summary>An item box: a rounded square with a band across it, like a wrapped box.</summary>
        internal static Sprite ItemBox { get; private set; }
        /// <summary>A checkpoint: a diamond.</summary>
        internal static Sprite Diamond { get; private set; }
        /// <summary>A jump pad: a round pad with a chevron pointing up (rotated to the launch direction).</summary>
        internal static Sprite JumpPad { get; private set; }
        /// <summary>A jump pad that launches straight up: a round pad with a ring.</summary>
        internal static Sprite JumpPadUp { get; private set; }
        internal static Sprite Rounded { get; private set; }
        /// <summary>The outline of <see cref="Rounded"/>, 3 px wide, for 9-slicing.</summary>
        internal static Sprite RoundedOutline { get; private set; }
        internal static Font Font { get; private set; }

        private static readonly Color32 Outline = new Color32(20, 20, 24, 255);

        internal static void Create()
        {
            if (Arrow != null)
                return;
            Arrow = Make(64, ArrowPixel);
            Dot = Make(32, (x, y) => Disc(x, y, 16f, 13f, 2.5f));
            Ring = Make(32, RingPixel);
            Flag = Make(48, FlagPixel);
            ItemBox = Make(32, ItemBoxPixel);
            Diamond = Make(32, DiamondPixel);
            JumpPad = Make(32, JumpPadPixel);
            JumpPadUp = Make(32, JumpPadUpPixel);
            Rounded = MakeRounded(64, 16f);
            RoundedOutline = MakeRounded(64, 3f, 3f); // square corners, to match the map's edge
            Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        /// <summary>A GTA-style arrowhead pointing up: white with a dark outline.</summary>
        private static Color32 ArrowPixel(float x, float y)
        {
            Vector2 p = new Vector2(x, y);
            Vector2 tip = new Vector2(32f, 60f), left = new Vector2(8f, 6f), notch = new Vector2(32f, 20f), right = new Vector2(56f, 6f);
            bool inside = InTriangle(p, tip, left, notch) || InTriangle(p, tip, notch, right);
            float edge = Mathf.Min(Mathf.Min(SegDist(p, tip, left), SegDist(p, left, notch)), Mathf.Min(SegDist(p, notch, right), SegDist(p, right, tip)));
            if (inside)
                return edge < 4f ? Outline : new Color32(255, 255, 255, 255);
            return edge < 1.5f ? Outline : new Color32(0, 0, 0, 0);
        }

        private static Color32 Disc(float x, float y, float centre, float radius, float outline)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(centre, centre));
            if (d <= radius) return new Color32(255, 255, 255, 255);
            if (d <= radius + outline) return Outline;
            return new Color32(0, 0, 0, 0);
        }

        private static Color32 RingPixel(float x, float y)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(16f, 16f));
            return d >= 11.5f && d <= 15f ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
        }

        /// <summary>A round blip with a pennant cut out: tinted yellow it reads as the flag.</summary>
        private static Color32 FlagPixel(float x, float y)
        {
            Vector2 p = new Vector2(x, y);
            float d = Vector2.Distance(p, new Vector2(24f, 24f));
            if (d > 22.5f) return new Color32(0, 0, 0, 0);
            if (d > 20f) return Outline;
            bool pole = x >= 17f && x <= 20f && y >= 10f && y <= 38f;
            bool pennant = InTriangle(p, new Vector2(20f, 38f), new Vector2(20f, 26f), new Vector2(34f, 32f));
            return pole || pennant ? Outline : new Color32(255, 255, 255, 255);
        }

        private static Color32 ItemBoxPixel(float x, float y)
        {
            float dx = Mathf.Abs(x - 16f), dy = Mathf.Abs(y - 16f);
            // Rounded square: distance outside a 7.5 px core, corners of radius 3.
            float qx = Mathf.Max(dx - 8f, 0f), qy = Mathf.Max(dy - 8f, 0f);
            float d = Mathf.Sqrt(qx * qx + qy * qy) + Mathf.Min(Mathf.Max(dx - 8f, dy - 8f), 0f) - 3f;
            if (d > 2.5f) return new Color32(0, 0, 0, 0);
            if (d > 0f) return Outline;
            bool band = dx < 1.3f || dy < 1.3f; // the ribbon across the box
            return band ? Outline : new Color32(255, 255, 255, 255);
        }

        private static Color32 DiamondPixel(float x, float y)
        {
            float d = Mathf.Abs(x - 16f) + Mathf.Abs(y - 16f);
            if (d <= 10.5f) return new Color32(255, 255, 255, 255);
            if (d <= 14f) return Outline;
            return new Color32(0, 0, 0, 0);
        }

        private static Color32 JumpPadPixel(float x, float y)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(16f, 16f));
            if (d > 14f) return new Color32(0, 0, 0, 0);
            if (d > 11.5f) return Outline;
            // A chevron pointing up: two strokes from the sides up to the tip.
            Vector2 p = new Vector2(x, y);
            float chevron = Mathf.Min(SegDist(p, new Vector2(9f, 12f), new Vector2(16f, 20f)), SegDist(p, new Vector2(23f, 12f), new Vector2(16f, 20f)));
            return chevron < 2f ? Outline : new Color32(255, 255, 255, 255);
        }

        private static Color32 JumpPadUpPixel(float x, float y)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(16f, 16f));
            if (d > 14f) return new Color32(0, 0, 0, 0);
            if (d > 11.5f) return Outline;
            return d > 4.5f && d < 7.5f ? Outline : new Color32(255, 255, 255, 255);
        }

        private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        private static float Cross(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);

        private static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Draws a sprite with 4x4 supersampling for smooth edges.</summary>
        private static Sprite Make(int size, Func<float, float, Color32> pixel)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (int sy = 0; sy < 4; sy++)
                for (int sx = 0; sx < 4; sx++)
                {
                    Color32 c = pixel(x + (sx + 0.5f) / 4f, y + (sy + 0.5f) / 4f);
                    r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                }
                pixels[y * size + x] = a == 0 ? new Color32(0, 0, 0, 0)
                    : new Color32((byte)(r / a), (byte)(g / a), (byte)(b / a), (byte)(a / 16));
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>
        /// How much of pixel (x, y) a rounded square of <paramref name="size"/> covers; with <paramref name="outline"/>
        /// above 0, only its rim that wide (the inside is empty).
        /// </summary>
        internal static float Coverage(int x, int y, int size, float radius, float outline)
        {
            var p = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f);
            float half = size * 0.5f;
            float cover = Mathf.Clamp01(0.5f - RoundedBoxDistance(p, half, radius));
            if (outline > 0f)
                cover *= Mathf.Clamp01(0.5f + RoundedBoxDistance(p, half - outline, Mathf.Max(radius - outline, 0f)));
            return cover;
        }

        /// <summary>Signed distance from <paramref name="p"/> (from the centre) to a rounded square's edge; negative inside.</summary>
        private static float RoundedBoxDistance(Vector2 p, float half, float radius)
        {
            float qx = Mathf.Abs(p.x) - (half - radius), qy = Mathf.Abs(p.y) - (half - radius);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        /// <summary>A white rounded rectangle for 9-slicing; with <paramref name="outline"/> above 0, only its rim that wide.</summary>
        private static Sprite MakeRounded(int size, float radius, float outline = 0f)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                byte alpha = (byte)(Coverage(x, y, size, radius, outline) * 255f);
                pixels[y * size + x] = new Color32(255, 255, 255, alpha);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            float border = Mathf.Max(radius, outline) + 1f; // the rim and corners stay in the unstretched border
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                                 new Vector4(border, border, border, border));
        }
    }
}
