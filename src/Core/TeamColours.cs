using System.Globalization;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>The marker colours for the red and blue teams: the defaults, or hex codes from the settings.</summary>
    internal static class TeamColours
    {
        internal static readonly Color32 DefaultRed = new Color32(0xE8, 0x48, 0x3E, 255);
        internal static readonly Color32 DefaultBlue = new Color32(0x3E, 0x8E, 0xEC, 255);

        internal static Color32 Red { get; private set; } = DefaultRed;
        internal static Color32 Blue { get; private set; } = DefaultBlue;

        /// <summary>Sets both colours from the settings' text; empty or invalid codes keep the default (invalid ones are logged).</summary>
        internal static void Apply(string redHex, string blueHex)
        {
            Red = Resolve(redHex, DefaultRed, "RedTeamColour", out string redWarning);
            Blue = Resolve(blueHex, DefaultBlue, "BlueTeamColour", out string blueWarning);
            if (redWarning != null) Plugin.Log?.LogWarning(redWarning);
            if (blueWarning != null) Plugin.Log?.LogWarning(blueWarning);
        }

        /// <summary>The colour a setting asks for, or <paramref name="fallback"/> when it is empty or not a hex code (with a warning).</summary>
        internal static Color32 Resolve(string hex, Color32 fallback, string settingName, out string warning)
        {
            warning = null;
            if (string.IsNullOrWhiteSpace(hex))
                return fallback;
            if (TryParse(hex, out Color32 c))
                return c;
            warning = $"{settingName} '{hex.Trim()}' is not a hex colour like #E8483E; using the default.";
            return fallback;
        }

        /// <summary>Reads "#RRGGBB" or "RRGGBB" (any case, spaces around ignored).</summary>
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
