namespace HenlosMinimap.Dev
{
    /// <summary>The map follows rising water and lava in fine steps; detail tiles keep a coarse step (each is costly).</summary>
    internal static partial class Tests
    {
        private static void WaterStepTests()
        {
            Check(Near(Settings.WaterStepMetres.Value, 0.05f), "the water step is 5 cm by default");
            Check(HoleContext.WaterCheckSeconds <= 0.1f, $"the level is checked at least 10 times a second ({HoleContext.WaterCheckSeconds} s)");
            Check(HoleContext.LevelMoved(1.0f, 1.06f, 0.05f), "a 6 cm rise is followed");
            Check(!HoleContext.LevelMoved(1.0f, 1.04f, 0.05f), "a 4 cm rise waits for the next step");
            Check(HoleContext.LevelMoved(1.0f, 0.94f, 0.05f), "falling is followed too");
            Check(Near(DetailTiles.WaterStep, 0.25f), "detail tiles still redraw every 25 cm");

            var stats = new RecolourStats();
            Check(stats.Summary("Gatehouse") == null, "no recolours: nothing to report");
            stats.Add(3f, 150f, inPlace: false);
            stats.Add(5f, 250f, inPlace: true);
            string line = stats.Summary("Gatehouse");
            Check(stats.Count == 2 && Near(stats.MaxUploadMs, 5f), $"recolours are counted with their slowest upload ({stats.Count}, {stats.MaxUploadMs} ms)");
            Check(line != null && line.Contains("Gatehouse") && line.Contains("2 ") && line.Contains("4.0 ms") && line.Contains("5.0 ms") && line.Contains("200 ms"),
                  $"the summary gives the count, average and slowest upload, and the colouring time ('{line}')");
            Check(line != null && line.Contains("1 shoreline-only"), $"and how many only redrew the shoreline ('{line}')");
            stats.Reset();
            Check(stats.Count == 0 && stats.Summary("x") == null, "and starts again for the next hole");
        }
    }
}
