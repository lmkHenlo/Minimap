using System.Globalization;
using UnityEngine;

namespace Minimap
{
    /// <summary>How distances are shown.</summary>
    public enum DistanceUnit
    {
        Metres,
        Yards
    }

    /// <summary>The Units setting.</summary>
    public enum UnitChoice
    {
        /// <summary>What the game's own settings say, distances and speeds each.</summary>
        Game,
        Metres,
        Yards
    }

    /// <summary>Distance text for the info strip and labels.</summary>
    internal static class Units
    {
        internal const float MetresPerYard = 0.9144f;
        internal const float KmPerMile = 1.609344f;

        /// <summary>The units to show distances and wind in.</summary>
        /// <param name="gameYards">The game shows distances in yards.</param>
        /// <param name="gameMph">The game shows speeds in mph.</param>
        internal static (DistanceUnit distance, bool mph) Of(UnitChoice choice, bool gameYards, bool gameMph)
        {
            switch (choice)
            {
                case UnitChoice.Metres: return (DistanceUnit.Metres, false);
                case UnitChoice.Yards: return (DistanceUnit.Yards, true);
                default: return (gameYards ? DistanceUnit.Yards : DistanceUnit.Metres, gameMph);
            }
        }

        /// <summary>Wind as the game gives it (whole km/h), with its unit.</summary>
        internal static string FormatWind(int kmh, bool mph) =>
            mph
                ? Mathf.RoundToInt(kmh / KmPerMile).ToString(CultureInfo.InvariantCulture) + " mph"
                : kmh.ToString(CultureInfo.InvariantCulture) + " km/h";

        /// <summary>Whole numbers from 10 up, one decimal below 10, with " m" or " yd".</summary>
        internal static string Format(float metres, DistanceUnit unit)
        {
            float value = unit == DistanceUnit.Yards ? metres / MetresPerYard : metres;
            string number = value < 9.95f
                ? value.ToString("0.0", CultureInfo.InvariantCulture)
                : value.ToString("0", CultureInfo.InvariantCulture);
            return number + (unit == DistanceUnit.Yards ? " yd" : " m");
        }
    }
}
