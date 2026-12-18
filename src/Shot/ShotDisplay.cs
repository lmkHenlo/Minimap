namespace Minimap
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

        /// <summary>
        /// The dot on the shot line that follows your charge: only on a live line while the power is changing, and only
        /// in a lobby you host, so it is no help in someone else's lobby. The line and CARRY work in any lobby.
        /// </summary>
        internal static bool ChargeDotShown(RibbonState drawn, bool chargeVisible, bool hosting) =>
            drawn == RibbonState.Live && chargeVisible && hosting;
    }
}
