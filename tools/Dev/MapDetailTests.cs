namespace HenlosMinimap.Dev
{
    /// <summary>How finely the map is baked: matched to the closest zoom, or a fixed override.</summary>
    internal static partial class Tests
    {
        private static void MapDetailTests()
        {
            Check(Near(MapDetail.MetresPerPixel(0f, 160f, 317f), 0.5f), "auto: 160 m shown over 317 px bakes at 0.5 m/px");
            Check(Near(MapDetail.MetresPerPixel(0f, 160f, 310f), 0.5f) && Near(MapDetail.MetresPerPixel(0f, 160f, 325f), 0.5f),
                "auto detail is rounded, so a slightly resized minimap does not rebuild the map");
            Check(Near(MapDetail.MetresPerPixel(0f, 60f, 1000f), MapDetail.Finest), "auto never goes finer than the finest detail");
            Check(Near(MapDetail.MetresPerPixel(0f, 600f, 100f), MapDetail.Coarsest), "auto never goes coarser than the coarsest detail");
            Check(Near(MapDetail.MetresPerPixel(0f, 160f, 0f), MapDetail.Fallback), "no minimap size yet: the fallback detail");
            Check(Near(MapDetail.MetresPerPixel(0.75f, 60f, 1000f), 0.75f), "a set override is used as is");
            Check(Near(MapDetail.MetresPerPixel(0.1f, 160f, 317f), MapDetail.Finest), "an override finer than allowed is clamped");
            Check(Near(MapDetail.FitSide(1000f, 0.25f), 1000f / MapDetail.MaxSide), "a hole too big for the finest detail is coarsened to fit 2048 px");
            Check(Near(MapDetail.FitSide(300f, 0.25f), 0.25f), "a hole that fits keeps its detail");
        }

    }
}
