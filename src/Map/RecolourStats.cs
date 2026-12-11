namespace HenlosMinimap
{
    /// <summary>How following the water went on one hole: recolours, their main-thread uploads and colouring times.</summary>
    internal sealed class RecolourStats
    {
        internal int Count { get; private set; }
        internal float MaxUploadMs { get; private set; }
        private double _uploadMs, _colourMs;

        internal void Add(float uploadMs, float colourMs)
        {
            Count++;
            _uploadMs += uploadMs;
            _colourMs += colourMs;
            if (uploadMs > MaxUploadMs) MaxUploadMs = uploadMs;
        }

        internal void Reset()
        {
            Count = 0;
            MaxUploadMs = 0f;
            _uploadMs = _colourMs = 0;
        }

        /// <summary>One log line, or null when there were no recolours.</summary>
        internal string Summary(string scene)
        {
            if (Count == 0)
                return null;
            return $"Followed the water on {scene}: {Count} recolours; upload {(_uploadMs / Count):0.0} ms on average, " +
                   $"{MaxUploadMs:0.0} ms at most (main thread); colouring {(_colourMs / Count):0} ms on average (worker).";
        }
    }
}
