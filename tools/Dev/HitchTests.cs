using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Load stutter: icons drawn off the main thread, and slow steps reported in the log.</summary>
    internal static partial class Tests
    {
        private static void HitchTests()
        {
            Check(!Hitches.ShouldLog(false, 0) && Hitches.ShouldLog(true, 0), "timing lines are written only when LogTimings is on");
            Check(!Hitches.ShouldLog(true, Hitches.MaxReports), "and never more than the session's limit");

            // The icons' pixels are a pure function, so they can be drawn on a worker thread.
            BigArray<Color32> you = Sprites.IconPixels(Icon.You, 16);
            Check(you.Length == 256, $"16 px icon has 256 pixels ({you.Length})");
            Color32 middle = you[8 * 16 + 8], corner = you[0];
            Check(middle.a == 255 && middle.r > 240, $"the arrow's middle is solid white ({middle})");
            Check(corner.a == 0, $"the corner is clear ({corner})");
            Color32 tip = you[14 * 16 + 8]; // near the texture's top (y up): the arrow's tip
            Check(tip.a > 0 && tip.r < 60, $"the top holds the arrow's outlined tip ({tip})");
            Color32 edge = Sprites.IconPixels(Icon.WindDisc, 16)[8 * 16 + 15];
            Check(edge.a > 0 && edge.a < 255, $"edges are smoothed by supersampling ({edge})");

            Check(!Hitches.ShouldReport(5f, 0), "a quick step is not reported");
            Check(Hitches.ShouldReport(12f, 0), "a step over 8 ms is reported");
            Check(!Hitches.ShouldReport(12f, Hitches.MaxReports), "reports stop after the limit, so the log stays short");
            Check(!Hitches.IsLongFrame(30f) && Hitches.IsLongFrame(60f), "frames over 50 ms count as long");

            // A slow step says when a garbage collection ran in it (the runtime stops everything for those).
            Check(Hitches.SlowStepLine("drawing the minimap", 12.04, false) == "Slow step: drawing the minimap took 12.0 ms.", "a plain slow step");
            Check(Hitches.SlowStepLine("drawing the minimap", 12.04, true) == "Slow step: drawing the minimap took 12.0 ms (a garbage collection ran during it).",
                  "a slow step with a garbage collection says so");

            // A long frame where the minimap used a lot names its biggest parts, so the log shows what to fix.
            var parts = new System.Collections.Generic.List<(string, double)>
                { ("detail tiles", 0.4), ("creating the minimap", 12.6), ("drawing the minimap", 6.1), ("building or loading the hole map", 7.2) };
            string line = Hitches.LongFrameLine(74f, 26.3, parts);
            Check(line.StartsWith("Long frame: 74 ms, of which the minimap used 26.3 ms") &&
                  line.Contains("creating the minimap 12.6, building or loading the hole map 7.2, drawing the minimap 6.1") &&
                  !line.Contains("detail tiles"), $"the breakdown lists the parts over 1 ms, biggest first ('{line}')");
            Check(Hitches.LongFrameLine(74f, 3.2, parts) == "Long frame: 74 ms, of which the minimap used 3.2 ms.",
                  "no breakdown when the minimap used little of the frame");

            // What map work does to the frames of a hole, next to the same hole once it is done.
            var none = new System.Collections.Generic.List<(string, double)>();
            var visit = new VisitTimes();
            visit.Add(4, 0.1, none, 0, false);
            visit.Add(1600, 2, parts, 1, true);
            Check(visit.BusyFrames == 0 && !visit.Done, "frames before the work, and a hole loading, are not counted");
            var sampling = new System.Collections.Generic.List<(string, double)> { ("building or loading the hole map", 2.0) };
            var copying = new System.Collections.Generic.List<(string, double)> { ("building or loading the hole map", 2.0), (Hitches.MakingRenders, 1.5), (Hitches.CopyingRenders, 33.0) };
            for (int k = 0; k < 97; k++) visit.Add(6, 2, sampling, 0, true);
            visit.Add(4, 0.1, none, 0, false); // a pause within the work
            visit.Add(40, 36.5, copying, 1, true);
            visit.Add(9, 2, sampling, 0, true);
            Check(visit.BusyFrames == 100 && !visit.Done, $"a pause counts as part of the work ({visit.BusyFrames})");
            for (int k = 0; k < 800; k++) visit.Add(4, 0.1, none, 0, false);
            Check(visit.Done, "three quiet seconds end it");
            string report = string.Join("\n", visit.Lines("Siege, 2420x2180 (first visit)"));
            Check(report.Contains("Map work on Siege, 2420x2180 (first visit): 0.6 s, 100 frames.") && report.Contains("6.4, 6.0, 40.0, 40.0 while working; 4.0, 4.0, 4.0, 4.0 once done"), "the frame times of both: " + report);
            Check(report.Contains("Frames more than 4 ms over the usual: 2; more than 15 ms: 1. Garbage collections: 1 (0 once done)"), "how many were slow");
            Check(report.Contains("building or loading the hole map 198, 2.0; copying renders 33, 33.0"), "the parts, biggest first");
            Check(report.Contains("Frames with overhead renders in them: 2,") && report.Contains("40.0 ms at 0.6 s (minimap 36.5: copying renders 33.0, building or loading the hole map 2.0, making renders 1.5, renders, garbage collection)"), "the slowest ones and what was in them");
            visit.Clear();
            Check(visit.BusyFrames == 0 && !visit.Done, "ready for the next hole");
            visit.QuietMs = 1000;
            visit.Add(6, 2, sampling, 0, true);
            for (int k = 0; k < 240; k++) visit.Add(4, 0.1, none, 0, false);
            Check(!visit.Done, "not yet after 0.96 quiet seconds");
            for (int k = 0; k < 10; k++) visit.Add(4, 0.1, none, 0, false);
            Check(visit.Done, "one quiet second is enough while going through every hole");
            visit.Clear();
            for (int k = 0; k < 400; k++) visit.Add(400, 2, sampling, 0, true);
            Check(visit.Done && visit.Lines("x").Count >= 4, "work that never ends is reported all the same");

            using (Hitches.Measure("outer"))
            using (Hitches.Measure("inner")) { }
            Check(Hitches.InnerDepth == 0, "parts within a step close with it");
        }
    }
}
