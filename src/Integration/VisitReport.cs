using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Minimap
{
    /// <summary>
    /// With Troubleshooting &gt; LogTimings on: after the map work on each hole, logs what it did to the frame times
    /// (<see cref="VisitTimes"/>), and again after later work there (detail tiles), a few times at most.
    /// </summary>
    internal static class VisitReport
    {
        private const int MostPerHole = 4, LeastFrames = 20;
        /// <summary>A run through every hole stays on each until its report is out.</summary>
        private const double QuietMsInRun = 1000;
        private static readonly VisitTimes Times = new VisitTimes();
        private static int _generation = -1, _frames, _written;
        private static bool _first;

        /// <summary>Whether this hole's first report is out (a run through every hole waits for it).</summary>
        internal static bool Written => _generation == HoleContext.Generation && _written > 0;

        /// <summary>This hole's map is being built, not read from disk.</summary>
        internal static void FirstVisit() => _first = true;

        /// <summary>One frame has ended. Not inlined: what it reads of the game may be missing after an update.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Frame(double ms, double mod, IReadOnlyList<(string What, double Ms)> parts, int collections)
        {
            if (HoleContext.Hole == null)
                return;
            if (_generation != HoleContext.Generation)
            {
                _generation = HoleContext.Generation;
                _frames = _written = 0;
                _first = false;
                Times.Clear();
                BigArrays.StartCounting();
            }
            if (++_frames <= 2 || _written >= MostPerHole)
                return; // the first ones are the hole loading
            Times.Add(ms, mod, parts, collections, MapBuilder.Working || SceneRender.Working || DetailTiles.Working);
            Times.QuietMs = HoleCaching.Going ? QuietMsInRun : VisitTimes.UsualQuietMs;
            if (!Times.Done)
                return;
            if (Times.BusyFrames >= LeastFrames || _written == 0)
            {
                string title = $"{HoleContext.SceneName}, {MapBuilder.SizeText} ({(_written > 0 ? "later: tiles or another style" : _first ? "first visit" : "saved map")})";
                _written++;
                foreach (string line in Times.Lines(title))
                    Plugin.Log.LogInfo(line);
                Plugin.Log.LogInfo($"  Memory for it: {BigArrays.Most >> 20} MB at most, {BigArrays.Bytes >> 20} MB now.");
            }
            Times.Clear();
        }
    }
}
