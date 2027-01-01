using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;

namespace Minimap
{
    /// <summary>
    /// Finds stutter: logs any of the mod's steps that takes over <see cref="StepMs"/>, and any frame over
    /// <see cref="LongFrameMs"/> together with how much of it the mod used. At most <see cref="MaxReports"/> lines,
    /// and only with Troubleshooting &gt; LogTimings on.
    /// </summary>
    internal static class Hitches
    {
        internal const float StepMs = 8f;
        internal const float LongFrameMs = 50f;
        internal const int MaxReports = 60;

        /// <summary>Whether timing lines go to the log (the LogTimings setting). Off, nothing is written.</summary>
        internal static bool Enabled;

        /// <summary>The parts of map work timed within the steps (also in <see cref="VisitTimes"/>).</summary>
        internal const string MakingRenders = "making renders", CopyingRenders = "copying renders", LookingUnderRoofs = "looking under roofs";

        private static int _reports, _depth, _collections;
        private static long _frameStart;
        private static bool _visitsOff;
        private static double _modMsThisFrame;
        private static int _frame = -1;
        private static readonly List<(string, double)> _parts = new List<(string, double)>();

        internal static int InnerDepth => _depth;

        internal static bool ShouldReport(float ms, int reportsSoFar) => ms > StepMs && reportsSoFar < MaxReports;

        internal static bool ShouldLog(bool enabled, int reportsSoFar) => enabled && reportsSoFar < MaxReports;

        /// <summary>A timing summary from elsewhere (map uploads, following the water): written only with LogTimings on.</summary>
        internal static void Log(string line)
        {
            if (Enabled && line != null)
                Plugin.Log.LogInfo(line);
        }

        internal static bool IsLongFrame(float ms) => ms > LongFrameMs;

        /// <summary>Times a step until disposed: <c>using (Hitches.Measure("map")) { ... }</c>.</summary>
        internal static Scope Measure(string what) => new Scope(what, Stopwatch.GetTimestamp());

        /// <summary>Call once at the start of each frame: reports the last frame if it was long.</summary>
        internal static void FrameStart(int frame, float lastFrameMs)
        {
            if (frame == _frame)
                return;
            if (Enabled)
            {
                // Timed from here to here, so that it is the very frame the parts below were counted in.
                long now = Stopwatch.GetTimestamp();
                int collections = GC.CollectionCount(0);
                if (_frameStart != 0 && !_visitsOff)
                {
                    try
                    {
                        VisitReport.Frame((now - _frameStart) * 1000.0 / Stopwatch.Frequency, _modMsThisFrame, _parts, collections - _collections);
                    }
                    catch (Exception e)
                    {
                        _visitsOff = true;
                        Plugin.Log?.LogWarning($"The timing of each hole's map work stopped ({e.GetType().Name}: {e.Message}).");
                    }
                }
                _frameStart = now;
                _collections = collections;
            }
            else
                _frameStart = 0;
            if (_frame >= 0 && IsLongFrame(lastFrameMs) && ShouldLog(Enabled, _reports))
                Report(LongFrameLine(lastFrameMs, _modMsThisFrame, _parts));
            _frame = frame;
            _modMsThisFrame = 0;
            _parts.Clear();
        }

        /// <summary>
        /// The long-frame line; when the minimap used over <see cref="StepMs"/> of it, its parts over 1 ms follow,
        /// biggest first (several small steps can add up to a hitch none of them reports on its own).
        /// </summary>
        internal static string LongFrameLine(float frameMs, double modMs, IReadOnlyList<(string What, double Ms)> parts)
        {
            string line = $"Long frame: {frameMs:0} ms, of which the minimap used {modMs:0.0} ms";
            if (modMs <= StepMs || parts == null)
                return line + ".";
            var big = parts.Where(p => p.Ms > 1.0).OrderByDescending(p => p.Ms).Select(p => $"{p.What} {p.Ms:0.0}").ToList();
            return big.Count == 0 ? line + "." : line + ": " + string.Join(", ", big) + ".";
        }

        private static void AddPart(string what, double ms)
        {
            for (int i = 0; i < _parts.Count; i++)
                if (_parts[i].Item1 == what)
                {
                    _parts[i] = (what, _parts[i].Item2 + ms);
                    return;
                }
            _parts.Add((what, ms));
        }

        private static void Report(string line)
        {
            _reports++;
            Plugin.Log.LogInfo(_reports == MaxReports ? line + " (no more timing reports this session)" : line);
        }

        internal readonly struct Scope : IDisposable
        {
            private readonly string _what;
            private readonly long _start;
            private readonly int _collections;

            internal Scope(string what, long start)
            {
                _what = what;
                _start = start;
                _collections = GC.CollectionCount(0);
                _depth++;
            }

            public void Dispose()
            {
                double ms = (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency;
                _depth--;
                AddPart(_what, ms);
                if (_depth > 0)
                    return; // part of a step that is timed itself
                _modMsThisFrame += ms;
                if (Enabled && ShouldReport((float)ms, _reports))
                    Report(SlowStepLine(_what, ms, GC.CollectionCount(0) != _collections));
            }
        }

        /// <summary>The slow-step line; notes a garbage collection, which stops everything and isn't the step's own cost.</summary>
        internal static string SlowStepLine(string what, double ms, bool collected) =>
            $"Slow step: {what} took {ms:0.0} ms{(collected ? " (a garbage collection ran during it)" : "")}.";
    }
}
