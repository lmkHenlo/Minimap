using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BepInEx;
using UnityEngine;
using StyleStep = Minimap.ComposeAction;

namespace Minimap
{
    /// <summary>
    /// Makes the current hole's map: from the cache when it has been built before, otherwise baked a little
    /// per frame (<see cref="Settings.MapBudgetMs"/>) and then cached.
    /// </summary>
    internal static class MapBuilder
    {
        /// <summary>Bumped whenever the map looks different for the same samples, so old saved maps are not reused.</summary>
        private const int StyleVersion = 6; // 2: smooth edges; 3: metre-scale blends, no outlines, edge shadow, new palette; 4: pools; 5: trees and structures; 6: soft canopy, ground-coloured structures, close-up trunks

        /// <summary>The shown map: a GPU-only RenderTexture filled in pieces, or a Texture2D where that is unavailable.</summary>
        internal static Texture Current { get; private set; }
        /// <summary>World x/z rectangle covered by <see cref="Current"/>.</summary>
        internal static Rect CurrentWorldRect { get; private set; }
        internal static bool Building => _job != null || _load != null;
        internal static string SizeText => $"{_drawnWidth}x{_drawnHeight}";
        /// <summary>Anything still to do for this hole's map, on any thread: reading, building, drawing its styles, showing or saving it.</summary>
        internal static bool Working => _wanted || Building || _compose != null || _renderLoad != null || _renderPair != null || Uploader.Busy || RenderCache.Pending > 0 || LavaFollow.Working;

        private static BakeJob _job;
        private static IEnumerator<bool> _steps;
        private static readonly Stopwatch Budget = new Stopwatch();
        private static readonly Stopwatch Total = new Stopwatch();
        private static string _key;
        /// <summary>
        /// What a map job is for: a new map with no cover (shown and saved); a new map's ground with a cover job to
        /// follow (shown only); that cover job (shown and saved); or a recolour for a new water level (shown only).
        /// </summary>
        private enum JobKind { Map, Ground, Cover, Recolour }

        /// <summary>What the running job is for, and so what its finish does.</summary>
        private static JobKind _jobKind;
        /// <summary>The running cover job's trees-and-structures pass, to tell its errors from the picture's.</summary>
        private static CoverSampler _jobCover;
        /// <summary>Times a new map from the start of its ground job to its saving (after the cover job, if any).</summary>
        private static readonly Stopwatch Build = new Stopwatch();
        /// <summary>
        /// The ground picture of the running build is shown before its cover is added; false when a map is already on
        /// screen (a rebuild for the water), which then stays until the picture with cover replaces it.
        /// </summary>
        private static bool _showGround;
        private static bool _wanted;
        private static MapRaster _lastRaster;
        private static int _lastRasterGeneration = -1;
        private static bool _recolourWanted;
        /// <summary>The last shown picture's arrays, free to fill again when the water next changes.</summary>
        private static BakeBuffers _spare;
        private static PendingMap _pending;
        /// <summary>The water or lava level moved on this hole, so its samples are worth saving.</summary>
        private static bool _waterMoved;
        /// <summary>This hole's samples are on disk (saved, or loaded from there).</summary>
        private static bool _samplesSaved;
        /// <summary>How following the water went on this hole, logged when the hole changes.</summary>
        private static readonly RecolourStats Recolours = new RecolourStats();
        private static string _statsScene;
        /// <summary>A saved map being read on a worker.</summary>
        private static MapLoad _load;
        /// <summary>Set if this runtime can't decode saved maps on a worker; they are then read the old way.</summary>
        private static bool _loadOnMainThread;
        /// <summary>Puts maps on the GPU a few MB per frame.</summary>
        private static readonly PieceUploader<Color32> Uploader = MapUploader.ForPictures();
        private static Rect _uploadRect;
        /// <summary>The shown map's pixels on the CPU (for the dump, and to refill a lost GPU texture).</summary>
        private static BigArray<Color32> _shownPixels;
        private static BigArray<Color32>[] _shownMips;
        private static int _shownWidth, _shownHeight;

        // ---- Map styles (see StepStyles) ----

        /// <summary>The drawn picture (what Plain shows and Drawn is built on), kept apart from what is shown.</summary>
        private static BigArray<Color32> _drawnPixels;
        private static BigArray<Color32>[] _drawnMips;
        private static int _drawnWidth, _drawnHeight;
        private static int _drawnGeneration = -1;
        /// <summary>Bumped for every new drawn picture (also one recoloured in place), so a composition of an older one is never shown.</summary>
        private static int _drawnVersion;
        private static Rect _drawnRect;
        private static float _drawnMpp;
        private static bool _drawnNight, _drawnBoundary;

        /// <summary>What the shown map is: the drawn picture, a style composed from it and the renders, or a picture without lava whose lava is drawn live (<see cref="LavaFollow"/>).</summary>
        private enum ShownPicture { Nothing, Drawn, Composed, Following }
        private static ShownPicture _shownKind;
        private static MapView _shownView;
        private static int _shownDrawnVersion, _shownRenderVersion;

        /// <summary>This hole's overhead render at hand (see <see cref="RenderCache"/>; never changed once made).</summary>
        private static BigArray<Color32> _render;
        private static int _rendersGeneration = -1;
        private static int _rendersWater;
        /// <summary>Bumped whenever the renders at hand change.</summary>
        private static int _renderVersion;

        /// <summary>Getting the render for one water level: read from disk, else rendered.</summary>
        private static RenderLoad _renderLoad;
        private static RenderPair _renderPair;
        private static int _fetchGeneration = -1, _fetchWater;
        /// <summary>The level the render being read from disk shows.</summary>
        private static int _loadWater;
        /// <summary>The level whose render failed on this hole: not tried again until the level moves.</summary>
        private static int _failedGeneration = -1, _failedWater;
        /// <summary>How often the current fetch's render pair was dropped (it is redone once, see <see cref="RetryRender"/>).</summary>
        private static int _renderDrops;
        /// <summary>The hole that has had renders at hand (loaded or made): later levels' renders are not saved.</summary>
        private static int _firstRendersGeneration = -1;
        /// <summary>Tries at a dropped whole-hole render pair for one level: the first and one redo.</summary>
        private const int RenderTries = 2;
        private static readonly Stopwatch RenderTime = new Stopwatch();
        private static bool _renderTimeLogged;

        private static ComposeJob _compose;
        private static int _composeDrawnVersion, _composeRenderVersion;
        /// <summary>The last composition's arrays, filled again by the next (never while they are on their way to the GPU).</summary>
        private static BigArray<Color32> _composedPixels;
        private static BigArray<Color32>[] _composedMips;
        /// <summary>The boundary shade for the satellite picture, worked out once per hole.</summary>
        private static BigArray<byte> _edgeShade;
        private static int _edgeShadeGeneration = -1;
        private static bool _composeBroken, _fallbackLogged, _styleChanged;

        // ---- Rising and falling lava (see LavaFollow) ----

        /// <summary>The level counts as at rest once it has kept still this long.</summary>
        internal const float RestSeconds = 1f;
        /// <summary>How long a style may take to get ready before the drawn map shows in its place.</summary>
        internal const float StyleWaitSeconds = 15f;
        /// <summary>How long after a hole's start detail tiles wait for its lava to be drawn live.</summary>
        private const float FollowWaitSeconds = 60f;
        private static float _waterMovedAt = float.NegativeInfinity;
        /// <summary>When the hole's map was first asked for: styles still not ready long after are given up waiting for.</summary>
        private static float _frameSince;

        /// <summary>The level has moved within the last <see cref="RestSeconds"/>.</summary>
        internal static bool WaterMoving => AtRestIn(Time.unscaledTime, _waterMovedAt) > 0f;

        /// <summary>Seconds until a level that last moved at <paramref name="movedAt"/> counts as at rest (0 or less: it does).</summary>
        internal static float AtRestIn(float now, float movedAt) => movedAt + RestSeconds - now;

        /// <summary>The lava to draw over the shown map, or null when that has its own.</summary>
        internal static LavaOverlay Lava => LavaFollow.Shown;

        /// <summary>The shown map's lava is drawn live, over the detail tiles too (which are then made without it).</summary>
        internal static bool FollowsLava => Lava != null;

        /// <summary>Its lava will be drawn live in a moment: detail tiles made before that would have to be made again.</summary>
        internal static bool AboutToFollowLava
        {
            get
            {
                MapView view = MadeView;
                return !FollowsLava && Time.unscaledTime - _frameSince < FollowWaitSeconds && LavaFollow.Expected(view) && (view == MapView.Satellite || GroundReady(HoleContext.Generation));
            }
        }

        internal static void Init()
        {
            HoleContext.Changed += OnHoleChanged;
            HoleContext.WaterChanged += OnWaterChanged;
            Settings.MapStyleChanged += OnMapStyleChanged;
        }

        internal static void Shutdown()
        {
            HoleContext.Changed -= OnHoleChanged;
            HoleContext.WaterChanged -= OnWaterChanged;
            Settings.MapStyleChanged -= OnMapStyleChanged;
            LogRecolours();
            CancelJob();
            ResetStyles();
            Uploader.Cancel();
            ReplaceCurrent(null, default);
            Uploader.ReleaseStaging();
        }

        private static void OnHoleChanged()
        {
            LogRecolours();
            CancelJob();
            Uploader.Cancel();
            ReplaceCurrent(null, default); // staging textures are kept: the next hole's map needs them at once
            SceneRender.Clear(); // the last hole's renders, waiting or in flight, are never shown on this one
            ResetStyles();
            _lastRaster = null;
            _lastRasterGeneration = -1;
            _recolourWanted = false;
            _spare = null;
            _load = null;
            _waterMoved = false;
            _samplesSaved = false;
            _wanted = HoleContext.Hole != null;
        }

        private static void OnMapStyleChanged() => _styleChanged = true;

        private static void OnWaterChanged()
        {
            _recolourWanted = true;
            _waterMovedAt = Time.unscaledTime;
            _waterMoved = true; // this hole's level moves: keep its samples with its saved map
        }

        /// <summary>
        /// What a change of water or lava level leads to: recolour the samples at hand; rebuild a saved map that has
        /// none (keeping it on screen meanwhile); or wait while a job or a worker is busy, without losing the change.
        /// </summary>
        internal static WaterResponse WaterAction(bool wanted, bool jobRunning, bool rasterBusy, bool haveRaster, bool haveMap)
        {
            if (!wanted)
                return WaterResponse.None;
            if (jobRunning)
                return WaterResponse.Wait;
            if (haveRaster)
                return rasterBusy ? WaterResponse.Wait : WaterResponse.Recolour;
            return haveMap ? WaterResponse.Rebuild : WaterResponse.Wait;
        }

        /// <summary>
        /// Whether a change of level is acted on now. Lava drawn live needs nothing but the hole's samples (so a saved map
        /// without them is still rebuilt); the overhead styles wait until the level is at rest.
        /// </summary>
        internal static bool RecolourNow(bool wanted, bool haveRaster, bool followed, bool overheadStyle, bool moving) =>
            wanted && (!haveRaster || (!followed && !(overheadStyle && moving)));

        /// <summary>
        /// Recolours the samples we already have; no resampling, and no caching (the key has no water level). Like a
        /// rebuild, it keeps the shown map's style, so a settings change made mid-hole applies from the next hole.
        /// </summary>
        private static void Recolour()
        {
            _recolourWanted = false;
            int generation = HoleContext.Generation;
            MapStyle style = RecolourStyle(_pending.Generation == generation, _pending.Style, CurrentStyle(), CoverLayers.Works);
            StartJob(new BakeJob(generation, _lastRaster, null, style, HoleContext.Polygons, () => StillValid(generation),
                                 buildMips: true, buffers: _spare), null, JobKind.Recolour);
            _spare = null; // the new job owns them now
        }

        internal static void Tick()
        {
            TickMap();
            try
            {
                StepStyles();
            }
            catch (System.Exception e) when (!_composeBroken)
            {
                // The styles turn off on their own (said once) and the drawn map shows; a second failure stops the step.
                _composeBroken = true;
                Plugin.Log.LogWarning($"The map styles stopped after an error ({e.GetType().Name}: {e.Message}), so the map shows the plain drawn style.\n{e.StackTrace}");
            }
        }

        /// <summary>Loads, builds and recolours the drawn map, and puts pictures on the GPU.</summary>
        private static void TickMap()
        {
            if (Settings.ClearMapCache.Value)
            {
                MapCache.Clear();
                HoleCaching.Forget();
                Settings.ClearMapCache.Value = false;
            }

            // A map on its way to the GPU comes first; nothing may touch its pixels until it is there.
            if (Uploader.Busy)
            {
                StepUpload();
                return;
            }
            if (Current is RenderTexture lost && !lost.IsCreated() && _shownPixels != null)
            {
                Plugin.Log.LogInfo("The map's GPU copy was lost (graphics reset?); uploading it again.");
                Show(_shownPixels, _shownMips, _shownWidth, _shownHeight, CurrentWorldRect, null, _shownKind, _shownView);
                return;
            }

            if (_wanted && ReadyToStart())
            {
                _wanted = false;
                LoadOrBake();
            }

            if (_load != null)
            {
                FinishLoad();
                return;
            }
            if (_job == null)
            {
                bool haveRaster = _lastRaster != null && _lastRasterGeneration == HoleContext.Generation;
                bool haveMap = Current != null && _pending.Generation == HoleContext.Generation && _pending.Key != null;
                // A composition reads the drawn picture a recolour would write into: the change waits for it.
                // Where the lava is drawn live nothing is recoloured, and a style's drawn picture only once it is at rest.
                bool recolour = RecolourNow(_recolourWanted, haveRaster, LavaFollow.Expected(MadeView), MadeView != MapView.Plain, WaterMoving);
                if (haveRaster && !_lastRaster.Busy)
                    SaveSamplesIfWanted(_lastRaster); // a followed hole is never recoloured, which is when they are saved otherwise
                switch (WaterAction(recolour, _compose != null, haveRaster && _lastRaster.Busy, haveRaster, haveMap))
                {
                    case WaterResponse.Recolour:
                        Recolour();
                        break;
                    case WaterResponse.Rebuild:
                        _recolourWanted = false;
                        Plugin.Log.LogInfo($"The water level moved on {HoleContext.SceneName}: rebuilding its saved map to follow it.");
                        Bake(WithWater(_pending.Style, CurrentStyle()));
                        break;
                }
                return;
            }
            if (_job.Generation != HoleContext.Generation || HoleContext.Hole == null || TerrainManager.TerrainSize == Vector2.zero)
            {
                CancelJob();
                return;
            }
            Budget.Restart();
            if (_steps.MoveNext())
                return;
            Finish();
        }

        private static bool ReadyToStart()
        {
            if (HoleContext.Hole == null || !HoleContext.BoundsReady)
                return false;
            if (TerrainManager.TerrainSize == Vector2.zero)
                return false;
            bool drivingRange = SingletonBehaviour<DrivingRangeManager>.HasInstance;
            return drivingRange || CourseManager.MatchState >= MatchState.HoleOverview;
        }

        internal static MapStyle CurrentStyle() => new MapStyle
        {
            WaterHeight = HoleContext.WaterHeight,
            WaterType = HoleContext.WaterType,
            Pools = HoleContext.Pools,
            Hillshade = Settings.Hillshade.Value,
            Boundary = Settings.ShowBoundary.Value,
            Night = HoleContext.IsNight,
            Foliage = Settings.ShowTreeShapes.Value && CoverLayers.Works,
            Structures = Settings.ShowStructureShapes.Value && CoverLayers.Works,
        };

        /// <summary><paramref name="style"/> with the water, lava and pools of <paramref name="now"/> (a rebuild keeps the rest of its saved map's style).</summary>
        internal static MapStyle WithWater(MapStyle style, MapStyle now)
        {
            style.WaterHeight = now.WaterHeight;
            style.WaterType = now.WaterType;
            style.Pools = now.Pools;
            return style;
        }

        /// <summary>
        /// What a recolour draws: the shown map's style with the water of <paramref name="now"/> (as a rebuild does), or
        /// <paramref name="now"/> when no map is pending for this hole; never trees or structures once they don't work.
        /// </summary>
        internal static MapStyle RecolourStyle(bool pendingForThisHole, MapStyle pendingStyle, MapStyle now, bool coverWorks)
        {
            MapStyle style = pendingForThisHole ? WithWater(pendingStyle, now) : now;
            if (!coverWorks)
            {
                style.Foliage = false;
                style.Structures = false;
            }
            return style;
        }

        /// <summary>Whether a new map's ground picture needs mipmaps: only when it is shown (it is never saved with cover to follow).</summary>
        internal static bool GroundNeedsMips(bool coverWanted, bool showGround) => !coverWanted || showGround;

        /// <summary>
        /// What a new bake draws for <paramref name="wanted"/> (no trees or structures when they no longer work), and
        /// whether its picture may be saved under the key made for <paramref name="keyStyle"/>: only if it shows that style.
        /// </summary>
        internal static MapStyle BakeStyle(MapStyle keyStyle, MapStyle wanted, bool coverWorks, out bool maySave)
        {
            if (!coverWorks)
            {
                wanted.Foliage = false;
                wanted.Structures = false;
            }
            maySave = StyleKey(wanted) == StyleKey(keyStyle);
            return wanted;
        }

        internal static int StyleKey(MapStyle s) =>
            StyleVersion * 32 + (s.Hillshade ? 1 : 0) + (s.Boundary ? 2 : 0) + (s.Night ? 4 : 0) + (s.Foliage ? 8 : 0) + (s.Structures ? 16 : 0);

        private static void LoadOrBake()
        {
            Rect bounds = HoleContext.BoundsWorld;
            float detail = MapDetail.ForScreen(Settings.MapDetailOverride.Value, Screen.height), mpp = detail;
            mpp = MapDetail.FitSide(Mathf.Max(bounds.width, bounds.height), mpp);
            int w = Mathf.Max(1, Mathf.CeilToInt(bounds.width / mpp));
            int h = Mathf.Max(1, Mathf.CeilToInt(bounds.height / mpp));
            MapStyle style = CurrentStyle();
            _pending = new PendingMap
            {
                Width = w,
                Height = h,
                MetresPerPixel = mpp,
                Detail = detail,
                Origin = bounds.min,
                Rect = new Rect(bounds.xMin, bounds.yMin, w * mpp, h * mpp),
                Style = style,
                BakedWater = style.WaterHeight,
                BakedPoolsKey = HoleContext.PoolsKey,
                Key = MapCache.Key(HoleContext.SceneName, Application.version, HoleContext.Cup, mpp, StyleKey(style)),
                Generation = HoleContext.Generation,
            };
            // The map's place and size are known from here on, so the overhead styles don't wait for the drawn picture.
            _drawnWidth = w;
            _drawnHeight = h;
            _drawnRect = _pending.Rect;
            _drawnMpp = mpp;
            _drawnNight = style.Night;
            _drawnBoundary = style.Boundary;
            _frameSince = Time.unscaledTime;
            string path = MapCache.MapPath(_pending.Key);
            if (!File.Exists(path))
            {
                Bake(style);
                return;
            }
            if (!_loadOnMainThread)
            {
                _load = MapLoad.Start(path, w, h, mpp, bounds.min); // finished in Tick
                return;
            }
            LoadOnMainThread();
        }

        /// <summary>Main thread, each frame while a saved map is being read: when it is, shows it (or builds one).</summary>
        private static void FinishLoad()
        {
            MapLoad load = _load;
            if (!load.Done)
                return;
            _load = null;
            if (_pending.Generation != HoleContext.Generation)
                return;
            if (load.Pixels != null)
            {
                ShowDrawn(load.Pixels, load.Mips, load.Width, load.Height, _pending.Rect, null);
                if (load.Raster != null)
                {
                    // Saved with its samples: recolour at once if the level differs from the picture's.
                    _lastRaster = load.Raster;
                    _lastRasterGeneration = _pending.Generation;
                    _samplesSaved = true;
                    _pending.BakedWater = load.SavedWater.Value;
                    _pending.BakedPoolsKey = load.SavedPoolsKey;
                    if (Mathf.Abs(load.SavedWater.Value - HoleContext.WaterHeight) > 0.01f || load.SavedPoolsKey != HoleContext.PoolsKey)
                        _recolourWanted = true;
                }
                else if (LavaSurface.Current.Count > 0)
                    _recolourWanted = true; // saved before its lava was known to move: built again, with its samples
                Plugin.Log.LogInfo($"map from cache ({HoleContext.SceneName}, {load.Width}x{load.Height}{(load.Raster != null ? ", with samples" : "")})");
                return;
            }
            if (load.Missing)
            {
                Bake(_pending.Style);
                return;
            }
            if (load.RuntimeFailure)
            {
                // This runtime can't decode on a worker: read saved maps the old way from now on.
                _loadOnMainThread = true;
                Plugin.Log.LogInfo($"Saved maps will be read on the main thread ({load.Error}).");
            }
            else if (load.Error != null && !load.Error.StartsWith("saved at"))
            {
                // Just this file (e.g. damaged): Unity tries it once; if it can't read it either, it is rebuilt and saved over.
                Plugin.Log.LogInfo($"The saved map for {HoleContext.SceneName} could not be read on a worker ({load.Error}); trying it the slow way.");
            }
            LoadOnMainThread();
        }

        private static void LoadOnMainThread()
        {
            int w = _pending.Width, h = _pending.Height;
            if (MapCache.TryLoad(_pending.Key, out Texture2D cached) && cached.width == w && cached.height == h)
            {
                _shownPixels = null; // read straight into a texture: no CPU copy to refill from (nor to compose styles from)
                _shownKind = ShownPicture.Drawn;
                ReplaceCurrent(cached, _pending.Rect);
                _drawnPixels = null;
                Plugin.Log.LogInfo($"map from cache ({HoleContext.SceneName}, {w}x{h}, read on the main thread)");
                return;
            }
            if (cached != null)
                Object.Destroy(cached);
            Bake(_pending.Style);
        }

        /// <summary>
        /// Samples the hole afresh and builds its map with <paramref name="style"/> (which the saved picture will show).
        /// With trees or structures wanted, the ground map is shown first and saved only once a second job has added them.
        /// </summary>
        private static void Bake(MapStyle style)
        {
            CoverLayers.ReportMissingLayers(Settings.ShowTreeShapes.Value || Settings.ShowStructureShapes.Value);
            style = BakeStyle(_pending.Style, style, CoverLayers.Works, out bool maySave);
            if (!maySave)
                _pending.Key = null; // shown, never saved: the key is for a map that looks different
            _pending.Style = style;
            _pending.BakedWater = style.WaterHeight;
            _pending.BakedPoolsKey = HoleContext.PoolsKey;
            PendingMap p = _pending;
            var raster = new MapRaster(p.Width, p.Height, p.MetresPerPixel, p.Origin);
            int generation = p.Generation;
            _lastRaster = raster;
            _lastRasterGeneration = generation;
            bool coverWanted = p.Style.Foliage || p.Style.Structures;
            _showGround = Current == null;
            var job = new BakeJob(generation, raster, (x, y) =>
            {
                Vector2 c = raster.PixelCentreWorld(x, y);
                return TerrainSampler.Sample(c.x, c.y);
            }, p.Style, HoleContext.Polygons, () => StillValid(generation), buildMips: GroundNeedsMips(coverWanted, _showGround),
            ground: LiveTerrain.For(generation));
            Build.Restart();
            StartJob(job, p.Key, coverWanted ? JobKind.Ground : JobKind.Map);
            VisitReport.FirstVisit();
            Plugin.Log.LogInfo($"Building the map for {HoleContext.SceneName} ({p.Width}x{p.Height} at {p.MetresPerPixel:0.##} m/px)...");
        }

        /// <summary>The map being looked up or built for the current hole.</summary>
        private struct PendingMap
        {
            internal int Width, Height, Generation;
            internal float MetresPerPixel;
            /// <summary>The detail asked for; a huge hole gets less.</summary>
            internal float Detail;
            internal Vector2 Origin;
            internal Rect Rect;
            internal MapStyle Style;
            internal string Key;
            /// <summary>The water level and pools the saved picture shows.</summary>
            internal float BakedWater;
            internal int BakedPoolsKey;
        }

        /// <summary>The hole the bake is for is still the live hole and its terrain is still loaded.</summary>
        internal static bool StillValid(int generation) =>
            generation == HoleContext.Generation && HoleContext.Hole != null && TerrainManager.TerrainSize != Vector2.zero;

        /// <summary>What a finished ground job leads to (see <see cref="AfterGround"/>).</summary>
        internal static AfterGround NextAfterGround(bool completed, bool stillValid, bool coverWanted)
        {
            if (!completed || !stillValid)
                return AfterGround.Nothing;
            return coverWanted ? AfterGround.ShowThenCover : AfterGround.ShowAndSave;
        }

        /// <summary>Whether a cover job's error came from its trees-and-structures pass (not from composing the picture).</summary>
        internal static bool CoverPassFailed(System.Exception jobError, ICoverPass cover) =>
            jobError != null && cover != null && ReferenceEquals(jobError, cover.Error);

        private static void StartJob(BakeJob job, string cacheKey, JobKind kind)
        {
            CancelJob(); // never drop a running job without cancelling it (its cover pass holds native arrays)
            _job = job;
            _jobCover = null;
            _key = cacheKey;
            _jobKind = kind;
            _steps = job.Steps(Budget, HoleCaching.BudgetMs).GetEnumerator();
            Total.Restart();
        }

        private static void Finish()
        {
            BakeJob job = _job;
            JobKind kind = _jobKind;
            CoverSampler cover = _jobCover;
            _job = null;
            _jobCover = null;
            _steps = null;
            if (job.Error != null)
            {
                // Only the trees-and-structures pass failing turns them off; any other error is a failed map.
                if (kind == JobKind.Cover && CoverPassFailed(job.Error, cover))
                {
                    CoverFailed(job.Error);
                    return;
                }
                Plugin.Log.LogWarning($"The map could not be drawn: {job.Error}");
                // Its samples may be half filled: never recolour them into a map later.
                if (ReferenceEquals(job.Raster, _lastRaster))
                {
                    _lastRaster = null;
                    _lastRasterGeneration = -1;
                }
            }
            MapRaster r = job.Raster;
            var rect = new Rect(r.OriginWorld.x, r.OriginWorld.y, r.Width * r.MetresPerPixel, r.Rows * r.MetresPerPixel);
            if (kind == JobKind.Map || kind == JobKind.Ground)
            {
                // Never show or cache a map for a hole that is no longer the live one.
                AfterGround next = NextAfterGround(job.Completed, StillValid(job.Generation), kind == JobKind.Ground);
                if (next == AfterGround.Nothing)
                    return;
                if (next == AfterGround.ShowThenCover)
                {
                    // A map already on screen stays until the one with cover is done, so its trees don't vanish meanwhile.
                    // Otherwise the ground picture is still going to the GPU, so the cover job draws into arrays of its
                    // own. Not a recolour, and its samples are saved only with the finished map.
                    if (_showGround)
                        ShowDrawn(job.Output, job.Mips, r.Width, r.Rows, rect, null);
                    StartCover(job.Generation, r);
                    return;
                }
                ShowDrawn(job.Output, job.Mips, r.Width, r.Rows, rect, null);
                SaveMap(job.Output, r);
                SaveSamplesIfWanted(r);
                return;
            }

            if (!job.Completed || !StillValid(job.Generation))
                return;
            if (kind == JobKind.Cover)
            {
                ShowDrawn(job.Output, job.Mips, r.Width, r.Rows, rect, null);
                Plugin.Log.LogInfo($"Added trees and structures in {Total.Elapsed.TotalSeconds:0.0} s ({HoleContext.SceneName}).");
                SaveMap(job.Output, r);
                SaveSamplesIfWanted(r);
                return;
            }

            // A recolour for a new water level.
            float colourMs = (float)Total.Elapsed.TotalMilliseconds;
            var upload = Stopwatch.StartNew();
            ShowDrawn(job.Output, job.Mips, r.Width, r.Rows, rect, job.InPlace ? job.ChangedBlocks : null);
            _statsScene = HoleContext.SceneName;
            Recolours.Add((float)upload.Elapsed.TotalMilliseconds, colourMs, job.InPlace);
            _spare = new BakeBuffers(job.Output, job.Mips);
            SaveSamplesIfWanted(r);
        }

        /// <summary>Starts the second job for a shown ground map: trees and structures, then the whole picture again.</summary>
        private static void StartCover(int generation, MapRaster raster)
        {
            var cover = new CoverSampler(raster, CoverLayers.Current);
            // No buffers: the ground picture's arrays are still being uploaded.
            StartJob(new BakeJob(generation, raster, null, _pending.Style, HoleContext.Polygons, () => StillValid(generation),
                                 buildMips: true, cover: cover, fullCompose: true), _key, JobKind.Cover);
            _jobCover = cover;
        }

        /// <summary>
        /// The cover job failed: trees and structures are off for the session (said once), and the ground map stays
        /// shown but is never saved, since its key is for a map with them. Its ground samples are sound and the
        /// half-made cover is not drawn once the feature is off, so it can still follow the water.
        /// </summary>
        private static void CoverFailed(System.Exception error)
        {
            CoverLayers.Disable($"Trees and structures could not be added to the map: {error}");
            _pending.Key = null;
            // A rebuild kept the old map on screen: redraw it from the new ground samples (at the current water level).
            if (!_showGround)
                _recolourWanted = true;
        }

        /// <summary>Writes a new map's picture to disk; the saving worker reads it, so it is not handed on for reuse.</summary>
        private static void SaveMap(BigArray<Color32> pixels, MapRaster r)
        {
            _spare = null;
            if (_key == null)
                return; // shown only: its style no longer matches the key it would be saved under
            MapCache.SaveInBackground(MapCache.MapPath(_key), pixels, r.Width, r.Rows);
            _samplesSaved = false; // a new picture: its samples (if wanted) go with it
            Plugin.Log.LogInfo($"Map built in {Build.Elapsed.TotalSeconds:0.0} s ({HoleContext.SceneName}).");
        }

        private static void LogRecolours()
        {
            Hitches.Log(Recolours.Summary(_statsScene));
            Recolours.Reset();
        }

        /// <summary>The hole's level moves (or is known to be able to), so its saved map is of little use without its samples.</summary>
        private static bool NeedsSamples => _waterMoved || LavaSurface.Current.Count > 0;

        /// <summary>
        /// The files kept of this hole once all of them are on disk, or null while any is still to come (or can't).
        /// The overhead render counts only where one could be made.
        /// </summary>
        internal static HoleFiles SavedFiles()
        {
            int generation = HoleContext.Generation;
            if (_pending.Generation != generation || _pending.Key == null || _wanted || Building)
                return null;
            string map = MapCache.MapPath(_pending.Key), samples = NeedsSamples ? SampleFile.PathFor(map) : null, render = null;
            if (!File.Exists(map) || (samples != null && !File.Exists(samples)))
                return null;
            if (SceneRender.Works && _failedGeneration != generation)
            {
                if (!HaveRenders(generation) || RenderCache.Pending > 0)
                    return null;
                render = RenderCache.PathFor(RenderKey(_rendersWater));
                if (!File.Exists(render))
                    return null;
            }
            // On a lava hole also what the overhead styles draw the moving lava with, where that is made.
            if (render != null && LavaFollow.SceneryToCome && (MadeView != MapView.Plain || HoleCaching.Going))
                return null;
            (string dry, string lava) = render == null ? (null, null) : LavaFollow.SavedScenery;
            if (dry != null && (!File.Exists(dry) || !File.Exists(lava)))
                dry = lava = null; // it could not be written: it is made again on the next visit
            return new HoleFiles(Path.GetFileName(map), Path.GetFileName(samples), Path.GetFileName(render), Path.GetFileName(dry), Path.GetFileName(lava));
        }

        /// <summary>
        /// What besides the hole decides its saved files: the game's version, how the map is drawn, and its detail. As the
        /// settings are now, or (<see cref="PendingLook"/>) as this hole's map was made.
        /// </summary>
        internal static string Look() => LookOf(CurrentStyle(), MapDetail.ForScreen(Settings.MapDetailOverride.Value, Screen.height));

        internal static string PendingLook() => LookOf(_pending.Style, _pending.Detail);

        private static string LookOf(MapStyle style, float detail)
        {
            style.Night = false; // the hole's own, not a setting
            return $"{Application.version}|{StyleKey(style)}|{detail.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}|{RenderCache.RenderVersion}";
        }

        /// <summary>
        /// On a hole whose water or lava moves, saves its samples next to its saved map (once), so later
        /// visits can recolour the saved map. Samples never change after sampling, nor cover after its job, so the worker
        /// can read them safely; never called after a ground job that a cover job follows (its cover is still to come).
        /// </summary>
        private static void SaveSamplesIfWanted(MapRaster raster)
        {
            if (!NeedsSamples || _samplesSaved || _pending.Key == null || raster != _lastRaster || !raster.SamplesReady)
                return;
            _samplesSaved = true;
            SampleFile.SaveInBackground(SampleFile.PathFor(MapCache.MapPath(_pending.Key)), raster.Layer, raster.Height, raster.Cover, raster.CoverTop,
                                        raster.Width, raster.Rows, _pending.BakedWater, _pending.BakedPoolsKey);
            Plugin.Log.LogInfo($"Saved the terrain samples for {HoleContext.SceneName}, so its saved map can follow the water.");
        }

        /// <summary>
        /// Shows a finished picture: sent to the GPU a few MB per frame where possible (a new map replaces the shown one
        /// once it is all there; a recolour copies only its changed blocks into the shown one), else all at once. Another
        /// kind of picture or style never goes into the shown one, where both would be seen mixed on the way.
        /// </summary>
        private static void Show(BigArray<Color32> pixels, BigArray<Color32>[] mips, int width, int height, Rect rect, bool[] changedBlocks, ShownPicture kind, MapView view)
        {
            bool same = _shownKind == kind && _shownView == view;
            _shownKind = kind;
            _shownView = view;
            _shownPixels = pixels;
            _shownMips = mips;
            _shownWidth = width;
            _shownHeight = height;
            if (MapUploader.Usable && mips != null && mips.Length + 1 == UploadPlan.Levels(width, height))
            {
                Uploader.Begin(pixels, mips, width, height, same ? Current as RenderTexture : null, changedBlocks);
                _uploadRect = rect;
                StepUpload();
                return;
            }
            ReplaceCurrent(Upload(pixels, mips, width, height), rect);
        }

        private static void StepUpload()
        {
            if (!Uploader.Step())
            {
                ReplaceCurrent(Upload(_shownPixels, _shownMips, _shownWidth, _shownHeight), _uploadRect);
                return;
            }
            if (Uploader.Busy)
                return;
            if (Uploader.IntoShown)
                Uploader.TakeFinished();
            else
                ReplaceCurrent(Uploader.TakeFinished(), _uploadRect);
        }

        /// <summary>
        /// Puts a finished picture on the GPU in one go (where pieces can't be used). Its mipmaps were made on the worker, so this is only copies: no
        /// mipmapping or new texture on the main thread when the current one is the same size (a recolour).
        /// </summary>
        private static Texture2D Upload(BigArray<Color32> pixels, BigArray<Color32>[] mips, int width, int height)
        {
            Texture2D tex = Current as Texture2D;
            int levels = mips != null ? mips.Length + 1 : 0;
            if (tex == null || tex.width != width || tex.height != height || !tex.isReadable || tex.mipmapCount != levels)
            {
                tex = new Texture2D(width, height, TextureFormat.RGBA32, true);
                MapCache.Prepare(tex);
            }
            if (mips == null || tex.mipmapCount != levels)
            {
                tex.SetPixels32(pixels.ToArray());
                tex.Apply(true, false);
                return tex;
            }
            MapUploader.Put(tex, 0, pixels);
            for (int m = 0; m < mips.Length; m++)
                MapUploader.Put(tex, m + 1, mips[m]);
            tex.Apply(false, false);
            return tex;
        }

        private static void CancelJob()
        {
            if (_job == null)
                return;
            _job.Cancel();
            _job = null;
            _jobCover = null;
            _steps = null;
        }

        private static void ReplaceCurrent(Texture tex, Rect rect)
        {
            if (Current != null && Current != tex)
                Object.Destroy(Current);
            Current = tex;
            if (tex == null)
                _shownPixels = null;
            CurrentWorldRect = rect;
            LavaFollow.Landed(tex != null && _shownKind == ShownPicture.Following);
        }

        /// <summary>
        /// What the map shows for a style: the drawn picture for Plain or when renders can't be made; the drawn picture
        /// too once they have failed or taken too long (<paramref name="gaveUp"/>); nothing new while they are still coming;
        /// the composed style once they are at hand.
        /// </summary>
        internal static ComposeAction ComposeAction(MapView view, bool rendersReady, bool renderWorks, bool gaveUp = false)
        {
            if (view == MapView.Plain || !renderWorks)
                return StyleStep.ShowDrawn;
            return rendersReady ? StyleStep.Compose : gaveUp ? StyleStep.ShowDrawn : StyleStep.WaitThenCompose;
        }

        /// <summary>
        /// The once-per-hole log line: request to readback (mostly GPU wait), and how much of it the main thread
        /// spent copying the layers out when they landed.
        /// </summary>
        internal static string RenderTimeLine(double totalMs, double mainThreadMs, string scene, int width, int height) =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture,
                          "Rendered the overhead view in {0:0} ms (main thread {1:0.0} ms; {2}, {3}x{4}).",
                          totalMs, mainThreadMs, scene, width, height);

        /// <summary>
        /// Whether a finished render is the one wanted now: done (not failed or replaced), for this hole and this
        /// water or lava level, and whole. Anything else that lands is dropped.
        /// </summary>
        internal static bool RenderIsCurrent(RenderPair pair, int generation, int waterKey) =>
            pair != null && pair.Done && !pair.Failed && pair.Generation == generation && pair.WaterKey == waterKey &&
            pair.Picture != null && pair.Picture.Length == pair.Width * pair.Height;

        /// <summary>
        /// Whether a new drawn picture goes straight to the screen: only when it is what the style shows. While another
        /// style is on its way it is kept as that style's base and never seen by itself, and live lava has its own picture.
        /// </summary>
        internal static bool ShowDrawnNow(ComposeAction action, bool following) => action == StyleStep.ShowDrawn && !following;

        /// <summary>The blocks of a recoloured drawn picture to copy: only over the drawn picture they patch, else all of it.</summary>
        internal static bool[] DrawnBlocks(bool shownIsDrawn, bool[] changedBlocks) => shownIsDrawn ? changedBlocks : null;

        /// <summary>
        /// Keeps a new drawn picture (from a job or the cache) as the base of the styles, and shows it unless a composed
        /// style will replace it.
        /// </summary>
        private static void ShowDrawn(BigArray<Color32> pixels, BigArray<Color32>[] mips, int width, int height, Rect rect, bool[] changedBlocks)
        {
            int generation = HoleContext.Generation;
            bool pending = _pending.Generation == generation;
            MapStyle style = pending ? _pending.Style : CurrentStyle();
            _drawnPixels = pixels;
            _drawnMips = mips;
            _drawnWidth = width;
            _drawnHeight = height;
            _drawnRect = rect;
            _drawnMpp = pending ? _pending.MetresPerPixel : rect.width / width;
            _drawnNight = style.Night;
            _drawnBoundary = style.Boundary;
            _drawnGeneration = generation;
            _drawnVersion++;
            if (!ShowDrawnNow(StyleActionNow(), _shownKind == ShownPicture.Following))
                return; // StepStyles shows what is made with it
            Show(pixels, mips, width, height, rect, DrawnBlocks(_shownKind == ShownPicture.Drawn, changedBlocks), ShownPicture.Drawn, MapView.Plain);
            _shownDrawnVersion = _drawnVersion;
        }

        /// <summary>The style that can be made: the chosen one, or Plain when renders can't be.</summary>
        private static MapView MadeView => RenderWorks ? Settings.MapStyleChoice.Value : MapView.Plain;

        private static bool RenderWorks => SceneRender.Works && !_composeBroken;

        /// <summary>Drawn and Satellite can be shown; where not, both show as Plain.</summary>
        internal static bool OverheadWorks => RenderWorks;

        private static StyleStep StyleActionNow()
        {
            int generation = HoleContext.Generation;
            bool gaveUp = _failedGeneration == generation || Time.unscaledTime - _frameSince > StyleWaitSeconds;
            return ComposeAction(Settings.MapStyleChoice.Value, HaveRenders(generation), RenderWorks, gaveUp);
        }

        /// <summary>Renders for this hole, the size of its drawn picture, are at hand (at any water level).</summary>
        private static bool HaveRenders(int generation) =>
            _render != null && _rendersGeneration == generation && _render.Length == _drawnWidth * _drawnHeight;

        /// <summary>
        /// Each frame, after the drawn map's step: gets the renders the chosen style needs (cache first), and makes the
        /// shown map match the chosen style, from what is at hand. The style setting itself is the truth, so a key
        /// pressed many times, or while a composition runs, always ends in the last chosen style.
        /// </summary>
        private static void StepStyles()
        {
            int generation = HoleContext.Generation;
            if (_pending.Generation != generation || HoleContext.Hole == null || _wanted)
                return; // the map's place and size aren't known yet
            MapView view = Settings.MapStyleChoice.Value;
            if (_styleChanged)
            {
                _styleChanged = false;
                Plugin.Log.LogInfo($"Map style: {view}.");
            }
            bool works = RenderWorks;
            if (view != MapView.Plain && !works && !_fallbackLogged && !_composeBroken)
            {
                _fallbackLogged = true;
                Plugin.Log.LogInfo("Overhead renders aren't available, so the map shows the plain drawn style.");
            }
            MapView made = MadeView;
            bool follow = LavaFollow.Expected(made);
            // Renders of a level the lava is passing through would be out of date at once.
            FetchRenders(made != MapView.Plain || (HoleCaching.Going && works), generation, follow || WaterMoving);
            if (follow)
            {
                var now = new LavaFollow.Inputs
                {
                    Generation = generation,
                    Width = _drawnWidth,
                    Height = _drawnHeight,
                    View = made,
                    World = _drawnRect,
                    MetresPerPixel = _drawnMpp,
                    Night = _drawnNight,
                    Boundary = _drawnBoundary,
                    AtRest = HaveRenders(generation) ? _render : null,
                    AtRestLevel = DetailTiles.LevelOf(_rendersWater),
                    Ground = GroundReady(generation) ? _lastRaster : null,
                    Style = DrawnStyle(generation),
                    EdgeShade = _edgeShadeGeneration == generation ? _edgeShade : null,
                    Keep = HoleCaching.Going && works,
                };
                if (HoleCaching.Hurrying)
                    LavaFollow.StepSaving(now);
                else
                    LavaFollow.Step(now);
            }

            // A picture on its way to the GPU comes first; a recolour is writing the drawn picture.
            bool drawnBusy = _job != null && _jobKind == JobKind.Recolour;
            if (_compose != null)
            {
                if (_compose.Done && !Uploader.Busy)
                    FinishCompose(generation);
                return;
            }
            if (Uploader.Busy || drawnBusy || _load != null)
                return;

            if (follow && _shownKind == ShownPicture.Following && _shownView == made && LavaFollow.Covers(made))
                return; // its lava is drawn live: nothing to do
            if (follow && LavaFollow.Ready(made))
            {
                BigArray<Color32> last = _shownKind == ShownPicture.Following ? _shownPixels : null;
                LavaFollow.Pictures p = LavaFollow.Publish();
                Show(p.Ground, p.GroundMips, p.Width, p.Height, _drawnRect, null, ShownPicture.Following, made);
                PictureArrays.Return(last); // the other style's, made for this alone
                if (p.EdgeShade != null)
                {
                    _edgeShade = p.EdgeShade;
                    _edgeShadeGeneration = generation;
                }
                PictureArrays.Return(_composedPixels);
                _composedPixels = null; // no style is composed on this hole again
                _composedMips = null;
                return;
            }
            if (follow && _shownKind == ShownPicture.Following && LavaFollow.Shown != null)
                return; // another style, which stays until this one is ready

            StyleStep action = StyleActionNow();
            if (action == StyleStep.WaitThenCompose)
                return; // whatever is on screen stays; the drawn picture is never shown on the way
            if (action == StyleStep.ShowDrawn)
            {
                if (_drawnPixels != null && _drawnGeneration == generation &&
                    (_shownKind != ShownPicture.Drawn || _shownDrawnVersion != _drawnVersion))
                {
                    Show(_drawnPixels, _drawnMips, _drawnWidth, _drawnHeight, _drawnRect, null, ShownPicture.Drawn, MapView.Plain);
                    _shownDrawnVersion = _drawnVersion;
                }
                return;
            }
            if (view == MapView.Drawn && (_drawnPixels == null || _drawnGeneration != generation))
                return; // its base is still being drawn
            bool shown = _shownKind == ShownPicture.Composed && _shownView == view;
            if (shown && _shownRenderVersion == _renderVersion && (view == MapView.Satellite || _shownDrawnVersion == _drawnVersion))
                return;
            StartCompose(view, generation);
        }

        /// <summary>The hole's ground is sampled at the drawn map's size (a map saved without its samples has none until it is rebuilt).</summary>
        private static bool GroundReady(int generation) =>
            (_job == null || _jobKind == JobKind.Recolour) && _lastRaster != null && _lastRasterGeneration == generation && _lastRaster.HasSamples &&
            _lastRaster.Width == _drawnWidth && _lastRaster.Rows == _drawnHeight;

        /// <summary>The look of the hole's drawn map, with the water as it is now.</summary>
        private static MapStyle DrawnStyle(int generation) =>
            _pending.Generation == generation ? WithWater(_pending.Style, CurrentStyle()) : CurrentStyle();

        private static void StartCompose(MapView view, int generation)
        {
            int n = _drawnWidth * _drawnHeight;
            BigArray<byte> edge = null;
            BoundaryShape shape = null;
            if (view == MapView.Satellite && _drawnBoundary)
            {
                // Worked out from the boundary on the worker (once per hole), never read from the raster a job may be using.
                if (_edgeShade != null && _edgeShadeGeneration == generation && _edgeShade.Length == n)
                    edge = _edgeShade;
                else
                    shape = new BoundaryShape(_drawnWidth, _drawnHeight, _drawnMpp, _drawnRect.min, HoleContext.Polygons);
            }
            _composeDrawnVersion = _drawnVersion;
            _composeRenderVersion = _renderVersion;
            ReleaseComposed();
            _compose = ComposeJob.Start(view, _drawnWidth, _drawnHeight, _drawnPixels, _render, _drawnNight, _render, edge, shape,
                                        _composedPixels, _composedMips);
        }

        /// <summary>The worker is about to fill the composed arrays again: a lost GPU copy is refilled from the drawn picture meanwhile.</summary>
        private static void ReleaseComposed()
        {
            if (_shownPixels == null || !ReferenceEquals(_shownPixels, _composedPixels))
                return;
            _shownPixels = _drawnPixels; // (null before the drawn picture is made: then it is simply composed again)
            _shownMips = _drawnMips;
        }

        /// <summary>A finished composition: shown if it is still what is wanted, else dropped (the next frame starts the right one).</summary>
        private static void FinishCompose(int generation)
        {
            ComposeJob job = _compose;
            _compose = null;
            if (job.Error != null)
            {
                _composeBroken = true; // the drawn map shows from the next frame on
                Plugin.Log.LogWarning($"The map style could not be composed ({job.Error.GetType().Name}: {job.Error.Message}), so the map shows the plain drawn style.");
                return;
            }
            if (job.Output == null)
                return;
            _composedPixels = job.Output;
            _composedMips = job.Mips;
            if (job.View == MapView.Satellite && _drawnBoundary && job.EdgeShade != null)
            {
                _edgeShade = job.EdgeShade;
                _edgeShadeGeneration = generation;
            }
            MapView view = Settings.MapStyleChoice.Value;
            bool current = job.View == view && (view == MapView.Satellite || _composeDrawnVersion == _drawnVersion) && _composeRenderVersion == _renderVersion &&
                           job.Width == _drawnWidth && job.Height == _drawnHeight;
            if (!current || StyleActionNow() != StyleStep.Compose)
                return;
            Show(job.Output, job.Mips, job.Width, job.Height, _drawnRect, null, ShownPicture.Composed, job.View);
            _shownDrawnVersion = _composeDrawnVersion;
            _shownRenderVersion = _composeRenderVersion;
        }

        /// <summary>
        /// Gets this hole's render for the current water or lava level, one step a frame: the saved one if there is
        /// one, else a new one (then saved). A level that moves on drops the getting of the
        /// old one, so only the newest level is rendered and kept; the render at hand stays meanwhile. With
        /// <paramref name="hold"/> (the lava is moving, or drawn live) none are started, except the hole's first, which
        /// is then kept and saved whatever level it shows; a saved one of any level will do there too.
        /// </summary>
        private static void FetchRenders(bool wanted, int generation, bool hold)
        {
            int now = DetailTiles.WaterKey(), water = now;
            bool fetching = _renderLoad != null || _renderPair != null, anyLevel = hold;
            hold &= HaveRenders(generation) || fetching;
            if (hold && fetching && !HaveRenders(generation))
                water = _fetchWater;
            if (fetching && (_fetchGeneration != generation || _fetchWater != water))
                DropFetch(); // a pair already in flight lands unwatched and is dropped
            if (_renderLoad != null)
            {
                if (!_renderLoad.Done)
                    return;
                RenderLoad load = _renderLoad;
                _renderLoad = null;
                if (!load.Missing)
                {
                    KeepRenders(load.Picture, _loadWater, generation);
                    return;
                }
                if (load.Error != null)
                    Plugin.Log.LogInfo($"The saved overhead view for {HoleContext.SceneName} could not be used ({load.Error}); rendering it again.");
                _renderPair = SceneRender.Request(_drawnRect, _drawnWidth, _drawnHeight, generation, water);
                RenderTime.Restart();
                return;
            }
            if (_renderPair != null)
            {
                RenderPair pair = _renderPair;
                if (!pair.Done && !pair.Failed)
                    return;
                _renderPair = null;
                if (RenderIsCurrent(pair, generation, water))
                {
                    if (!_renderTimeLogged)
                    {
                        _renderTimeLogged = true;
                        Plugin.Log.LogInfo(RenderTimeLine(RenderTime.Elapsed.TotalMilliseconds, pair.MainMs, HoleContext.SceneName, pair.Width, pair.Height));
                    }
                    // Saved only for the hole's first render (what a returning player sees first) and never while that
                    // hole's last save still runs, as the level it was really made at. Never changed after this, so the
                    // saving worker reads it safely.
                    if (SaveWholeRenders(_firstRendersGeneration != generation))
                        RenderCache.SaveHole(RenderCache.HoleKey(HoleContext.SceneName, Application.version, HoleContext.Cup, _drawnMpp),
                                             RenderKey(pair.ShownKey), pair.Picture, _drawnWidth, _drawnHeight);
                    KeepRenders(pair.Picture, pair.ShownKey, generation);
                    return;
                }
                if (RetryRender(pair.Failed, SceneRender.Works, _renderDrops))
                {
                    _renderDrops++;
                    _renderPair = SceneRender.Request(_drawnRect, _drawnWidth, _drawnHeight, generation, water);
                    RenderTime.Restart();
                    return;
                }
                FetchFailed(generation, water, SceneRender.Works ? pair.Why ?? "it could not be rendered" : null);
                return;
            }
            if (!wanted || (hold && HaveRenders(generation)) || (HaveRenders(generation) && _rendersWater == water) || (_failedGeneration == generation && _failedWater == water))
                return;
            _fetchGeneration = generation;
            _fetchWater = water;
            _renderDrops = 0;
            _loadWater = anyLevel ? RenderCache.StoredLevel(RenderCache.Folder, RenderCache.HoleKey(HoleContext.SceneName, Application.version, HoleContext.Cup, _drawnMpp), water) : water;
            _renderLoad = RenderCache.Start(RenderKey(_loadWater), _drawnWidth, _drawnHeight);
        }

        /// <summary>Whether a hole's whole-map renders are saved: only its first ones (later water levels are rendered again when needed).</summary>
        internal static bool SaveWholeRenders(bool firstForHole) => firstForHole;

        /// <summary>Whether a failed whole-hole render pair is asked for again: once, if it was dropped (not broken) and renders still work.</summary>
        internal static bool RetryRender(bool dropped, bool renderWorks, int dropsSoFar) =>
            dropped && renderWorks && dropsSoFar + 1 < RenderTries;

        /// <summary>Whether a failed level drops the renders at hand: yes when they show another level, so the old water is never composed.</summary>
        internal static bool DropRendersAfterFailure(bool haveRenders, int rendersWater, int water) =>
            haveRenders && rendersWater != water;

        private static string RenderKey(int water) =>
            RenderCache.Key(HoleContext.SceneName, Application.version, HoleContext.Cup, _drawnMpp, water);

        private static void KeepRenders(BigArray<Color32> picture, int water, int generation)
        {
            _render = picture;
            _rendersWater = water;
            _rendersGeneration = generation;
            _firstRendersGeneration = generation;
            _renderVersion++;
        }

        /// <summary>
        /// No renders for this level: the drawn map shows (said once a hole; nothing when the renders turned off, which
        /// says so itself). Renders of another level are dropped, so the old water is not shown composed.
        /// </summary>
        private static void FetchFailed(int generation, int water, string why)
        {
            if (DropRendersAfterFailure(HaveRenders(generation), _rendersWater, water))
            {
                _render = null;
                _rendersGeneration = -1;
                _renderVersion++;
            }
            bool first = _failedGeneration != generation;
            _failedGeneration = generation;
            _failedWater = water;
            if (first && why != null)
                Plugin.Log.LogInfo($"The overhead view of {HoleContext.SceneName} was not made ({why}), so the map shows the plain drawn style.");
        }

        private static void DropFetch()
        {
            _renderLoad = null; // its worker finishes on its own
            _renderPair?.Fail(); // abandoned: a pair still queued is skipped, one in flight lands without being copied
            _renderPair = null;
        }

        /// <summary>Forgets every style picture, render and running step (on hole change and shutdown); late results are never used.</summary>
        private static void ResetStyles()
        {
            DropFetch();
            _compose?.Cancel();
            _compose = null;
            _drawnPixels = null;
            _drawnMips = null;
            _drawnGeneration = -1;
            _render = null;
            _rendersGeneration = -1;
            _firstRendersGeneration = -1;
            _failedGeneration = -1;
            _fetchGeneration = -1;
            _composedPixels = null;
            _composedMips = null;
            _edgeShade = null;
            _edgeShadeGeneration = -1;
            _renderTimeLogged = false;
            LavaFollow.Reset();
            _waterMovedAt = float.NegativeInfinity;
            _shownKind = ShownPicture.Nothing;
        }

        /// <summary>Writes the current map to BepInEx/Minimap_dump_&lt;scene&gt;.png.</summary>
        internal static void Dump()
        {
            if (Current == null)
            {
                Plugin.Log.LogInfo(Building ? "The map is still being built." : "There is no map to save.");
                return;
            }
            string path = Path.Combine(Paths.BepInExRootPath, $"Minimap_dump_{HoleContext.SceneName}.png");
            byte[] png = _shownPixels != null
                ? ImageConversion.EncodeArrayToPNG(_shownPixels.ToArray(), UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, (uint)_shownWidth, (uint)_shownHeight)
                : (Current as Texture2D)?.EncodeToPNG();
            if (png == null)
            {
                Plugin.Log.LogInfo("There is no map to save.");
                return;
            }
            File.WriteAllBytes(path, png);
            Plugin.Log.LogInfo($"Map saved to {path}{(FollowsLava ? " (without its lava, which is drawn live)" : "")}");
        }
    }

    /// <summary>
    /// What the map shows for the chosen style (see <see cref="MapBuilder.ComposeAction(MapView, bool, bool)"/>): the drawn
    /// picture; whatever is on screen until the renders are at hand; or the style composed from them.
    /// </summary>
    internal enum ComposeAction { ShowDrawn, WaitThenCompose, Compose }

    /// <summary>What a change of water or lava level leads to (see <see cref="MapBuilder.WaterAction"/>).</summary>
    internal enum WaterResponse { None, Wait, Recolour, Rebuild }

    /// <summary>
    /// What a finished ground job leads to (see <see cref="MapBuilder.NextAfterGround"/>): show and save it; show it
    /// and then add trees and structures in a second job (saved after that); or nothing (stale or failed).
    /// </summary>
    internal enum AfterGround { ShowAndSave, ShowThenCover, Nothing }
}
