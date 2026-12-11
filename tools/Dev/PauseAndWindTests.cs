namespace HenlosMinimap.Dev
{
    /// <summary>The minimap hides while the game is paused; wind is shown with its unit.</summary>
    internal static partial class Tests
    {
        private static void PauseAndWindTests()
        {
            Check(ViewModel.Shows(true, false, true, false), "enabled, not hidden, in play: shown");
            Check(!ViewModel.Shows(true, false, true, true), "while the game is paused (its HUD is hidden): hidden");
            Check(!ViewModel.Shows(false, false, true, false) && !ViewModel.Shows(true, true, true, false) && !ViewModel.Shows(true, false, false, false),
                "turned off, hidden with the toggle key, or nothing to show: hidden");

            Check(Units.FormatWind(29, DistanceUnit.Metres) == "29 km/h", $"wind in km/h, as the game shows it ({Units.FormatWind(29, DistanceUnit.Metres)})");
            Check(Units.FormatWind(29, DistanceUnit.Yards) == "18 mph", $"with yards, wind in mph ({Units.FormatWind(29, DistanceUnit.Yards)})");
        }
    }
}
