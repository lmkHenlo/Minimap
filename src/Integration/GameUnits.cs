using System;
using System.Runtime.CompilerServices;

namespace Minimap
{
    /// <summary>The units to show distances and wind in: the game's own, unless the Units setting names others.</summary>
    internal static class GameUnits
    {
        private static bool _broken;

        internal static (DistanceUnit distance, bool mph) Current()
        {
            bool yards = false, mph = false;
            if (Settings.Units.Value == UnitChoice.Game && !_broken)
            {
                try { Read(out yards, out mph); }
                catch (Exception e)
                {
                    _broken = true; // missing in this version of the game
                    Plugin.Log?.LogWarning($"The game's own units could not be read, so the minimap shows metres and km/h; set Units to choose others ({e.GetType().Name}).");
                }
            }
            return Units.Of(Settings.Units.Value, yards, mph);
        }

        /// <summary>Not inlined: what it reads may be missing after a game update, which only calling it can then show.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Read(out bool yards, out bool mph)
        {
            yards = mph = false;
            GameSettings.AllSettings all = GameSettings.All;
            if (all?.General == null)
                return; // not loaded yet
            yards = all.General.DistanceUnits == GameSettings.GeneralSettings.DistanceUnit.Yards;
            mph = all.General.SpeedUnits == GameSettings.GeneralSettings.SpeedUnit.MilesPerHour;
        }
    }
}
