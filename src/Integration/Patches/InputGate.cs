namespace HenlosMinimap.Patches
{
    /// <summary>While the layout is being edited, the game's player input does not run, so a click is never a swing.</summary>
    internal static class InputGate
    {
        internal static bool UpdatePrefix() => !LayoutEditor.Active;
    }
}
