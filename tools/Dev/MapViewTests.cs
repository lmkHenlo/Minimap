namespace Minimap.Dev
{
    /// <summary>The map style cycle.</summary>
    internal static partial class Tests
    {
        private static void MapViewTests()
        {
            Check(MapViews.Next(MapView.Drawn) == MapView.Satellite, "Drawn steps to Satellite");
            Check(MapViews.Next(MapView.Satellite) == MapView.Plain, "Satellite steps to Plain");
            Check(MapViews.Next(MapView.Plain) == MapView.Drawn, "Plain steps back to Drawn");
        }
    }
}
