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

            CoverMasks? reading = null;
            CoverLayers.TestReader = () => reading;
            Check(!CoverLayers.Works, "game not loaded: layers unavailable");
            reading = m;
            Check(CoverLayers.Works, "game loaded later in the same hole: works, since unavailable was neither cached nor a failure");
            CoverLayers.ResetForTests();

            CoverLayers.TestReader = () => throw new System.InvalidOperationException("boom");
            Check(!CoverLayers.Works, "a real exception turns the feature off");
            CoverLayers.TestReader = () => m;
            Check(!CoverLayers.Works, "and it stays off");
            CoverLayers.ResetForTests();

            // A hole's map being built without the layers says so once per session.
            CoverLayers.TestReader = () => m;
            Check(!CoverLayers.ReportMissingLayers(true), "layers found: nothing to say");
            CoverLayers.ResetForTests();
            CoverLayers.TestReader = () => CoverLayers.From(0, 1 << 14, 0, 8);
            Check(!CoverLayers.ReportMissingLayers(false), "trees and structures not wanted: nothing to say");
            Check(CoverLayers.ReportMissingLayers(true), "a layer missing when a map is built: said");
            Check(!CoverLayers.ReportMissingLayers(true), "and only once");
            CoverLayers.ResetForTests();
            CoverLayers.TestReader = () => null;
            Check(CoverLayers.ReportMissingLayers(true), "the layer settings unavailable while a hole's map is built: said");
            CoverLayers.ResetForTests();
            CoverLayers.Disable("test");
            Check(!CoverLayers.ReportMissingLayers(true), "turned off by a failure: that was already said");
            CoverLayers.ResetForTests();

            Check(CoverLayers.From(1, 1 << 14, 0, 32).Solid == 0 && CoverLayers.From(1, 1 << 14, 0, -1).Raised == 0, "a layer outside 0..31 gives empty masks");
        }
    }
}
