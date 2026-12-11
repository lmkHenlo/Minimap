namespace HenlosMinimap.Dev
{
    /// <summary>The shot line and reach area are optional, and CARRY/ROLL works without the line.</summary>
    internal static partial class Tests
    {
        private static void ShotDisplayTests()
        {
            Check(ShotDisplay.ReadEstimate(false, true), "CARRY alone still reads the game's prediction");
            Check(ShotDisplay.ReadEstimate(true, false), "the shot line alone reads it");
            Check(!ShotDisplay.ReadEstimate(false, false), "with both off, nothing is read");

            Check(ShotDisplay.Drawn(RibbonState.Live, false) == RibbonState.None, "with the line off, a live shot draws no line");
            Check(ShotDisplay.Drawn(RibbonState.Live, true) == RibbonState.Live, "with the line on, it draws");
            Check(!ShotDisplay.FanShown(RibbonState.Live, true, true), "the reach area stays hidden while lined up, even with the line off");
            Check(ShotDisplay.FanShown(RibbonState.None, true, true), "the reach area shows when away from the ball");
            Check(!ShotDisplay.FanShown(RibbonState.None, false, true), "and not when switched off");
        }
    }
}
