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
    /// In the Drawn and Satellite styles each tile is also rendered from above at its own rect (see
    /// <see cref="TileStyleJob"/>) and shown only once composed; Plain tiles are the drawn tiles alone.
    /// </summary>
    internal static class DetailTiles
    {
        /// <summary>Tiles kept in memory: 256 px with mipmaps is about 350 KB each.</summary>
        private const int Capacity = 96;
        /// <summary>Extra room round the view, so tiles are ready a little before they scroll in.</summary>
        private const float Margin = 1.15f;
        /// <summary>Tiles redraw only every 25 cm of water (each is costly); the whole-hole map follows finer steps.</summary>
        internal const float WaterStep = 0.25f;

        /// <summary>The water key of tiles made without the lava, which is then drawn over them live (no real level comes near it).</summary>
        internal const int NoLavaKey = int.MinValue;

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
            /// <summary>The key of this level's saved tile renders (the same for every style: renders don't depend on it).</summary>
            internal string RenderKey;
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
        /// <summary>Stands for the style in tile render keys: renders depend only on the hole, detail, water and render version.</summary>
        private const int RenderKeyStyle = -RenderCache.RenderVersion;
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

        /// <summary>The running tile's style step (Drawn or Satellite; null for Plain), with what its tile is stored with.</summary>
        private static TileStyleJob _style;
        private static MapRaster _styleSamples;
        private static Tile _styleReplaces;
        /// <summary>The hole on which a tile's render broke: its tiles are plain from then on (the whole-hole map's style still shows).</summary>
        private static int _styleFailedGeneration = -1;
        /// <summary>How many times each tile's render pair was dropped at this level and water level (see <see cref="AfterStyleFailure"/>).</summary>
        private static readonly Dictionary<TileKey, int> Drops = new Dictionary<TileKey, int>();
        /// <summary>Tiles found missing from disk at this level and water level, so a wait doesn't look for them every frame.</summary>
        private static readonly HashSet<TileKey> NotOnDisk = new HashSet<TileKey>();
        private static int _memoWater;
        private static LevelTiles _memoLevel;
        /// <summary>Tries at a tile's render (at one water level) before that tile is left to the whole-hole map.</summary>
        internal const int TileRenderTries = 2;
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

        /// <summary>
        /// The plugin's per-frame step for the tiles. If it fails, <see cref="Shutdown"/> clears what it was showing,
        /// so old tiles aren't drawn over later holes. <paramref name="body"/> stands in for <see cref="Tick"/> in tests.
        /// </summary>
        internal static GuardedStep MakeStep(System.Action body = null) => new GuardedStep("detail tiles", body ?? Tick, Shutdown);

        internal static void Shutdown()
        {
            Shown.Clear(); // first, so nothing old is drawn even if the rest throws
            CancelJob();
            Levels.Clear();
            _active = null;
            _gridGeneration = -1;
            Drops.Clear();
            NotOnDisk.Clear();
            _memoLevel = null;
        }

        /// <summary>Builds tiles within this frame's budget. Runs only once the whole-hole map is finished.</summary>
        internal static void Tick()
        {
            float dt = Time.unscaledDeltaTime * 1000f;
            _frameMs = _frameMs <= 0f ? dt : Mathf.Lerp(_frameMs, dt, 0.1f);
            Shown.Clear();
            // A job for a hole that is gone is dropped at once, so its cover pass frees what it holds.
            if ((_job != null && _job.Generation != HoleContext.Generation) || (_style != null && _style.Generation != HoleContext.Generation))
                CancelJob();
            if (!_show || HoleContext.Hole == null || MapBuilder.Current == null)
                return;
            // While the whole-hole map is being (re)drawn - rising water - keep showing tiles but build none,
            // and leave the grid alone so nothing is thrown away. A new hole's map being built shows none: the grid
            // is still the last hole's.
            bool building = MapBuilder.Building;
            if (building && !TileGrid.ShowWhileBuilding(_gridGeneration, HoleContext.Generation))
                return;
            if (!building && !EnsureGrid())
                return;
            if (Grid == null)
                return;

            // Where the lava is drawn live it goes over the tiles too: they are made once without it, for every level.
            bool follows = MapBuilder.FollowsLava;
            int water = follows ? NoLavaKey : WaterKey();
            if (water != _memoWater || !ReferenceEquals(_memoLevel, _active))
            {
                Drops.Clear();
                NotOnDisk.Clear();
                _memoWater = water;
                _memoLevel = _active;
            }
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
                    if (ShowTile(follows, tile.WaterKey))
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
            if (building || _failedGeneration == HoleContext.Generation || MapBuilder.AboutToFollowLava)
                return;
            if (!follows && MapBuilder.WaterMoving && TileStyleJob.Wanted(CurrentTileView()))
                return; // each tile would have to be rendered again before it was done

            Budget.Restart();
            float budgetMs = TileGrid.TileBudgetMs(Settings.MapBudgetMs.Value, _frameMs);
            // The style step's waiting (saved render, render, workers) moves on alongside the drawing.
            _style?.Step();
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
                if (_style != null)
                {
                    _style.Step();
                    if (FinishStyle())
                        continue;
                    if (_style == null)
                        return; // its render broke: the grid is keyed afresh (plain) next frame
                    // Still waiting for its render or composition: tiles already composed on disk load meanwhile.
                    if (!StartNext(water, cachedOnly: true))
                        return;
                    continue;
                }
                if (!StartNext(water))
                    return; // everything in view is ready
            }
        }

        /// <summary>
        /// Starts (or loads from disk) the nearest wanted tile that is missing or out of date; with
        /// <paramref name="cachedOnly"/> (while a tile waits for its render) only loads one saved on disk.
        /// </summary>
        private static bool StartNext(int water, bool cachedOnly = false)
        {
            foreach (TileKey key in Wanted)
            {
                Tiles.TryGet(key, out Tile have);
                if (have != null && have.WaterKey == water)
                    continue;
                if (Drops.TryGetValue(key, out int drops) && drops >= TileRenderTries)
                    continue; // its render kept being dropped: the whole-hole map shows there at this water level
                bool knownMissing = NotOnDisk.Contains(key);
                if (cachedOnly && !MayLoadCachedWhileWaiting(key, _jobTile, knownMissing))
                    continue;
                string path = MapCache.TilePath(_active.HoleKey, key, water);
                if (knownMissing || !MapCache.TryLoadFile(path, out Texture2D loaded))
                {
                    NotOnDisk.Add(key);
                    if (cachedOnly)
                        continue;
                }
                else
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
                int generation = HoleContext.Generation;
                MapStyle style = MapBuilder.CurrentStyle();
                if (water == NoLavaKey)
                    style = LavaPicture.AtLevel(style, LavaPicture.Below);
                // The tile's own style and map style, checked against the grid's key before it is kept.
                MapView view = CurrentTileView();
                _jobStyle = GridKey(MapBuilder.StyleKey(style), view);
                _jobTile = key;
                _jobReplaces = have;
                _jobWater = water;
                if (TileStyleJob.Wanted(view))
                {
                    Rect world = Grid.TileRect(key);
                    BoundaryShape boundary = view == MapView.Satellite && style.Boundary
                        ? new BoundaryShape(Grid.TilePx, Grid.TilePx, Grid.MetresPerPixel, world.min, HoleContext.Polygons)
                        : null;
                    _style = new TileStyleJob(view, generation, water, world, Grid.TilePx, style.Night, boundary,
                                              RenderCache.TilePath(_active.RenderKey, key, water),
                                              water == NoLavaKey ? SceneRender.RequestWithoutLava : (System.Func<Rect, int, int, int, int, RenderPair>)null);
                    _styleReplaces = have;
                    _styleSamples = null;
                    if (!_style.NeedsDrawn)
                        return true; // Satellite: the render alone makes the tile
                }
                // Same tile at an older water level with its samples (and cover) kept: just redraw. Otherwise sample afresh.
                bool redraw = have != null && have.Layer != null;
                MapRaster raster = redraw ? Grid.NewRaster(key, have.Layer, have.Height, have.Cover, have.CoverTop) : Grid.NewRaster(key);
                System.Func<int, int, (byte, float)> sample = null;
                if (!redraw)
                    sample = (x, y) =>
                    {
                        Vector2 p = raster.PixelCentreWorld(x, y);
                        return TerrainSampler.Sample(p.x, p.y);
                    };
                // Tiles are small: trees and structures are added in the same job; a redraw keeps the ones it found.
                bool coverWanted = (style.Foliage || style.Structures) && !raster.HasCover;
                _jobCover = coverWanted ? new CoverSampler(raster, CoverLayers.Current) : null;
                _job = new BakeJob(generation, raster, sample, style, HoleContext.Polygons, () => MapBuilder.StillValid(generation),
                                   cover: _jobCover);
                _steps = _job.Steps(Budget, TileGrid.TileBudgetMs(Settings.MapBudgetMs.Value, _frameMs)).GetEnumerator();
                return true;
            }
            return false;
        }

        /// <summary>Whether a finished tile is drawn: one without lava only where the lava is drawn live, and there no other.</summary>
        internal static bool ShowTile(bool lavaDrawnLive, int waterKey) => lavaDrawnLive == (waterKey == NoLavaKey);

        /// <summary>Whether a tile drawn with <paramref name="jobStyleKey"/> may be kept and saved under a grid keyed by <paramref name="gridStyleKey"/>.</summary>
        internal static bool MaySaveTile(int jobStyleKey, int gridStyleKey) => jobStyleKey == gridStyleKey;

        /// <summary>
        /// The tile grid's key: the drawn style's key, plus the map style for Drawn and Satellite, so a style switch starts
        /// a fresh grid and each style saves its own tiles. Plain keeps the drawn key, so Plain tiles are today's tiles.
        /// </summary>
        internal static int GridKey(int styleKey, MapView view) =>
            view == MapView.Plain ? styleKey : styleKey + ((int)view + 1) * 0x1000000;

        private static MapView CurrentTileView() =>
            TileView(Settings.MapStyleChoice.Value, SceneRender.Works, _styleFailedGeneration == HoleContext.Generation);

        /// <summary>The style tiles are built in: the chosen one, or Plain when renders can't be made or a tile's failed on this hole.</summary>
        internal static MapView TileView(MapView chosen, bool renderWorks, bool failedThisHole) =>
            renderWorks && !failedThisHole ? chosen : MapView.Plain;

        /// <summary>Whether, while <paramref name="waitingTile"/> waits for its render, <paramref name="key"/> may be loaded from disk meanwhile.</summary>
        internal static bool MayLoadCachedWhileWaiting(TileKey key, TileKey waitingTile, bool knownMissing) =>
            !key.Equals(waitingTile) && !knownMissing;

        /// <summary>
        /// What follows a tile's failed style step: nothing when renders turned off (the grid goes plain by itself); the
        /// hole's tiles go plain for a broken render, cut-out or composition; a dropped pair (replaced, cleared, the game
        /// not loaded) redoes the tile, until it has been dropped <see cref="TileRenderTries"/> times at this water level.
        /// </summary>
        internal static StyleFailure AfterStyleFailure(bool dropped, bool renderWorks, int dropsSoFar)
        {
            if (!renderWorks)
                return StyleFailure.None;
            if (!dropped)
                return StyleFailure.PlainForHole;
            return dropsSoFar + 1 < TileRenderTries ? StyleFailure.Retry : StyleFailure.GiveUpTile;
        }

        /// <summary>Whether a style step's tile may be stored: composed, not replaced, for this hole and a grid of the same key.</summary>
        internal static bool MayStoreStyled(TileStyleJob job, int liveGeneration, int jobGridKey, int gridKey) =>
            job != null && job.Ready && !job.Cancelled && job.Output != null && job.Generation == liveGeneration &&
            MaySaveTile(jobGridKey, gridKey);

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
                CancelStyle();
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
            {
                CancelStyle();
                return true;
            }
            // Never keep or save a tile under a key made for another style (e.g. drawn without cover for a cover grid).
            if (!MaySaveTile(_jobStyle, _gridStyle))
            {
                CancelStyle();
                return false;
            }
            Color32[] pixels = Grid.Crop(job.Output);
            if (_style != null)
            {
                // Drawn style: the drawn tile waits for its render; nothing is stored or shown until it is composed.
                _style.SetDrawn(pixels);
                _styleSamples = job.Raster;
                return true;
            }
            KeepTile(pixels, job.Raster, replaces);
            return true;
        }

        /// <summary>
        /// Takes in the style step's tile once composed; false while it is still waiting (nothing more starts this
        /// frame) or when its render failed (the tiles then go plain for this hole, keyed afresh next frame).
        /// </summary>
        private static bool FinishStyle()
        {
            TileStyleJob style = _style;
            if (style.Failed)
            {
                CancelStyle();
                Drops.TryGetValue(_jobTile, out int drops);
                switch (AfterStyleFailure(style.Dropped, SceneRender.Works, drops))
                {
                    case StyleFailure.Retry:
                    case StyleFailure.GiveUpTile:
                        Drops[_jobTile] = drops + 1; // StartNext redoes it, or leaves it to the whole-hole map
                        return true;
                    case StyleFailure.PlainForHole:
                        // This hole's tiles go plain, said once (renders turned off for the session say so themselves).
                        if (_styleFailedGeneration != style.Generation)
                        {
                            _styleFailedGeneration = style.Generation;
                            Plugin.Log.LogInfo($"Detail tiles show the plain drawn style on {HoleContext.SceneName}: a tile's overhead view was not made ({style.Why}).");
                        }
                        return false;
                    default:
                        return false;
                }
            }
            if (!style.Ready)
                return false;
            MapRaster samples = _styleSamples;
            Tile replaces = _styleReplaces;
            _style = null;
            _styleSamples = null;
            _styleReplaces = null;
            if (!MapBuilder.StillValid(style.Generation) || Grid == null)
                return true;
            if (!MayStoreStyled(style, HoleContext.Generation, _jobStyle, _gridStyle))
                return false;
            KeepTile(style.Output, samples, replaces);
            return true;
        }

        /// <summary>Puts a finished tile's pixels on the GPU, saves them under the grid's key and stores the tile.</summary>
        private static void KeepTile(Color32[] pixels, MapRaster samples, Tile replaces)
        {
            var tex = new Texture2D(Grid.TilePx, Grid.TilePx, TextureFormat.RGBA32, true);
            MapCache.Prepare(tex);
            tex.SetPixels32(pixels);
            tex.Apply(true, false);
            MapCache.SaveInBackground(MapCache.TilePath(_active.HoleKey, _jobTile, _jobWater), pixels, Grid.TilePx, Grid.TilePx);
            NotOnDisk.Remove(_jobTile);
            Store(_jobTile, tex, _jobWater, samples, replaces);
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
            int style = GridKey(MapBuilder.StyleKey(MapBuilder.CurrentStyle()), CurrentTileView());
            Rect extent = MapBuilder.CurrentWorldRect;
            if (_gridGeneration != HoleContext.Generation || _gridExtent != extent || _gridStyle != style)
            {
                // A new hole, whole-hole map, drawn style or map style: every level's tiles are out of date.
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
                RenderKey = MapCache.Key(HoleContext.SceneName, Application.version, HoleContext.Cup, level, RenderKeyStyle),
            }, out bool made);
            if (made)
                Plugin.Log.LogInfo($"Detail tiles for {HoleContext.SceneName} at {level:0.###} m/px ({_active.Grid.Columns}x{_active.Grid.Rows} possible).");
            return true;
        }

        /// <summary>The water state a tile was drawn for: the main level (in steps) and which reading of the pools.</summary>
        internal static int WaterKey() => Mathf.RoundToInt(HoleContext.WaterHeight / WaterStep) * 1000 + (HoleContext.PoolsKey & 0x7fffffff) % 1000;

        /// <summary>The main level in a <see cref="WaterKey"/>, to the step.</summary>
        internal static float LevelOf(int waterKey) => Mathf.Floor(waterKey / 1000f) * WaterStep;

        private static void CancelJob()
        {
            _job?.Cancel();
            _job = null;
            _jobCover = null;
            _steps = null;
            _jobReplaces = null;
            CancelStyle();
        }

        /// <summary>Drops the style step; a render of it still in flight lands unwatched and is never used.</summary>
        private static void CancelStyle()
        {
            _style?.Cancel();
            _style = null;
            _styleSamples = null;
            _styleReplaces = null;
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

namespace Minimap
{
    /// <summary>
    /// One detail tile's way to the Drawn or Satellite style: its render pair read from disk, or rendered at the tile's
    /// rect and pixel size (then cut out on a worker and saved), then composed on a worker with its drawn pixels (Drawn)
    /// or the boundary shade (Satellite). The main thread calls <see cref="Step"/> once in a while; each call only checks
    /// what has finished. Until <see cref="Ready"/> the tile is neither stored nor shown. A render that lands after
    /// <see cref="Cancel"/>, or for another hole or water level, is never used. Never throws to the caller.
    /// </summary>
    internal sealed class TileStyleJob
    {
        internal readonly MapView View;
        internal readonly int Generation, WaterKey;
        internal readonly Rect World;
        internal readonly int Px;

        private readonly bool _night;
        private readonly BoundaryShape _boundary;
        private readonly string _renderPath;
        private readonly System.Func<Rect, int, int, int, int, RenderPair> _request;
        private readonly System.Action<string, Color32[], Color32[], int, int> _save;

        private RenderLoad _load;
        private RenderPair _pair;
        private CutoutJob _cut;
        private ComposeJob _compose;
        private Color32[] _drawn, _satellite, _cutout;

        /// <summary>The composed tile is in <see cref="Output"/>.</summary>
        internal bool Ready { get; private set; }
        /// <summary>No tile will come (its render failed or was dropped, or it could not be cut out or composed); see <see cref="Why"/>.</summary>
        internal bool Failed { get; private set; }
        internal bool Cancelled { get; private set; }
        /// <summary>With <see cref="Failed"/>: its render pair was dropped (replaced, cleared, stale or the game not loaded), not broken, so the tile may be redone.</summary>
        internal bool Dropped { get; private set; }
        internal string Why { get; private set; }
        /// <summary>The composed tile (Px x Px, bottom row first) once <see cref="Ready"/>.</summary>
        internal Color32[] Output { get; private set; }

        /// <summary>Only Drawn and Satellite tiles are composed with renders; Plain tiles are the drawn tiles alone.</summary>
        internal static bool Wanted(MapView view) => view != MapView.Plain;

        /// <summary>
        /// What a finished (done or failed) pair means for a tile: used; dropped (failed, which is how replaced, cleared
        /// and not-rendered pairs end, or for another hole or water level); or broken (done but not whole, or the wrong size).
        /// </summary>
        internal static TilePairOutcome PairOutcome(RenderPair pair, int generation, int waterKey, int px)
        {
            if (pair == null || pair.Failed || !pair.Done || pair.Generation != generation || pair.WaterKey != waterKey)
                return TilePairOutcome.Dropped;
            if (pair.Width != px || pair.Height != px || !MapBuilder.RenderIsCurrent(pair, generation, waterKey))
                return TilePairOutcome.Broken;
            return TilePairOutcome.Use;
        }

        /// <summary>Drawn tiles lay the cut-out over the drawn tile; Satellite tiles are the render alone.</summary>
        internal bool NeedsDrawn => View == MapView.Drawn;

        /// <summary>
        /// Starts looking for the tile's saved render pair at <paramref name="renderPath"/>; if there is none it is
        /// rendered with <paramref name="request"/> (default <see cref="SceneRender.Request"/>) and saved with
        /// <paramref name="save"/> (default <see cref="RenderCache.SaveTo"/>).
        /// </summary>
        internal TileStyleJob(MapView view, int generation, int waterKey, Rect world, int px, bool night, BoundaryShape boundary,
                              string renderPath, System.Func<Rect, int, int, int, int, RenderPair> request = null,
                              System.Action<string, Color32[], Color32[], int, int> save = null)
        {
            View = view;
            Generation = generation;
            WaterKey = waterKey;
            World = world;
            Px = px;
            _night = night;
            _boundary = boundary;
            _renderPath = renderPath;
            _request = request ?? SceneRender.Request;
            _save = save ?? RenderCache.SaveTo;
            _load = RenderLoad.Start(renderPath, px, px);
        }

        /// <summary>Hands over the drawn tile (Px x Px), which the composition then reads.</summary>
        internal void SetDrawn(Color32[] pixels) => _drawn = pixels;

        /// <summary>Drops the tile (it was replaced): nothing that lands later is used, cut out, saved or composed.</summary>
        internal void Cancel()
        {
            Cancelled = true;
            _compose?.Cancel();
            _compose = null;
            _load = null;
            _pair?.Fail(); // abandoned: a pair still queued is skipped, one in flight lands without being copied
            _pair = null;
            _cut = null;
            _drawn = null;
            _satellite = null;
            _cutout = null;
            Output = null;
            Ready = false;
        }

        /// <summary>Moves on as far as what has finished allows; never waits.</summary>
        internal void Step()
        {
            if (Cancelled || Ready || Failed)
                return;
            try
            {
                if (_load != null)
                {
                    if (!_load.Done)
                        return;
                    RenderLoad load = _load;
                    _load = null;
                    if (!load.Missing)
                    {
                        _satellite = load.Satellite;
                        _cutout = load.Cutout;
                    }
                    else
                        _pair = _request(World, Px, Px, Generation, WaterKey);
                }
                if (_pair != null)
                {
                    RenderPair pair = _pair;
                    if (!pair.Done && !pair.Failed)
                        return;
                    _pair = null;
                    switch (PairOutcome(pair, Generation, WaterKey, Px))
                    {
                        case TilePairOutcome.Dropped:
                            Dropped = true;
                            Fail("its render was dropped");
                            return;
                        case TilePairOutcome.Broken:
                            Fail("its render came back incomplete");
                            return;
                    }
                    _cut = CutoutJob.Start(pair.With, pair.Without);
                }
                if (_cut != null)
                {
                    if (!_cut.Done)
                        return;
                    CutoutJob cut = _cut;
                    _cut = null;
                    if (cut.Error != null)
                    {
                        Fail($"its trees and structures could not be cut out: {cut.Error.Message}");
                        return;
                    }
                    _satellite = cut.Satellite;
                    _cutout = cut.Cutout;
                    // Never changed after this, so the saving worker reads them safely.
                    _save(_renderPath, _satellite, _cutout, Px, Px);
                }
                if (_satellite == null || _cutout == null || (NeedsDrawn && _drawn == null))
                    return;
                if (_compose == null)
                {
                    _compose = ComposeJob.Start(View, Px, Px, _drawn, _cutout, _night, _satellite, null,
                                                View == MapView.Satellite ? _boundary : null, buildMips: false);
                    return;
                }
                if (!_compose.Done)
                    return;
                ComposeJob job = _compose;
                _compose = null;
                if (job.Error != null || job.Output == null)
                {
                    Fail($"it could not be composed: {job.Error?.Message ?? "no picture"}");
                    return;
                }
                Output = job.Output;
                _drawn = null;
                _satellite = null;
                _cutout = null;
                Ready = true;
            }
            catch (System.Exception e)
            {
                Fail($"{e.GetType().Name}: {e.Message}");
            }
        }

        private void Fail(string why)
        {
            Failed = true;
            Why = why;
            _drawn = null;
            _satellite = null;
            _cutout = null;
        }
    }

    /// <summary>What a finished render pair means for its tile (see <see cref="TileStyleJob.PairOutcome"/>).</summary>
    internal enum TilePairOutcome { Use, Dropped, Broken }

    /// <summary>What follows a tile's failed style step (see <see cref="DetailTiles.AfterStyleFailure"/>).</summary>
    internal enum StyleFailure { None, Retry, GiveUpTile, PlainForHole }
}
