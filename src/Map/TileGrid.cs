using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>A detail tile's place in its grid: column and row from the whole-hole map's south-west corner.</summary>
    internal readonly struct TileKey : System.IEquatable<TileKey>
    {
        internal readonly int X, Y;

        internal TileKey(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(TileKey other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is TileKey k && Equals(k);
        public override int GetHashCode() => (X * 397) ^ Y;
        public override string ToString() => X + "," + Y;
    }

    /// <summary>
    /// Sharp detail tiles laid over the whole-hole map when zoomed in close. The grid starts at the whole-hole
    /// map's south-west corner; each tile is <see cref="TilePx"/> square at <see cref="Level"/> metres per pixel and
    /// is built with an <see cref="Apron"/> of extra pixels round it, so its edges come out exactly as they would in
    /// one big map (no seams).
    /// </summary>
    internal sealed class TileGrid
    {
        internal const int DefaultTilePx = 256;
        /// <summary>Extra pixels built round each tile: everything composing its edge pixels reads.</summary>
        internal readonly int Apron;
        internal const float FinestLevel = 0.03125f;
        /// <summary>Tiles show when a whole-hole map pixel would cover more than this many screen pixels...</summary>
        private const float StretchLimit = 1.5f;
        /// <summary>...and, once showing, go only when it covers fewer than this, so easing zoom can't flicker them.</summary>
        private const float StretchOff = 1.2f;

        internal readonly Rect Extent;
        internal readonly float MetresPerPixel;
        internal readonly int TilePx;
        internal readonly float TileMetres;
        internal readonly int Columns, Rows;

        private Vector2 _sortCentre;
        private System.Comparison<TileKey> _byDistance; // made once, so sorting each frame allocates nothing

        private int ByDistance(TileKey a, TileKey b) =>
            (TileRect(a).center - _sortCentre).sqrMagnitude.CompareTo((TileRect(b).center - _sortCentre).sqrMagnitude);

        /// <param name="canopy">Leaves are shown: the apron also covers the canopy's softening.</param>
        internal TileGrid(Rect extent, float metresPerPixel, bool canopy, int tilePx = DefaultTilePx)
        {
            Extent = extent;
            MetresPerPixel = metresPerPixel;
            TilePx = tilePx;
            TileMetres = tilePx * metresPerPixel;
            Apron = MapRaster.ReachPixels(metresPerPixel, canopy) + 1;
            Columns = Mathf.Max(1, Mathf.CeilToInt(extent.width / TileMetres - 1e-4f));
            Rows = Mathf.Max(1, Mathf.CeilToInt(extent.height / TileMetres - 1e-4f));
        }

        /// <summary>
        /// The tiles' detail: about <see cref="MapDetail.Supersample"/> map pixels per screen pixel at the closest zoom (<paramref name="closestMetres"/>
        /// shown over <paramref name="viewPx"/> screen pixels), rounded to a power of two so a zoom step rarely
        /// changes it. 0 when the view has no size yet.
        /// </summary>
        internal static float Level(float closestMetres, float viewPx)
        {
            if (closestMetres <= 0f || viewPx <= 0f)
                return 0f;
            float level = Mathf.Pow(2f, Mathf.Round(Mathf.Log(closestMetres / viewPx / MapDetail.Supersample, 2f)));
            return Mathf.Max(level, FinestLevel);
        }

        /// <summary>
        /// While the whole-hole map is being built, tiles keep showing only if the grid belongs to the hole being
        /// built (rising water); a new hole's build shows none of the last hole's tiles.
        /// </summary>
        internal static bool ShowWhileBuilding(int gridGeneration, int holeGeneration) => gridGeneration == holeGeneration;

        /// <summary>
        /// The full map's tiles are built at its closest zoom's detail. They are worth building only once the view
        /// is zoomed in far enough that they cover it: when it needs at most 1.5x as many as are kept (the nearest
        /// ones are built), or twice as many to stay on once shown, so zooming across the line doesn't flicker.
        /// Further out, the whole-hole map shows; building there was the frame-rate drop of F35.
        /// </summary>
        internal static bool FullMapFits(int tilesNeeded, int limit, bool wasShown) =>
            tilesNeeded <= (wasShown ? limit * 2 : limit * 3 / 2);

        /// <summary>
        /// Time per frame for building tiles: a quarter of the frame (smoothed), capped by the MapBudgetMs setting and
        /// at least 0.25 ms (or the setting, if smaller), so a high frame rate loses about a fifth, not a third or more.
        /// </summary>
        internal static float TileBudgetMs(float settingMs, float frameMs) =>
            Mathf.Min(settingMs, Mathf.Max(0.25f, 0.25f * frameMs));

        /// <summary>
        /// Whether tiles at <paramref name="level"/> should show over a whole-hole map of <paramref name="baseMpp"/>
        /// at the current zoom: only when that map has noticeably fewer than <see cref="MapDetail.Supersample"/> map pixels
        /// per screen pixel and the tiles are really finer.
        /// </summary>
        internal static bool ShouldShow(float baseMpp, float level, float metresAcrossNow, float viewPx, bool wasShown = false)
        {
            if (level <= 0f || baseMpp <= 0f || metresAcrossNow <= 0f || viewPx <= 0f)
                return false;
            if (level * StretchLimit > baseMpp)
                return false;
            return baseMpp * viewPx / metresAcrossNow * MapDetail.Supersample > (wasShown ? StretchOff : StretchLimit);
        }

        internal Rect TileRect(TileKey key) =>
            new Rect(Extent.xMin + key.X * TileMetres, Extent.yMin + key.Y * TileMetres, TileMetres, TileMetres);

        /// <summary>An empty raster for the tile, its border included.</summary>
        internal MapRaster NewRaster(TileKey key)
        {
            int size = TilePx + 2 * Apron;
            return new MapRaster(size, size, MetresPerPixel, RasterOrigin(key));
        }

        /// <summary>A raster over samples kept from an earlier build of the same tile.</summary>
        internal MapRaster NewRaster(TileKey key, BigArray<byte> layer, BigArray<float> height) => NewRaster(key, layer, height, null, null);

        /// <summary>A raster over samples and cover (trees and structures; null if none) kept from an earlier build of the same tile.</summary>
        internal MapRaster NewRaster(TileKey key, BigArray<byte> layer, BigArray<float> height, BigArray<byte> cover, BigArray<byte> coverTop)
        {
            int size = TilePx + 2 * Apron;
            return new MapRaster(size, size, MetresPerPixel, RasterOrigin(key), layer, height, cover, coverTop);
        }

        private Vector2 RasterOrigin(TileKey key) => TileRect(key).min - new Vector2(Apron, Apron) * MetresPerPixel;

        /// <summary>The tile's own pixels from a composed tile raster (the border dropped), bottom row first.</summary>
        internal BigArray<Color32> Crop(BigArray<Color32> rasterOutput)
        {
            int size = TilePx + 2 * Apron;
            var tile = BigArray<Color32>.Unset(TilePx * TilePx);
            for (int y = 0; y < TilePx; y++)
                rasterOutput.Span.Slice((y + Apron) * size + Apron, TilePx).CopyTo(tile.Span.Slice(y * TilePx, TilePx));
            System.GC.KeepAlive(rasterOutput);
            return tile;
        }

        /// <summary>The tiles a circle of view touches, inside the map, nearest first (by tile centre).</summary>
        internal void Wanted(Vector2 centre, float radius, List<TileKey> into)
        {
            into.Clear();
            int x0 = Mathf.Max(0, Mathf.FloorToInt((centre.x - radius - Extent.xMin) / TileMetres));
            int x1 = Mathf.Min(Columns - 1, Mathf.FloorToInt((centre.x + radius - Extent.xMin) / TileMetres));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((centre.y - radius - Extent.yMin) / TileMetres));
            int y1 = Mathf.Min(Rows - 1, Mathf.FloorToInt((centre.y + radius - Extent.yMin) / TileMetres));
            float r2 = radius * radius;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                Rect t = TileRect(new TileKey(x, y));
                var nearest = new Vector2(Mathf.Clamp(centre.x, t.xMin, t.xMax), Mathf.Clamp(centre.y, t.yMin, t.yMax));
                if ((nearest - centre).sqrMagnitude <= r2)
                    into.Add(new TileKey(x, y));
            }
            _sortCentre = centre;
            into.Sort(_byDistance ?? (_byDistance = ByDistance));
        }
    }

    /// <summary>Keeps at most a set number of tiles, dropping the least recently used.</summary>
    internal sealed class TileLru<T>
    {
        private readonly int _capacity;
        private readonly System.Action<T> _release;
        private readonly Dictionary<TileKey, LinkedListNode<(TileKey key, T value)>> _map = new Dictionary<TileKey, LinkedListNode<(TileKey, T)>>();
        private readonly LinkedList<(TileKey key, T value)> _order = new LinkedList<(TileKey, T)>();

        internal TileLru(int capacity, System.Action<T> release)
        {
            _capacity = Mathf.Max(1, capacity);
            _release = release;
        }

        internal int Count => _map.Count;

        /// <summary>Every stored value, most recently used first (doesn't change the order).</summary>
        internal IEnumerable<T> Values
        {
            get
            {
                foreach ((TileKey _, T value) in _order)
                    yield return value;
            }
        }

        internal bool TryGet(TileKey key, out T value)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _order.Remove(node);
                _order.AddFirst(node);
                value = node.Value.value;
                return true;
            }
            value = default;
            return false;
        }

        internal void Put(TileKey key, T value)
        {
            if (_map.TryGetValue(key, out var old))
            {
                _order.Remove(old);
                _map.Remove(key);
                _release?.Invoke(old.Value.value);
            }
            _map[key] = _order.AddFirst((key, value));
            while (_map.Count > _capacity)
            {
                LinkedListNode<(TileKey key, T value)> last = _order.Last;
                _order.RemoveLast();
                _map.Remove(last.Value.key);
                _release?.Invoke(last.Value.value);
            }
        }

        internal void Clear()
        {
            foreach ((TileKey _, T value) in _order)
                _release?.Invoke(value);
            _order.Clear();
            _map.Clear();
        }
    }
}
