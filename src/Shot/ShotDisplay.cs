namespace HenlosMinimap
{
    /// <summary>
    /// When the shot line and the reach area are drawn. Both are optional (off by default); CARRY/ROLL under the map
    /// uses the same prediction, so it is read whenever either the line or CARRY wants it.
    /// </summary>
    internal static class ShotDisplay
    {
        /// <summary>Whether to read the game's landing prediction at all.</summary>
        internal static bool ReadEstimate(bool showLine, bool showCarry) => showLine || showCarry;

        /// <summary>The line's state as drawn: nothing when the line is switched off.</summary>
        internal static RibbonState Drawn(RibbonState state, bool showLine) => showLine ? state : RibbonState.None;

        /// <summary>The reach area shows only while no shot is lined up, whether or not the line is drawn.</summary>
        internal static bool FanShown(RibbonState state, bool fanVisible, bool fanComplete) =>
            state == RibbonState.None && fanVisible && fanComplete;
    }
}
