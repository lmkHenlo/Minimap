namespace HenlosMinimap
{
    /// <summary>Hands out one part a frame to update after a style change, so no single frame pays for all of them.</summary>
    internal sealed class StagedApply
    {
        private readonly int _parts;
        private int _version = int.MinValue;
        private int _next;

        internal StagedApply(int parts) => _parts = parts;

        /// <summary>The part to update this frame for style <paramref name="version"/>, or -1 when all are done.</summary>
        internal int Next(int version)
        {
            if (version != _version)
            {
                _version = version;
                _next = 0;
            }
            return _next < _parts ? _next++ : -1;
        }
    }
}
