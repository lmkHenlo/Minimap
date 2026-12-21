using System;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Turns two overhead renders (with and without the trees and structures) into a cut-out of just those objects,
    /// and composes the map styles from it. Arrays are bottom row first and all the same length; nothing is allocated.
    /// </summary>
    internal static class SceneImage
    {
        /// <summary>Colour difference (sum of channels) below which a pixel counts as not belonging to an object.</summary>
        internal const int CutoutThreshold = 12;

        /// <summary>How fast the cut-out turns opaque above the threshold, per unit of colour difference.</summary>
        internal const int CutoutGain = 6;

        /// <summary>How much darker the objects are drawn on night holes.</summary>
        internal const float NightObjectShade = 0.6f;

        /// <summary>
        /// Writes the objects into <paramref name="into"/>: the colour of the render with them, and an alpha that
        /// grows with how much that render differs from the one without them.
        /// </summary>
        internal static void Cutout(Color32[] with, Color32[] without, Color32[] into)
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
        /// Lays the cut-out over the drawn map. On night holes the cut-out colour is first darkened by
        /// <see cref="NightObjectShade"/>. The output is opaque.
        /// </summary>
        internal static void ComposeDrawn(Color32[] drawn, Color32[] cutout, bool night, Color32[] output)
        {
            Same(drawn.Length, cutout.Length, output.Length);
            for (int i = 0; i < drawn.Length; i++)
            {
                output[i] = Over(drawn[i], cutout[i], night);
            }
        }

        /// <summary>One pixel of <see cref="ComposeDrawn"/>: <paramref name="c"/> over <paramref name="d"/> by its alpha.</summary>
        internal static Color32 Over(Color32 d, Color32 c, bool night)
        {
            int a = c.a, ia = 255 - a;
            int cr = c.r, cg = c.g, cb = c.b;
            if (night)
            {
                cr = Shade(cr);
                cg = Shade(cg);
                cb = Shade(cb);
            }
            return new Color32(
                (byte)((d.r * ia + cr * a + 127) / 255),
                (byte)((d.g * ia + cg * a + 127) / 255),
                (byte)((d.b * ia + cb * a + 127) / 255),
                255);
        }

        /// <summary>
        /// Satellite style: the overhead render darkened by <paramref name="edgeShade"/> (255 = unchanged; null =
        /// no shading). The output is opaque.
        /// </summary>
        internal static void ComposeSatellite(Color32[] satellite, byte[] edgeShade, Color32[] output)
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
