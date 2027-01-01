namespace Minimap
{
    /// <summary>How the map is drawn: its own colours with real trees and structures, the view from above, or its own colours alone.</summary>
    internal enum MapView
    {
        Drawn,
        Satellite,
        Plain,
    }

    /// <summary>Steps through the map styles.</summary>
    internal static class MapViews
    {
        /// <summary>The style after <paramref name="v"/>: Drawn, Satellite, Plain, then Drawn again.</summary>
        internal static MapView Next(MapView v) =>
            v == MapView.Drawn ? MapView.Satellite : v == MapView.Satellite ? MapView.Plain : MapView.Drawn;
    }
}
