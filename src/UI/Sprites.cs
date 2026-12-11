using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>The icons drawn from the chosen icon sheet (see <see cref="Sprites.IconPixel"/>).</summary>
    internal enum Icon { You, Player, Flag, Tee, Crate, JumpPad, JumpPadUp, WindDisc, WindArrow, WindArrowOutline }

    /// <summary>The minimap's sprites, drawn in code once (no asset bundle). White with black outlines, so they can be tinted.</summary>
    internal static class Sprites
    {
        /// <summary>You: a notched arrowhead pointing up. Also the edge pointer and the wind arrow.</summary>
        internal static Sprite Arrow { get; private set; }
        /// <summary>Other players: a triangle pointing up.</summary>
        internal static Sprite Player { get; private set; }
        internal static Sprite Dot { get; private set; }
        internal static Sprite Ring { get; private set; }
        /// <summary>The hole: a disc with a flag on it.</summary>
        internal static Sprite Flag { get; private set; }
        /// <summary>The tee: a tee peg.</summary>
        internal static Sprite Tee { get; private set; }
        /// <summary>An item box: a crate seen from above a corner, its right face shaded.</summary>
        internal static Sprite ItemBox { get; private set; }
        /// <summary>A checkpoint: a diamond.</summary>
        internal static Sprite Diamond { get; private set; }
        /// <summary>A jump pad: the game's five-sided plate, pointed and chevroned up (rotated to the launch direction).</summary>
        internal static Sprite JumpPad { get; private set; }
        /// <summary>A jump pad that launches straight up: a rounded square plate with a ring.</summary>
        internal static Sprite JumpPadUp { get; private set; }
        /// <summary>The wind badge drawn in code, for when the game's own badge can't be borrowed: a disc...</summary>
        internal static Sprite WindDisc { get; private set; }
        /// <summary>...a block arrow pointing up...</summary>
        internal static Sprite WindArrow { get; private set; }
        /// <summary>...and the arrow's outline, drawn behind it.</summary>
        internal static Sprite WindArrowOutline { get; private set; }
        internal static Sprite Rounded { get; private set; }
        /// <summary>The outline of <see cref="Rounded"/>, 3 px wide, for 9-slicing.</summary>
        internal static Sprite RoundedOutline { get; private set; }
        internal static Font Font { get; private set; }

        private static readonly Color32 Outline = new Color32(20, 20, 24, 255);
        private static readonly Color32 White = new Color32(255, 255, 255, 255);
        private static readonly Color32 Clear = new Color32(0, 0, 0, 0);
        /// <summary>The crate's right face: 72% grey, so it reads as a shaded side of whatever colour the box is.</summary>
        private static readonly Color32 Shade = new Color32(184, 184, 184, 255);

        internal static void Create()
        {
            if (Arrow != null)
                return;
            Arrow = MakeIcon(Icon.You);
            Player = MakeIcon(Icon.Player);
            Dot = Make(32, (x, y) => Disc(x, y, 16f, 13f, 2.5f));
            Ring = Make(32, RingPixel);
            Flag = MakeIcon(Icon.Flag);
            Tee = MakeIcon(Icon.Tee);
            ItemBox = MakeIcon(Icon.Crate);
            Diamond = Make(32, DiamondPixel);
            JumpPad = MakeIcon(Icon.JumpPad);
            JumpPadUp = MakeIcon(Icon.JumpPadUp);
            WindDisc = MakeIcon(Icon.WindDisc);
            WindArrow = MakeIcon(Icon.WindArrow);
            WindArrowOutline = MakeIcon(Icon.WindArrowOutline);
            Rounded = MakeRounded(64, 16f);
            RoundedOutline = MakeRounded(64, 3f, 3f); // square corners, to match the map's edge
            Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            DrawIconsInBackground();
        }

        // The icon sheet's shapes, in its units: x right, y down, the sprite spans -1.2..1.2.
        private const float Rim = 0.1f; // half the sheet's 0.2 outline, which sits on the shape's edge
        private static readonly Vector2[] YouShape = { new Vector2(0f, -0.92f), new Vector2(0.72f, 0.82f), new Vector2(0f, 0.42f), new Vector2(-0.72f, 0.82f) };
        private static readonly Vector2[] PlayerShape = { new Vector2(0f, -0.8f), new Vector2(0.62f, 0.7f), new Vector2(-0.62f, 0.7f) };
        private static readonly Vector2[] TeeShape =
        {
            new Vector2(-0.72f, -0.72f), new Vector2(0.72f, -0.72f), new Vector2(0.72f, -0.48f), new Vector2(0.16f, -0.38f),
            new Vector2(0.05f, 0.92f), new Vector2(-0.05f, 0.92f), new Vector2(-0.16f, -0.38f), new Vector2(-0.72f, -0.48f),
        };
        private static readonly Vector2[] CrateShape =
        {
            new Vector2(0f, -0.92f), new Vector2(0.8f, -0.5f), new Vector2(0.8f, 0.5f), new Vector2(0f, 0.92f), new Vector2(-0.8f, 0.5f), new Vector2(-0.8f, -0.5f),
        };
        private static readonly Vector2[] WindArrowShape =
        {
            new Vector2(0f, -0.8f), new Vector2(0.62f, -0.05f), new Vector2(0.26f, -0.05f), new Vector2(0.26f, 0.75f),
            new Vector2(-0.26f, 0.75f), new Vector2(-0.26f, -0.05f), new Vector2(-0.62f, -0.05f),
        };
        private static readonly Vector2[] PadShape = PadOutline(1f);
        private static readonly Vector2[] PadInner = PadOutline(0.83f);
        private static readonly Vector2[] CrateRight = { new Vector2(0.8f, -0.5f), new Vector2(0f, -0.08f), new Vector2(0f, 0.92f), new Vector2(0.8f, 0.5f) };

        /// <summary>The colour of <paramref name="icon"/> at (<paramref name="x"/>, <paramref name="y"/>) in the sheet's units.</summary>
        internal static Color32 IconPixel(Icon icon, float x, float y)
        {
            var p = new Vector2(x, y);
            float d = p.magnitude;
            switch (icon)
            {
                case Icon.You:
                    return Painted(InPolygon(p, YouShape), PolygonDistance(p, YouShape), Clear, White);
                case Icon.Player:
                    return Painted(InPolygon(p, PlayerShape), PolygonDistance(p, PlayerShape), Clear, White);
                case Icon.Tee:
                    return Painted(InPolygon(p, TeeShape), PolygonDistance(p, TeeShape), Clear, White);
                case Icon.Flag:
                {
                    Color32 c = Painted(d <= 0.9f, Mathf.Abs(d - 0.9f), Clear, White);
                    bool pole = x >= -0.32f && x <= -0.2f && y >= -0.55f && y <= 0.57f;
                    bool pennant = InTriangle(p, new Vector2(-0.22f, -0.55f), new Vector2(0.5f, -0.32f), new Vector2(-0.22f, -0.08f));
                    return pole || pennant ? Outline : c;
                }
                case Icon.Crate:
                {
                    Color32 c = Painted(InPolygon(p, CrateShape), PolygonDistance(p, CrateShape), Clear, White);
                    if (InPolygon(p, CrateRight))
                        c = Shade;
                    var corner = new Vector2(0f, -0.08f);
                    float edges = Mathf.Min(Mathf.Min(SegDist(p, new Vector2(-0.8f, -0.5f), corner), SegDist(p, corner, new Vector2(0.8f, -0.5f))),
                                            SegDist(p, corner, new Vector2(0f, 0.92f)));
                    return edges <= 0.06f ? Outline : c;
                }
                case Icon.JumpPad:
                {
                    // The game's five-sided pad: a plate pointed at the launch end, with a thin chevron.
                    if (!InPolygon(p, PadShape)) return Clear;
                    if (!InPolygon(p, PadInner)) return Outline;
                    bool chevron = Mathf.Min(SegDist(p, new Vector2(-0.34f, 0.25f), new Vector2(0f, -0.15f)),
                                             SegDist(p, new Vector2(0f, -0.15f), new Vector2(0.34f, 0.25f))) <= 0.07f;
                    return chevron ? Outline : White;
                }
                case Icon.JumpPadUp:
                {
                    // Straight-up pads launch no way in particular, so they lose the point: a rounded square with a ring.
                    if (RoundedBoxDistance(p, 0.78f, 0.2f) > 0f) return Clear;
                    if (RoundedBoxDistance(p, 0.64f, 0.14f) > 0f) return Outline;
                    return Mathf.Abs(d - 0.24f) <= 0.065f ? Outline : White;
                }
                case Icon.WindDisc:
                    return d <= 1.12f ? White : Clear;
                case Icon.WindArrow:
                    return InPolygon(p, WindArrowShape) ? White : Clear;
                case Icon.WindArrowOutline:
                    return InPolygon(p, WindArrowShape) || PolygonDistance(p, WindArrowShape) <= 0.14f ? White : Clear;
                default:
                    return Clear;
            }
        }

        /// <summary>The jump pad's five sides, scaled by <paramref name="k"/> about the plate's middle (y = -0.05).</summary>
        private static Vector2[] PadOutline(float k)
        {
            Vector2[] pts = { new Vector2(0f, -0.92f), new Vector2(0.76f, -0.36f), new Vector2(0.76f, 0.78f), new Vector2(-0.76f, 0.78f), new Vector2(-0.76f, -0.36f) };
            for (int i = 0; i < pts.Length; i++)
                pts[i] = new Vector2(pts[i].x * k, (pts[i].y + 0.05f) * k - 0.05f);
            return pts;
        }

        /// <summary>A shape drawn over <paramref name="under"/>: outlined along its edge, filled inside.</summary>
        private static Color32 Painted(bool inside, float edge, Color32 under, Color32 fill)
        {
            if (edge <= Rim) return Outline;
            return inside ? fill : under;
        }

        private static bool InPolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                Vector2 a = poly[i], b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }

        private static float PolygonDistance(Vector2 p, Vector2[] poly)
        {
            float best = float.MaxValue;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                best = Mathf.Min(best, SegDist(p, poly[j], poly[i]));
            return best;
        }

        private static Color32 Disc(float x, float y, float centre, float radius, float outline)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(centre, centre));
            if (d <= radius) return White;
            if (d <= radius + outline) return Outline;
            return Clear;
        }

        private static Color32 RingPixel(float x, float y)
        {
            float d = Vector2.Distance(new Vector2(x, y), new Vector2(16f, 16f));
            return d >= 11.5f && d <= 15f ? White : Clear;
        }

        private static Color32 DiamondPixel(float x, float y)
        {
            float d = Mathf.Abs(x - 16f) + Mathf.Abs(y - 16f);
            if (d <= 10.5f) return White;
            if (d <= 14f) return Outline;
            return Clear;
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
            tex.SetPixels32(Supersample(size, pixel));
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>A shape's pixels with 4x4 supersampling; <paramref name="pixel"/> takes pixel coordinates.</summary>
        private static Color32[] Supersample(int size, Func<float, float, Color32> pixel)
        {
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
            return pixels;
        }

        private const int IconSize = 64;
        private static readonly List<(Icon Icon, Texture2D Texture)> PendingIcons = new List<(Icon, Texture2D)>();
        private static Color32[][] _iconPixels;
        private static int _iconsDrawn;
        private static Exception _iconError;

        /// <summary>
        /// An icon from the sheet at 64 px with mipmaps, so it stays smooth at marker sizes (12-22 px, more on big
        /// screens). Drawing all of them takes a few hundred ms, so the sprite starts clear and its pixels are drawn
        /// on a worker thread, then uploaded by <see cref="Tick"/> (a few frames later).
        /// </summary>
        private static Sprite MakeIcon(Icon icon)
        {
            var tex = new Texture2D(IconSize, IconSize, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            tex.SetPixels32(new Color32[IconSize * IconSize]);
            tex.Apply(true, false);
            PendingIcons.Add((icon, tex));
            return Sprite.Create(tex, new Rect(0, 0, IconSize, IconSize), new Vector2(0.5f, 0.5f), 100f);
        }

        private static void DrawIconsInBackground()
        {
            Icon[] icons = new Icon[PendingIcons.Count];
            for (int i = 0; i < icons.Length; i++)
                icons[i] = PendingIcons[i].Icon;
            _iconPixels = new Color32[icons.Length][];
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    for (int i = 0; i < icons.Length; i++)
                    {
                        _iconPixels[i] = IconPixels(icons[i], IconSize);
                        Interlocked.Increment(ref _iconsDrawn);
                    }
                }
                catch (Exception e)
                {
                    _iconError = e;
                }
            });
        }

        /// <summary>Uploads icons the worker has finished. Call every frame; does nothing once all are up.</summary>
        internal static void Tick()
        {
            if (_iconError != null)
            {
                Plugin.Log.LogError($"The minimap's icons could not be drawn: {_iconError}");
                _iconError = null;
                PendingIcons.Clear();
            }
            int drawn = Volatile.Read(ref _iconsDrawn);
            for (int i = 0; i < PendingIcons.Count && i < drawn; i++)
            {
                Texture2D tex = PendingIcons[i].Texture;
                if (tex == null || _iconPixels[i] == null)
                    continue;
                tex.SetPixels32(_iconPixels[i]);
                tex.Apply(true, true);
                _iconPixels[i] = null;
            }
            if (PendingIcons.Count > 0 && drawn >= PendingIcons.Count)
                PendingIcons.Clear();
        }

        /// <summary>An icon's pixels, <paramref name="size"/> square, 4x4 supersampled; row 0 is the bottom (y up).</summary>
        internal static Color32[] IconPixels(Icon icon, int size) =>
            Supersample(size, (x, y) => IconPixel(icon, x / size * 2.4f - 1.2f, 1.2f - y / size * 2.4f));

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
