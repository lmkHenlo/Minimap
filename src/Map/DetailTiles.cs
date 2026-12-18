using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Sharp tiles laid over the whole-hole map when zoomed in close, built a little per frame for the area in view
    /// (nearest first) after the whole-hole map is done. Kept in memory (least recently used dropped first) and saved
    /// to disk. The view asks for what it needs with <see cref="Request"/> and draws <see cref="Shown"/>.
    /// </summary>
    internal static class DetailTiles
    {
        /// <summary>Tiles kept in memory: 256 px with mipmaps is about 350 KB each.</summary>
        private const int Capacity = 96;
        /// <summary>Extra room round the view, so tiles are ready a little before they scroll in.</summary>
        private const float Margin = 1.15f;
        /// <summary>Tiles redraw only every 25 cm of water (each is costly); the whole-hole map follows finer steps.</summary>
        internal const float WaterStep = 0.25f;

        internal sealed class Tile
        {
            internal Texture2D Texture;
            internal Rect World;
            internal int WaterKey;
            internal float Since;
            /// <summary>The ground samples, kept while the tile is in view so a new water level is just a redraw.</summary>
            internal byte[] Layer;
            internal float[] Height;
            /// <summary>The trees and structures found with those samples (null if none were looked for); they never move.</summary>
            internal byte[] Cover;
            internal byte[] CoverTop;
            internal int WantedFrame;
        }

        /// <summary>The tiles to draw this frame (empty when none should show).</summary>
        internal static readonly List<Tile> Shown = new List<Tile>();

        /// <summary>A grid and its tiles at one detail level, for the current hole.</summary>
        private sealed class LevelTiles
        {
            internal TileGrid Grid;
            internal TileLru<Tile> Tiles;
            internal string HoleKey;
        }

        // The last two levels are kept, so switching between the minimap and the full map's close zoom (each with
        // its own level) keeps both sets of tiles instead of reloading them each time.
        private static readonly LevelSlots<LevelTiles> Levels = new LevelSlots<LevelTiles>(2, l => l.Tiles.Clear());
        private static LevelTiles _active;
        private static TileLru<Tile> Tiles => _active.Tiles;
        private static TileGrid Grid => _active?.Grid;
        private static readonly List<TileKey> Wanted = new List<TileKey>();
        private static readonly Stopwatch Budget = new Stopwatch();

        private static int _gridGeneration = -1, _gridStyle;
        private static Rect _gridExtent;

        private static BakeJob _job;
        /// <summary>The running job's trees-and-structures pass, if it has one (to tell its failures apart).</summary>
        private static CoverSampler _jobCover;
        private static TileKey _jobTile;
        private static Tile _jobReplaces;
        private static int _jobWater;
        /// <summary>The style key the running job draws with (checked against the grid's key before saving).</summary>
        private static int _jobStyle;
        private static IEnumerator<bool> _steps;
        /// <summary>The hole whose tiles failed to draw: none more are built for it (the whole-hole map still shows).</summary>
        private static int _failedGeneration = -1;

        private static bool _show;
        private static Vector2 _centre;
        private static float _radius, _level;
        private static bool _fullMap, _fullMapFitting;
        private static float _frameMs;
        private const int WantedLimit = Capacity * 3 / 4;

        /// <summary>
        /// Called by the view every frame: the world point at the map's centre, the radius (metres) that covers the
        /// whole map, the detail level wanted, whether tiles should show at all at the current zoom, and whether
        /// this is the full map (whose tiles wait until the view is zoomed in far enough, see TileGrid.FullMapFits).
        /// </summary>
        internal static void Request(Vector2 centre, float radius, float level, bool show, bool fullMap = false)
        {
            _centre = centre;
            _radius = radius * Margin;
            _level = level;
            _show = show;
            _fullMap = fullMap;
        }

        internal static void Shutdown()
        {
            CancelJob();
            Levels.Clear();
            _active = null;
            _gridGeneration = -1;
            Shown.Clear();
        }

        /// <summary>Builds tiles within this frame's budget. Runs only once the whole-hole map is finished.</summary>
        internal static void Tick()
        {
            float dt = Time.unscaledDeltaTime * 1000f;
            _frameMs = _frameMs <= 0f ? dt : Mathf.Lerp(_frameMs, dt, 0.1f);
            Shown.Clear();
            // A job for a hole that is gone is dropped at once, so its cover pass frees what it holds.
            if (_job != null && _job.Generation != HoleContext.Generation)
                CancelJob();
            if (!_show || HoleContext.Hole == null || MapBuilder.Current == null)
                return;
            // While the whole-hole map is being (re)drawn - rising water - keep showing tiles but build none,
            // and leave the grid alone so nothing is thrown away.
            bool building = MapBuilder.Building;
            if (!building && !EnsureGrid())
                return;
            if (Grid == null)
                return;

            int water = WaterKey();
            Grid.Wanted(_centre, _radius, Wanted);
            if (_fullMap)
            {
                _fullMapFitting = TileGrid.FullMapFits(Wanted.Count, WantedLimit, _fullMapFitting);
                if (!_fullMapFitting)
                    return; // not zoomed in far enough yet: the whole-hole map shows
            }
            else
                _fullMapFitting = false;
            if (Wanted.Count > WantedLimit)
                Wanted.RemoveRange(WantedLimit, Wanted.Count - WantedLimit);

            // Draw what is ready (including tiles from an older water level, until their replacement is done).
            int frame = Time.frameCount;
            foreach (TileKey key in Wanted)
                if (Tiles.TryGet(key, out Tile tile))
                {
                    tile.WantedFrame = frame;
                    Shown.Add(tile);
                }
            // Samples are only worth keeping for tiles in view.
            foreach (Tile t in Tiles.Values)
                if (t.WantedFrame != frame && t.Layer != null)
                {
                    t.Layer = null;
                    t.Height = null;
                    t.Cover = null;
                    t.CoverTop = null;
                }
            if (building || _failedGeneration == HoleContext.Generation)
                return;

            Budget.Restart();
            float budgetMs = TileGrid.TileBudgetMs(Settings.MapBudgetMs.Value, _frameMs);
            while (Budget.Elapsed.TotalMilliseconds < budgetMs)
            {
                if (_job != null)
                {
                    if (_steps.MoveNext())
                        return; // out of time this frame
                    if (!FinishJob())
                        return; // the style changed: the grid is keyed afresh next frame before more tiles start
                    continue;
                }
                if (!StartNext(water))
                    return; // everything in view is ready
            }
        }

        /// <summary>Starts (or loads from disk) the nearest wanted tile that is missing or out of date.</summary>
        private static bool StartNext(int water)
        {
            foreach (TileKey key in Wanted)
            {
                Tiles.TryGet(key, out Tile have);
                if (have != null && have.WaterKey == water)
                    continue;
                string path = MapCache.TilePath(_active.HoleKey, key, water);
                if (MapCache.TryLoadFile(path, out Texture2D loaded))
                {
                    try
                    {
                        TouchFile(path);
                        Store(key, loaded, water, null, have);
                    }
                    catch
                    {
                        Object.Destroy(loaded); // not stored, so nothing else would free it
                        throw;
                    }
                    return true;
                }
                // Same tile at an older water level with its samples (and cover) kept: just redraw. Otherwise sample afresh.
                bool redraw = have != null && have.Layer != null;
                MapRaster raster = redraw ? Grid.NewRaster(key, have.Layer, have.Height, have.Cover, have.CoverTop) : Grid.NewRaster(key);
                int generation = HoleContext.Generation;
                System.Func<int, int, (byte, float)> sample = null;
                if (!redraw)
                    sample = (x, y) =>
                    {
                        Vector2 p = raster.PixelCentreWorld(x, y);
                        return TerrainSampler.Sample(p.x, p.y);
                    };
                // Tiles are small: trees and structures are added in the same job; a redraw keeps the ones it found.
                MapStyle style = MapBuilder.CurrentStyle();
                bool coverWanted = (style.Foliage || style.Structures) && !raster.HasCover;
                _jobCover = coverWanted ? new CoverSampler(raster, CoverLayers.Current) : null;
                _job = new BakeJob(generation, raster, sample, style, HoleContext.Polygons, () => MapBuilder.StillValid(generation),
                                   cover: _jobCover);
                _jobStyle = MapBuilder.StyleKey(style);
                _jobTile = key;
                _jobReplaces = have;
                _jobWater = water;
                _steps = _job.Steps(Budget, TileGrid.TileBudgetMs(Settings.MapBudgetMs.Value, _frameMs)).GetEnumerator();
                return true;
            }
            return false;
        }

        /// <summary>Whether a tile drawn with <paramref name="jobStyleKey"/> may be kept and saved under a grid keyed by <paramref name="gridStyleKey"/>.</summary>
        internal static bool MaySaveTile(int jobStyleKey, int gridStyleKey) => jobStyleKey == gridStyleKey;

        /// <summary>Takes in the finished job's tile; false when the style changed (cover failed) and no more should start this frame.</summary>
        private static bool FinishJob()
        {
            BakeJob job = _job;
            CoverSampler cover = _jobCover;
            _job = null;
            _jobCover = null;
            _steps = null;
            Tile replaces = _jobReplaces;
            _jobReplaces = null;
            if (job.Error != null)
            {
                // A failed trees-and-structures pass turns them off for the session; the tiles then start over
                // without them (the style changes), so they are not turned off for the hole.
                if (cover != null && ReferenceEquals(job.Error, cover.Error))
                {
                    CoverLayers.Disable($"Trees and structures could not be added to the map: {job.Error}");
                    return false;
                }
                // Retrying would fail the same way every frame; the whole-hole map still shows.
                _failedGeneration = job.Generation;
                Plugin.Log.LogWarning($"Detail tiles are off for this hole: a tile could not be drawn ({job.Error.GetType().Name}: {job.Error.Message}).");
                return true;
            }
            if (!job.Completed || !MapBuilder.StillValid(job.Generation) || Grid == null)
                return true;
            // Never keep or save a tile under a key made for another style (e.g. drawn without cover for a cover grid).
            if (!MaySaveTile(_jobStyle, _gridStyle))
                return false;
            var tex = new Texture2D(Grid.TilePx, Grid.TilePx, TextureFormat.RGBA32, true);
            MapCache.Prepare(tex);
            Color32[] pixels = Grid.Crop(job.Output);
            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            MapCache.SaveInBackground(MapCache.TilePath(_active.HoleKey, _jobTile, _jobWater), pixels, Grid.TilePx, Grid.TilePx);
            Store(_jobTile, tex, _jobWater, job.Raster, replaces);
            return true;
        }

        /// <summary>
        /// Stores a finished tile. A replacement (new water level) takes over in place without fading in again;
        /// only a tile new to the view fades in.
        /// </summary>
        private static void Store(TileKey key, Texture2D tex, int water, MapRaster samples, Tile replaces)
        {
            bool sameTile = replaces != null && Tiles.TryGet(key, out Tile current) && ReferenceEquals(current, replaces);
            Tiles.Put(key, new Tile
            {
                Texture = tex,
                World = Grid.TileRect(key),
                WaterKey = water,
                Since = sameTile ? replaces.Since : Time.unscaledTime,
                Layer = samples?.Layer,
                Height = samples?.Height,
                Cover = samples?.Cover,
                CoverTop = samples?.CoverTop,
                WantedFrame = sameTile ? replaces.WantedFrame : 0,
            });
        }

        /// <summary>
        /// Makes sure the grid matches the current hole, whole-hole map, detail level and style; otherwise starts over.
        /// Returns false when there is no usable level.
        /// </summary>
        private static bool EnsureGrid()
        {
            if (_level <= 0f)
                return false;
            int style = MapBuilder.StyleKey(MapBuilder.CurrentStyle());
            Rect extent = MapBuilder.CurrentWorldRect;
            if (_gridGeneration != HoleContext.Generation || _gridExtent != extent || _gridStyle != style)
            {
                // A new hole, whole-hole map or style: every level's tiles are out of date.
                CancelJob();
                Levels.Clear();
                _active = null;
                _gridGeneration = HoleContext.Generation;
                _gridExtent = extent;
                _gridStyle = style;
                MapCache.PruneTilesInBackground(MapCache.TileFolderLimitBytes);
            }
            if (_active != null && Mathf.Approximately(_active.Grid.MetresPerPixel, _level))
                return true;

            CancelJob();
            float level = _level;
            _active = Levels.Get(level, () => new LevelTiles
            {
                // The style key includes the leaves setting, so the grid is made again when it changes.
                Grid = new TileGrid(extent, level, MapBuilder.CurrentStyle().Foliage),
                Tiles = new TileLru<Tile>(Capacity, t => Object.Destroy(t.Texture)),
                HoleKey = MapCache.Key(HoleContext.SceneName, Application.version, HoleContext.Cup, level, style),
            }, out bool made);
            if (made)
                Plugin.Log.LogInfo($"Detail tiles for {HoleContext.SceneName} at {level:0.###} m/px ({_active.Grid.Columns}x{_active.Grid.Rows} possible).");
            return true;
        }

        /// <summary>The water state a tile was drawn for: the main level (in steps) and which reading of the pools.</summary>
        internal static int WaterKey() => Mathf.RoundToInt(HoleContext.WaterHeight / WaterStep) * 1000 + (HoleContext.PoolsKey & 0x7fffffff) % 1000;

        private static void CancelJob()
        {
            _job?.Cancel();
            _job = null;
            _jobCover = null;
            _steps = null;
            _jobReplaces = null;
        }

        /// <summary>Marks a saved tile as recently used, so tidying deletes the oldest-used tiles first.</summary>
        private static void TouchFile(string path)
        {
            try
            {
                File.SetLastWriteTimeUtc(path, System.DateTime.UtcNow);
            }
            catch (System.Exception)
            {
                // Only affects which tiles are tidied first (e.g. a read-only or locked file).
            }
        }
    }
}
