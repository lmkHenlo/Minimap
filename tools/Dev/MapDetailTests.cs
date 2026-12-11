namespace HenlosMinimap.Dev
{
    /// <summary>How finely the map is baked: matched to the closest zoom, or a fixed override.</summary>
    internal static partial class Tests
    {
        private static void MapDetailTests()
        {
            Check(Near(MapDetail.MetresPerPixel(0f, 160f, 317f), 0.25f), "auto: 160 m shown over 317 px bakes at 0.25 m/px (two map pixels per screen pixel)");
            Check(Near(MapDetail.MetresPerPixel(0f, 160f, 310f), 0.25f) && Near(MapDetail.MetresPerPixel(0f, 160f, 325f), 0.25f),
                "auto detail is rounded, so a slightly resized minimap does not rebuild the map");
            Check(Near(MapDetail.MetresPerPixel(0f, 60f, 1000f), MapDetail.Finest), "auto never goes finer than the finest detail");
            Check(Near(MapDetail.MetresPerPixel(0f, 600f, 100f), MapDetail.Coarsest), "auto never goes coarser than the coarsest detail");
            Check(Near(MapDetail.MetresPerPixel(0f, 160f, 0f), MapDetail.Fallback), "no minimap size yet: the fallback detail");
            Check(Near(MapDetail.MetresPerPixel(0.75f, 60f, 1000f), 0.75f), "a set override is used as is");
            Check(Near(MapDetail.Finest, 0.1f) && Near(MapDetail.MetresPerPixel(0.1f, 160f, 317f), 0.1f), "0.1 m/px is allowed");
            Check(Near(MapDetail.MetresPerPixel(0.05f, 160f, 317f), MapDetail.Finest), "an override finer than allowed is clamped");
            // Automatic detail follows the screen only: changing the zoom or the minimap's size never rebuilds saved maps.
            Check(Near(MapDetail.ForScreen(0f, 1440f), 0.25f), "auto at 1440p: 0.25 m/px (the default 160 m over 22% of the screen)");
            Check(Near(MapDetail.ForScreen(0f, 1080f), MapDetail.MetresPerPixel(0f, 160f, 1080f * 0.22f)), "auto at 1080p uses the same defaults");
            Check(Near(MapDetail.ForScreen(0.5f, 1440f), 0.5f), "an override still wins");
            Check(MapDetail.MaxSide == 4096 && Near(MapDetail.FitSide(2000f, 0.25f), 2000f / 4096f), "a hole too big for the detail is coarsened to fit 4096 px");
            Check(Near(MapDetail.FitSide(1000f, 0.25f), 0.25f), "a 1000 m hole keeps 0.25 m/px (4000 px)");
            Check(Near(MapDetail.FitSide(300f, 0.25f), 0.25f), "a hole that fits keeps its detail");
        }

    }
}
