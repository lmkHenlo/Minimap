using System.Globalization;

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
