using System;
using System.Diagnostics;

namespace HenlosMinimap
{
    /// <summary>
    /// Finds stutter: logs any of the mod's steps that takes over <see cref="StepMs"/>, and any frame over
    /// <see cref="LongFrameMs"/> together with how much of it the mod used. At most <see cref="MaxReports"/> lines.
    /// </summary>
    internal static class Hitches
    {
        internal const float StepMs = 8f;
        internal const float LongFrameMs = 50f;
        internal const int MaxReports = 60;

        private static int _reports;
        private static double _modMsThisFrame;
        private static int _frame = -1;

        internal static bool ShouldReport(float ms, int reportsSoFar) => ms > StepMs && reportsSoFar < MaxReports;

        internal static bool IsLongFrame(float ms) => ms > LongFrameMs;

        /// <summary>Times a step until disposed: <c>using (Hitches.Measure("map")) { ... }</c>.</summary>
        internal static Scope Measure(string what) => new Scope(what, Stopwatch.GetTimestamp());

        /// <summary>Call once at the start of each frame: reports the last frame if it was long.</summary>
        internal static void FrameStart(int frame, float lastFrameMs)
        {
            if (frame == _frame)
                return;
            if (_frame >= 0 && IsLongFrame(lastFrameMs) && _reports < MaxReports)
                Report($"Long frame: {lastFrameMs:0} ms, of which the minimap used {_modMsThisFrame:0.0} ms.");
            _frame = frame;
            _modMsThisFrame = 0;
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

            internal Scope(string what, long start)
            {
                _what = what;
                _start = start;
            }

            public void Dispose()
            {
                double ms = (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency;
                _modMsThisFrame += ms;
                if (ShouldReport((float)ms, _reports))
                    Report($"Slow step: {_what} took {ms:0.0} ms.");
            }
        }
    }
}
