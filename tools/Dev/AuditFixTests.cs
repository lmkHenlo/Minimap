using System;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Fixes from the 0.2.0 audit: tile cleanup, old-hole tiles, the reach area while lined up, render timing.</summary>
    internal static partial class Tests
    {
        private static void AuditFixTests()
        {
            // S2-1: a failing detail-tiles step clears the tiles it was showing, so they aren't drawn on later holes.
            DetailTiles.Shown.Add(new DetailTiles.Tile());
            GuardedStep step = DetailTiles.MakeStep(() => throw new InvalidOperationException("test"));
            Check(!step.Run(_ => { }) && step.Off, "the detail-tiles step fails and is turned off");
            Check(DetailTiles.Shown.Count == 0, "and its clean-up clears the tiles it was showing");

            // S2-2: while a map is being built, tiles show only from the grid of the hole being built.
            Check(TileGrid.ShowWhileBuilding(5, 5), "rising water on the same hole: the tiles keep showing");
            Check(!TileGrid.ShowWhileBuilding(4, 5), "a new hole's map being built: the old hole's tiles don't show");
            Check(!TileGrid.ShowWhileBuilding(-1, 5), "no grid yet: none show");

            // S4-6: the reach area hides while you are lined up, whatever the shot line and carry settings.
            var fan = new FanModel();
            fan.Begin(Key(0f), 1, new Vector2(10f, 10f));
            fan.SetDirection(0, 0f, Samples(TerrainLayer.Fairway), null);
            Check(fan.ShowsFor(new Vector2(10f, 10f), true, false), "ball resting, not lined up: shown");
            Check(!fan.ShowsFor(new Vector2(10f, 10f), true, true), "lined up at the resting ball: hidden");

            // S2-3: the once-per-hole render line says how much of the time was on the main thread.
            var pair = new RenderPair(new Rect(0, 0, 10, 10), 4, 4, 1, 0);
            pair.AddReadbackMs(2.5);
            pair.AddReadbackMs(3.25);
            Check(Math.Abs(pair.ReadbackMs - 5.75) < 1e-9, "both layers' readback copies add up");
            string line = MapBuilder.RenderTimeLine(75.4, 5.75, "Range", 2554, 2479);
            Check(line == "Rendered the overhead view in 75 ms (main thread 5.8 ms; Range, 2554x2479).", "render line: " + line);
        }
    }
}
