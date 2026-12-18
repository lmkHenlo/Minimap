namespace Minimap.Dev
{
    /// <summary>Turning the game's layer masks into the three masks the cover sampler casts against.</summary>
    internal static partial class Tests
    {
        private static void CoverLayersTests()
        {
            CoverMasks m = CoverLayers.From(1 << 23, (1 << 6) | (1 << 8) | (1 << 14), 1 << 6, 8);
            Check(m.Solid == 1 << 14 && m.Raised == 1 << 8 && m.Foliage == 1 << 23, "1.5.0's layers: scenery 14, raised 8, leaves 23");
            Check(CoverLayers.From(0, 1 << 6, 1 << 6, 8).Solid == 0, "no scenery layer left: nothing solid to look for");

            CoverLayers.ResetForTests();
            CoverLayers.SetForTests(m);
            Check(CoverLayers.Works, "layers work before anything breaks");
            CoverLayers.Disable("test");
            Check(!CoverLayers.Works, "Disable turns the feature off for the session");
            CoverLayers.Disable("test again");
            Check(!CoverLayers.Works, "a second Disable keeps it off");
            CoverLayers.ResetForTests();
        }
    }
}
