using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>Load stutter: icons drawn off the main thread, and slow steps reported in the log.</summary>
    internal static partial class Tests
    {
        private static void HitchTests()
        {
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
        }
    }
}
