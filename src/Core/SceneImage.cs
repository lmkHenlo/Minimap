using System;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Works out from a few overhead renders which pixels show an object (a tree or structure) and how dark the objects'
    /// shadows are elsewhere, and composes the map styles from that. A picture's alpha says it: <see cref="IsObject"/>, or
    /// how much the ground is shaded (0 to <see cref="MostShade"/>, in 1/128). Arrays are bottom row first and all the
    /// same length.
    /// </summary>
    internal static class SceneImage
    {
        /// <summary>Colour difference (sum of channels) below which a pixel counts as not belonging to an object.</summary>
        internal const int CutoutThreshold = 12;

        /// <summary>How fast the cut-out turns opaque above the threshold, per unit of colour difference.</summary>
        internal const int CutoutGain = 6;

        /// <summary>The darkest shade of the ground an alpha can hold; anything above is an object.</summary>
        internal const int MostShade = 127;

        /// <summary>Less shade than this (in 1/128) is left out: not a shadow.</summary>
        internal const int LeastShade = 6;

        /// <summary>What is behind the objects when they are rendered alone: a colour nothing in the game has.</summary>
        internal static readonly Color32 Nothing = new Color32(255, 0, 255, 255);

        /// <summary>Whether a pixel is <see cref="Nothing"/>, give or take what a render makes of it.</summary>
        internal static bool IsNothing(Color32 c) => c.r >= 254 && c.g <= 1 && c.b >= 254;

        /// <summary>Whether a pixel of a separated picture shows a tree or structure.</summary>
        internal static bool IsObject(Color32 c) => c.a > MostShade;

        /// <summary>How much darker the objects are drawn on night holes.</summary>
        internal const float NightObjectShade = 0.6f;

        /// <summary>
        /// Writes what one render has over another (the lava alone, over nothing) into <paramref name="into"/>: its colour,
        /// and an alpha that grows with how much the two differ.
        /// </summary>
        internal static void Cutout(BigArray<Color32> with, BigArray<Color32> without, BigArray<Color32> into)
        {
            Same(with.Length, without.Length, into.Length);
            for (int i = 0; i < with.Length; i++)
            {
                Color32 a = with[i];
                Color32 b = without[i];
                int d = Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
                int alpha = (d - CutoutThreshold) * CutoutGain;
                into[i] = new Color32(a.r, a.g, a.b, (byte)(alpha < 0 ? 0 : alpha > 255 ? 255 : alpha));
            }
        }

        /// <summary>
        /// Finds the objects of a view from three renders of it without shadows: everything (<paramref name="flat"/>), the
        /// ground alone and the objects alone (on <see cref="Nothing"/>). An object is on top where everything looks like
        /// the objects do there rather than like the ground, whatever their colours: exactly so, but for what sways. Then
        /// how dark the objects' shadows are on the ground, from two renders with shadows (<paramref name="lit"/> and its
        /// ground alone; null for none). Shade in spots narrower than twice <paramref name="reach"/> pixels is left out
        /// (ripples around what stands in water), and so are loose pieces of fewer than <paramref name="scrap"/> pixels away
        /// from any object (what the waves break a shadow into). Writes the colours of <paramref name="lit"/> (or flat) with that alpha
        /// into it. Only the first <paramref name="count"/> pixels are used, in rows of <paramref name="width"/>; the
        /// alphas of the other arrays are overwritten.
        /// </summary>
        internal static BigArray<Color32> Separate(BigArray<Color32> flat, BigArray<Color32> flatGround, BigArray<Color32> objects, BigArray<Color32> lit, BigArray<Color32> litGround,
                                           int count, int width, int reach, int scrap)
        {
            if (flat.Length < count || flatGround.Length < count || objects.Length < count || (lit != null && (lit.Length < count || litGround.Length < count)))
                throw new ArgumentException("The images must all be the same length.");
            bool shaded = false;
            for (int i = 0; i < count; i++)
            {
                Color32 o = objects[i], f = flat[i];
                byte mark = 0;
                if (!IsNothing(o) && Difference(f, o) <= Difference(f, flatGround[i]))
                    mark = 255;
                else if (lit != null)
                {
                    Color32 a = lit[i], b = litGround[i];
                    int with = a.r + a.g + a.b, without = b.r + b.g + b.b;
                    int shade = without > with ? ((without - with) * 128 + without / 2) / without : 0;
                    if (shade >= LeastShade)
                    {
                        mark = (byte)Math.Min(shade, MostShade);
                        shaded = true;
                    }
                }
                objects[i].a = mark;
            }
            BigArray<Color32> into = lit ?? flat;
            if (shaded && reach > 0)
            {
                // An opening: the least, then the most, of each pixel's surroundings. Objects count as shaded, so a shadow
                // stays whole right up to what casts it.
                Spread(objects, flatGround, count, width, reach, false, true);
                Spread(flatGround, litGround, count, width, reach, false, false);
                Spread(litGround, flatGround, count, width, reach, true, true);
                Spread(flatGround, litGround, count, width, reach, true, false);
                for (int i = 0; i < count; i++)
                    into[i].a = Math.Min(objects[i].a, litGround[i].a);
                DropScraps(into, litGround, count, width, scrap);
                return into;
            }
            for (int i = 0; i < count; i++)
                into[i].a = objects[i].a;
            return into;
        }

        /// <summary>
        /// Clears the shade of connected pieces of fewer than <paramref name="least"/> pixels that touch no object, nor the
        /// picture's edge (there may be more of them past it). <paramref name="seen"/>'s alphas are overwritten.
        /// </summary>
        private static void DropScraps(BigArray<Color32> picture, BigArray<Color32> seen, int count, int width, int least)
        {
            if (least <= 1)
                return;
            for (int i = 0; i < count; i++)
                seen[i].a = 0;
            using var piece = new BigList<int>();
            for (int start = 0; start < count; start++)
            {
                if (seen[start].a != 0 || picture[start].a == 0 || IsObject(picture[start]))
                    continue;
                piece.Clear();
                piece.Add(start);
                seen[start].a = 1;
                bool keep = false;
                for (int p = 0; p < piece.Count; p++)
                {
                    int i = piece[p], x = i % width;
                    keep |= x == 0 || x == width - 1 || i < width || i + width >= count;
                    if (x > 0) Look(i - 1);
                    if (x + 1 < width) Look(i + 1);
                    if (i >= width) Look(i - width);
                    if (i + width < count) Look(i + width);
                }
                if (!keep && piece.Count < least)
                    for (int p = 0; p < piece.Count; p++)
                        picture[piece[p]].a = 0;

                void Look(int j)
                {
                    if (IsObject(picture[j]))
                        keep = true;
                    else if (picture[j].a != 0 && seen[j].a == 0)
                    {
                        seen[j].a = 1;
                        piece.Add(j);
                    }
                }
            }
        }

        /// <summary>Each alpha the least (or most) of those up to <paramref name="reach"/> away along its row (or column).</summary>
        private static void Spread(BigArray<Color32> from, BigArray<Color32> into, int count, int width, int reach, bool most, bool along)
        {
            int rows = count / width;
            for (int y = 0; y < rows; y++)
            {
                int row = y * width;
                if (along)
                {
                    for (int x = 0; x < width; x++)
                    {
                        int a = Math.Max(0, x - reach), b = Math.Min(width - 1, x + reach);
                        byte v = from[row + a].a;
                        for (int k = a + 1; k <= b; k++)
                        {
                            byte w = from[row + k].a;
                            if (most ? w > v : w < v) v = w;
                        }
                        into[row + x].a = v;
                    }
                    continue;
                }
                int first = Math.Max(0, y - reach), last = Math.Min(rows - 1, y + reach);
                for (int x = 0; x < width; x++)
                    into[row + x].a = from[first * width + x].a;
                for (int k = first + 1; k <= last; k++)
                {
                    int other = k * width;
                    for (int x = 0; x < width; x++)
                    {
                        byte w = from[other + x].a;
                        if (most ? w > into[row + x].a : w < into[row + x].a) into[row + x].a = w;
                    }
                }
            }
        }

        private static int Difference(Color32 a, Color32 b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);

        /// <summary>
        /// Lays the objects of a separated picture over the drawn map, and their shadows on it. On night holes the objects
        /// are first darkened by <see cref="NightObjectShade"/>. The output is opaque.
        /// </summary>
        internal static void ComposeDrawn(BigArray<Color32> drawn, BigArray<Color32> cutout, bool night, BigArray<Color32> output)
        {
            Same(drawn.Length, cutout.Length, output.Length);
            for (int i = 0; i < drawn.Length; i++)
            {
                output[i] = Over(drawn[i], cutout[i], night);
            }
        }

        /// <summary>One pixel of <see cref="ComposeDrawn"/>: <paramref name="c"/> if it is an object, else <paramref name="d"/> in its shade.</summary>
        internal static Color32 Over(Color32 d, Color32 c, bool night)
        {
            if (c.a > MostShade)
                return night ? new Color32((byte)Shade(c.r), (byte)Shade(c.g), (byte)Shade(c.b), 255) : new Color32(c.r, c.g, c.b, 255);
            int k = 128 - c.a;
            return new Color32((byte)((d.r * k + 64) >> 7), (byte)((d.g * k + 64) >> 7), (byte)((d.b * k + 64) >> 7), 255);
        }

        /// <summary>
        /// Satellite style: the overhead render darkened by <paramref name="edgeShade"/> (255 = unchanged; null =
        /// no shading). The output is opaque.
        /// </summary>
        internal static void ComposeSatellite(BigArray<Color32> satellite, BigArray<byte> edgeShade, BigArray<Color32> output)
        {
            Same(satellite.Length, edgeShade == null ? satellite.Length : edgeShade.Length, output.Length);
            for (int i = 0; i < satellite.Length; i++)
            {
                Color32 c = satellite[i];
                if (edgeShade == null)
                {
                    output[i] = new Color32(c.r, c.g, c.b, 255);
                    continue;
                }
                int s = edgeShade[i];
                output[i] = new Color32(
                    (byte)((c.r * s + 127) / 255),
                    (byte)((c.g * s + 127) / 255),
                    (byte)((c.b * s + 127) / 255),
                    255);
            }
        }

        // round(c * 0.6), half up, in integers (0.6 = 6/10).
        private static int Shade(int c) => (c * 6 + 5) / 10;

        private static void Same(int a, int b, int c)
        {
            if (a != b || a != c) throw new ArgumentException("The images must all be the same length.");
        }
    }
}
