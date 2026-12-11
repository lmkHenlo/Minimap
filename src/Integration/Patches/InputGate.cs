namespace HenlosMinimap.Patches
{
    /// <summary>
    /// The fallback for EditInput: when the game's menu input mode can't be used while editing the layout, the
    /// game's player input does not run (so a click is never a swing) and the golfer is held still.
    /// </summary>
    internal static class InputGate
    {
        private static bool _stopFailed;

        internal static bool UpdatePrefix()
        {
            if (!LayoutEditor.Active || EditInput.MenuModeOn)
                return true;
            if (!_stopFailed)
            {
                try { EditInput.StopLocalGolfer(); }
                catch (System.Exception e)
                {
                    _stopFailed = true;
                    Plugin.Log.LogWarning($"The golfer can't be held still while editing the layout ({e.GetType().Name}: {e.Message}).");
                }
            }
            return false;
        }
    }
}
