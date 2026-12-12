namespace HenlosMinimap
{
    /// <summary>
    /// A flag read by the mod's patches on the game's input, set every frame by the code that decides it. It is on
    /// only on the frame it was set and the next one, so if that code stops running (an earlier step failed), the
    /// game's input comes back by itself instead of staying blocked.
    /// </summary>
    internal struct FrameGate
    {
        private int _frame;
        private bool _on;

        internal void Set(bool on, int frame)
        {
            _on = on;
            _frame = frame;
        }

        internal bool On(int frame)
        {
            int age = frame - _frame;
            return _on && age >= 0 && age <= 1;
        }
    }
}
