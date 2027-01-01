namespace Minimap.Dev
{
    /// <summary>The minimap hides while the game is paused; wind is shown with its unit.</summary>
    internal static partial class Tests
    {
        private static void PauseAndWindTests()
        {
            Check(ViewModel.Shows(true, false, true, false, 1f), "enabled, not hidden, in play: shown");
            Check(!ViewModel.Shows(true, false, true, true, 1f), "while the game is paused (its HUD is hidden): hidden");
            Check(!ViewModel.Shows(false, false, true, false, 1f) && !ViewModel.Shows(true, true, true, false, 1f) && !ViewModel.Shows(true, false, false, false, 1f),
                "turned off, hidden with the toggle key, or nothing to show: hidden");

            // The scoreboard (or the loading screen) comes up and goes again, at 240 and at 30 frames a second.
            Check(!ViewModel.Shows(true, false, true, false, 0f) && ViewModel.Shows(true, false, true, false, 0.01f), "gone once the scoreboard is up, still drawn while it fades");
            foreach (float dt in new[] { 1f / 240f, 1f / 30f })
            {
                float share = 1f, before = 1f, seconds = 0f;
                for (; share > 0f && seconds < 1f; seconds += dt)
                {
                    share = ViewModel.EaseCover(share, true, dt);
                    Check(share < before && share >= 0f, "fades out without stopping or overshooting");
                    before = share;
                }
                Check(seconds >= 0.06f && seconds <= 0.075f + dt + 0.001f, $"gone as quickly as the scoreboard comes ({seconds:0.000} s)");
                Check(ViewModel.EaseCover(share, true, dt) == 0f, "and stays gone while it is up");
                for (seconds = 0f; share < 1f && seconds < 1f; seconds += dt)
                    share = ViewModel.EaseCover(share, false, dt);
                Check(share == 1f && seconds <= 0.075f + dt + 0.001f, $"back as quickly ({seconds:0.000} s)");
            }
            Check(ViewModel.EaseCover(1f, false, 1f / 240f) == 1f && ViewModel.EaseCover(0.5f, true, 0f) == 0.5f && ViewModel.EaseCover(1f, true, 2f) == 0f,
                "nothing changes without it or without time passing, and a long frame ends it at once");

            Check(Units.FormatWind(29, false) == "29 km/h", $"wind in km/h, as the game shows it ({Units.FormatWind(29, false)})");
            Check(Units.FormatWind(29, true) == "18 mph", $"and in mph ({Units.FormatWind(29, true)})");

            // The game has one setting for distances and one for speeds; the minimap follows both unless told otherwise.
            foreach (bool yards in new[] { false, true })
                foreach (bool mph in new[] { false, true })
                {
                    Check(Units.Of(UnitChoice.Game, yards, mph) == (yards ? DistanceUnit.Yards : DistanceUnit.Metres, mph), $"the game's own units (yards {yards}, mph {mph})");
                    Check(Units.Of(UnitChoice.Metres, yards, mph) == (DistanceUnit.Metres, false) && Units.Of(UnitChoice.Yards, yards, mph) == (DistanceUnit.Yards, true), "or the chosen ones, whatever the game's are");
                }
        }
    }
}
