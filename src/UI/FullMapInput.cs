namespace HenlosMinimap
{
    /// <summary>How the full map's key and button work.</summary>
    internal enum FullMapMode
    {
        /// <summary>Open while held.</summary>
        Hold,
        /// <summary>A press opens it, the next press closes it.</summary>
        Toggle,
    }

    /// <summary>Whether the full map is open, from its key and button each frame.</summary>
    internal sealed class FullMapInput
    {
        private bool _open;

        /// <param name="allowed">On a hole, minimap enabled, not editing the layout; when false the map closes.</param>
        /// <param name="held">The key or the button is down.</param>
        /// <param name="pressed">The key or the button went down this frame.</param>
        internal bool Update(bool allowed, bool held, bool pressed, FullMapMode mode)
        {
            if (!allowed)
                _open = false;
            else if (mode == FullMapMode.Hold)
                _open = held;
            else if (pressed)
                _open = !_open;
            return _open;
        }
    }
}
