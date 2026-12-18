using System.Globalization;
using UnityEngine;

namespace Minimap
{
    /// <summary>The marker colours for the red and blue teams, from the settings (by default the usual red and blue).</summary>
    internal static class TeamColours
    {
        internal static readonly Color32 DefaultRed = new Color32(0xE8, 0x48, 0x3E, 255);
        internal static readonly Color32 DefaultBlue = new Color32(0x3E, 0x8E, 0xEC, 255);

        internal static Color32 Red { get; private set; } = DefaultRed;
        internal static Color32 Blue { get; private set; } = DefaultBlue;

        /// <summary>Sets both colours from the settings, always fully opaque so markers stay readable.</summary>
        internal static void Apply(Color red, Color blue)
        {
            Red = Opaque(red);
            Blue = Opaque(blue);
        }

        private static Color32 Opaque(Color c)
        {
            Color32 c32 = c;
            c32.a = 255;
            return c32;
        }

        /// <summary>Reads "#RRGGBB" or "RRGGBB" (any case, spaces around ignored): 0.1.0 saved team colours this way.</summary>
        internal static bool TryParse(string hex, out Color32 colour)
        {
            colour = default;
            if (hex == null)
                return false;
            string s = hex.Trim();
            if (s.StartsWith("#"))
                s = s.Substring(1);
            if (s.Length != 6 || !uint.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint v))
                return false;
            colour = new Color32((byte)(v >> 16), (byte)(v >> 8), (byte)v, 255);
            return true;
        }
    }
}
