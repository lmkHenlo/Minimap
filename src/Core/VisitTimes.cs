using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Minimap
{
    /// <summary>
    /// How long the game's frames take while a hole's map is being made, next to the same hole's frames once it is done.
    /// Kept only with Troubleshooting &gt; LogTimings on (<see cref="Hitches"/> hands the frames over).
    /// </summary>
    internal sealed class VisitTimes
    {
        /// <summary>How long nothing may be going on before the work counts as done: those frames are what it is compared to.</summary>
        internal const double UsualQuietMs = 3000;
        internal double QuietMs = UsualQuietMs;
        /// <summary>Work still going on after this long is reported as it is.</summary>
        internal const double LongestMs = 120000;
        /// <summary>A hole loading, not play.</summary>
        internal const double LoadMs = 500;
        private const int SlowestShown = 6;

        private struct Frame
        {
            internal double Ms, Mod, At;
            internal int Collections;
            internal bool Renders;
            internal (string What, double Ms)[] Parts;
        }

        private readonly List<Frame> _busy = new List<Frame>(), _quiet = new List<Frame>();
        private readonly Dictionary<string, (double sum, double worst)> _parts = new Dictionary<string, (double, double)>();
        private double _at, _quietMs, _busyMs;
        private int _sinceRender = int.MaxValue;

        internal bool Done => _busy.Count > 0 && (_quietMs >= QuietMs || _busyMs >= LongestMs);
        internal int BusyFrames => _busy.Count;

        internal void Clear()
        {
            _busy.Clear();
            _quiet.Clear();
            _parts.Clear();
            _at = _quietMs = _busyMs = 0;
            _sinceRender = int.MaxValue;
        }

        /// <param name="ms">The whole frame.</param>
        /// <param name="mod">The mod's share of it on the main thread; <paramref name="parts"/> says on what.</param>
        /// <param name="working">Whether map work is going on, on any thread.</param>
        internal void Add(double ms, double mod, IReadOnlyList<(string What, double Ms)> parts, int collections, bool working)
        {
            if (ms > LoadMs)
                return;
            _at += ms;
            bool made = parts.Any(p => p.What == Hitches.MakingRenders);
            _sinceRender = made ? 0 : _sinceRender == int.MaxValue ? _sinceRender : _sinceRender + 1;
            var frame = new Frame { Ms = ms, Mod = mod, At = _at, Collections = collections, Renders = _sinceRender <= 2 };
            if (!working)
            {
                if (_busy.Count == 0)
                    return;
                _quiet.Add(frame);
                _quietMs += ms;
                return;
            }
            // It had only paused.
            _busy.AddRange(_quiet);
            _busyMs += _quietMs + ms;
            _quiet.Clear();
            _quietMs = 0;
            frame.Parts = parts.Where(p => p.Ms > 0.5).ToArray();
            _busy.Add(frame);
            foreach ((string what, double part) in parts)
            {
                _parts.TryGetValue(what, out (double sum, double worst) t);
                _parts[what] = (t.sum + part, Math.Max(t.worst, part));
            }
        }

        internal List<string> Lines(string title)
        {
            var c = CultureInfo.InvariantCulture;
            var lines = new List<string>();
            double usual = _quiet.Count == 0 ? 0 : Share(_quiet, 0.5);
            lines.Add(string.Format(c, "Map work on {0}: {1:0.0} s, {2} frames. Frame times in ms (average, middle, slowest 1%, slowest): {3} while working; {4} once done.",
                                    title, _busyMs / 1000, _busy.Count, Times(_busy), Times(_quiet)));
            lines.Add(string.Format(c, "  The minimap on the main thread: {0:0.00} ms a frame, {1:0.0} at most ({2:0.00} once done). Frames more than 4 ms over the usual: {3}; more than 15 ms: {4}. Garbage collections: {5} ({6} once done).",
                                    Average(_busy, f => f.Mod), _busy.Max(f => f.Mod), Average(_quiet, f => f.Mod),
                                    _busy.Count(f => f.Ms > usual + 4), _busy.Count(f => f.Ms > usual + 15), _busy.Sum(f => f.Collections), _quiet.Sum(f => f.Collections)));
            lines.Add("  Parts in ms (all, most in a frame): " + string.Join("; ", _parts.Where(p => p.Value.sum >= 5 || p.Value.worst >= 2)
                .OrderByDescending(p => p.Value.sum).Select(p => string.Format(c, "{0} {1:0}, {2:0.0}", p.Key, p.Value.sum, p.Value.worst))) + ".");
            List<Frame> renders = _busy.Where(f => f.Renders).ToList();
            if (renders.Count > 0)
                lines.Add(string.Format(c, "  Frames with overhead renders in them: {0}, {1}.", renders.Count, Times(renders)));
            lines.Add("  Slowest: " + string.Join("; ", _busy.OrderByDescending(f => f.Ms).Take(SlowestShown).Select(f =>
                string.Format(c, "{0:0.0} ms at {1:0.0} s (minimap {2:0.0}{3}{4}{5})", f.Ms, f.At / 1000, f.Mod,
                              f.Parts == null || f.Parts.Length == 0 ? "" : ": " + string.Join(", ", f.Parts.OrderByDescending(p => p.Ms).Take(4).Select(p => string.Format(c, "{0} {1:0.0}", p.What, p.Ms))),
                              f.Renders ? ", renders" : "", f.Collections > 0 ? ", garbage collection" : ""))) + ".");
            return lines;
        }

        private static double Average(List<Frame> frames, Func<Frame, double> of) => frames.Count == 0 ? 0 : frames.Average(of);

        private static double Share(List<Frame> frames, double share)
        {
            List<double> sorted = frames.Select(f => f.Ms).OrderBy(v => v).ToList();
            return sorted[Math.Min(sorted.Count - 1, (int)(sorted.Count * share))];
        }

        private static string Times(List<Frame> frames) => frames.Count == 0 ? "none" :
            string.Format(CultureInfo.InvariantCulture, "{0:0.0}, {1:0.0}, {2:0.0}, {3:0.0}", frames.Average(f => f.Ms), Share(frames, 0.5), Share(frames, 0.99), frames.Max(f => f.Ms));
    }
}
