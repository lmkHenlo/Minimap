using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>Load stutter: icons drawn off the main thread, and slow steps reported in the log.</summary>
    internal static partial class Tests
    {
        private static void HitchTests()
        {
            Check(!Hitches.ShouldLog(false, 0) && Hitches.ShouldLog(true, 0), "timing lines are written only when LogTimings is on");
            Check(!Hitches.ShouldLog(true, Hitches.MaxReports), "and never more than the session's limit");

            // The icons' pixels are a pure function, so they can be drawn on a worker thread.
            Color32[] you = Sprites.IconPixels(Icon.You, 16);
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
        }
    }
}
