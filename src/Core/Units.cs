using System.Globalization;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>How distances are shown.</summary>
    public enum DistanceUnit
    {
        Metres,
        Yards
    }

    /// <summary>Distance text for the info strip and labels.</summary>
    internal static class Units
    {
        internal const float MetresPerYard = 0.9144f;
        internal const float KmPerMile = 1.609344f;

        /// <summary>Wind as the game gives it (whole km/h), with its unit; in mph when distances are in yards.</summary>
        internal static string FormatWind(int kmh, DistanceUnit unit) =>
            unit == DistanceUnit.Yards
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
