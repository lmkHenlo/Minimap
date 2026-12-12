namespace HenlosMinimap.Dev
{
    /// <summary>
    /// F35: the full map builds sharp tiles only once zoomed in far enough for them to cover the view, and tile
    /// building takes at most about a quarter of each frame, so high frame rates drop much less.
    /// </summary>
    internal static partial class Tests
    {
        private static void TileGateTests()
        {
            // 72 tiles can be kept in view; a view needing up to 1.5x that still gets the nearest 72.
            Check(TileGrid.FullMapFits(45, 72, false), "closest zoom, 45 tiles: tiles");
            Check(TileGrid.FullMapFits(100, 72, false), "a wide view needing 100 (under 1.5x the limit): tiles in the middle");
            Check(!TileGrid.FullMapFits(460, 72, false), "a few zoom ticks in, 460 tiles of 8 m: none, the whole-hole map shows");
            Check(TileGrid.FullMapFits(130, 72, true) && !TileGrid.FullMapFits(130, 72, false),
                  "just past the line: kept while shown, not started (no flicker while zooming)");
            Check(!TileGrid.FullMapFits(160, 72, true), "well past it: tiles stop");

            Check(Near(TileGrid.TileBudgetMs(2f, 3.2f), 0.8f), "at 312 fps (3.2 ms frames) tiles take a quarter: 0.8 ms, not 2");
            Check(Near(TileGrid.TileBudgetMs(2f, 16.7f), 2f), "at 60 fps the setting's 2 ms is the cap");
            Check(Near(TileGrid.TileBudgetMs(2f, 0.5f), 0.25f), "never under 0.25 ms, so tiles still come in at very high frame rates");
            Check(Near(TileGrid.TileBudgetMs(0.1f, 3f), 0.1f), "a smaller setting wins");
            Check(Near(TileGrid.TileBudgetMs(2f, 0f), 0.25f), "no frame time yet: the floor");
        }
    }
}
