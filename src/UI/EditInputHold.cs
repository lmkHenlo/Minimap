namespace HenlosMinimap
{
    /// <summary>
    /// Keeps the game's menu input mode on while the layout is edited, and turns it off afterwards only when this mod
    /// turned it on (a game menu that was already open keeps its mode).
    /// </summary>
    internal sealed class EditInputHold
    {
        private bool _owned;

        /// <summary>While editing: true when the mode is off and should be turned on now; it then counts as this mod's.</summary>
        internal bool NeedsEnable(bool modeOn)
        {
            if (modeOn)
                return false;
            _owned = true;
            return true;
        }

        /// <summary>When editing ends: true when this mod turned the mode on and should turn it off.</summary>
        internal bool Release()
        {
            bool owned = _owned;
            _owned = false;
            return owned;
        }
    }
}
