using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BepInEx;
using UnityEngine;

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
        private static readonly MapUploader Uploader = new MapUploader();
        private static Rect _uploadRect;
        /// <summary>The shown map's pixels on the CPU (for the dump, and to refill a lost GPU texture).</summary>
        private static Color32[] _shownPixels;
        private static Color32[][] _shownMips;
        private static int _shownWidth, _shownHeight;

        internal static void Init()
        {
            HoleContext.Changed += OnHoleChanged;
            HoleContext.WaterChanged += OnWaterChanged;
        }

        internal static void Shutdown()
        {
            HoleContext.Changed -= OnHoleChanged;
            HoleContext.WaterChanged -= OnWaterChanged;
            LogRecolours();
            CancelJob();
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
            _lastRaster = null;
            _lastRasterGeneration = -1;
            _recolourWanted = false;
            _spare = null;
            _load = null;
            _waterMoved = false;
            _samplesSaved = false;
            _wanted = HoleContext.Hole != null;
        }

        private static void OnWaterChanged()
        {
            _recolourWanted = true;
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
            if (Settings.ClearMapCache.Value)
            {
                MapCache.Clear();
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
                Show(_shownPixels, _shownMips, _shownWidth, _shownHeight, CurrentWorldRect, null);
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
                switch (WaterAction(_recolourWanted, false, haveRaster && _lastRaster.Busy, haveRaster, haveMap))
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
            Foliage = Settings.ShowFoliage.Value && CoverLayers.Works,
            Structures = Settings.ShowStructures.Value && CoverLayers.Works,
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
            float mpp = MapDetail.ForScreen(Settings.MapDetailOverride.Value, Screen.height);
            mpp = MapDetail.FitSide(Mathf.Max(bounds.width, bounds.height), mpp);
            int w = Mathf.Max(1, Mathf.CeilToInt(bounds.width / mpp));
            int h = Mathf.Max(1, Mathf.CeilToInt(bounds.height / mpp));
            MapStyle style = CurrentStyle();
            _pending = new PendingMap
            {
                Width = w,
                Height = h,
                MetresPerPixel = mpp,
                Origin = bounds.min,
                Rect = new Rect(bounds.xMin, bounds.yMin, w * mpp, h * mpp),
                Style = style,
                BakedWater = style.WaterHeight,
                BakedPoolsKey = HoleContext.PoolsKey,
                Key = MapCache.Key(HoleContext.SceneName, Application.version, HoleContext.Cup, mpp, StyleKey(style)),
                Generation = HoleContext.Generation,
            };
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
                Show(load.Pixels, load.Mips, load.Width, load.Height, _pending.Rect, null);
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
                _shownPixels = null; // read straight into a texture: no CPU copy to refill from
                ReplaceCurrent(cached, _pending.Rect);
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
            CoverLayers.ReportMissingLayers(Settings.ShowFoliage.Value || Settings.ShowStructures.Value);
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
            }, p.Style, HoleContext.Polygons, () => StillValid(generation), buildMips: GroundNeedsMips(coverWanted, _showGround));
            Build.Restart();
            StartJob(job, p.Key, coverWanted ? JobKind.Ground : JobKind.Map);
            Plugin.Log.LogInfo($"Building the map for {HoleContext.SceneName} ({p.Width}x{p.Height} at {p.MetresPerPixel:0.##} m/px)...");
        }

        /// <summary>The map being looked up or built for the current hole.</summary>
        private struct PendingMap
        {
            internal int Width, Height, Generation;
            internal float MetresPerPixel;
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
            _steps = job.Steps(Budget, Settings.MapBudgetMs.Value).GetEnumerator();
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
                        Show(job.Output, job.Mips, r.Width, r.Rows, rect, null);
                    StartCover(job.Generation, r);
                    return;
                }
                Show(job.Output, job.Mips, r.Width, r.Rows, rect, null);
                SaveMap(job.Output, r);
                SaveSamplesIfWanted(r);
                return;
            }

            if (!job.Completed || !StillValid(job.Generation))
                return;
            if (kind == JobKind.Cover)
            {
                Show(job.Output, job.Mips, r.Width, r.Rows, rect, null);
                Plugin.Log.LogInfo($"Added trees and structures in {Total.Elapsed.TotalSeconds:0.0} s ({HoleContext.SceneName}).");
                SaveMap(job.Output, r);
                SaveSamplesIfWanted(r);
                return;
            }

            // A recolour for a new water level.
            float colourMs = (float)Total.Elapsed.TotalMilliseconds;
            var upload = Stopwatch.StartNew();
            Show(job.Output, job.Mips, r.Width, r.Rows, rect, job.InPlace ? job.ChangedBlocks : null);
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
        private static void SaveMap(Color32[] pixels, MapRaster r)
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

        /// <summary>
        /// Once the water or lava has moved on this hole, saves its samples next to its saved map (once), so later
        /// visits can recolour the saved map. Samples never change after sampling, nor cover after its job, so the worker
        /// can read them safely; never called after a ground job that a cover job follows (its cover is still to come).
        /// </summary>
        private static void SaveSamplesIfWanted(MapRaster raster)
        {
            if (!_waterMoved || _samplesSaved || _pending.Key == null || raster != _lastRaster || !raster.SamplesReady)
                return;
            _samplesSaved = true;
            SampleFile.SaveInBackground(SampleFile.PathFor(MapCache.MapPath(_pending.Key)), raster.Layer, raster.Height, raster.Cover, raster.CoverTop,
                                        raster.Width, raster.Rows, _pending.BakedWater, _pending.BakedPoolsKey);
            Plugin.Log.LogInfo($"Saved the terrain samples for {HoleContext.SceneName}, so its saved map can follow the water.");
        }

        /// <summary>
        /// Shows a finished picture: sent to the GPU a few MB per frame where possible (a new map replaces the shown one
        /// once it is all there; a recolour copies only its changed blocks into the shown one), else all at once.
        /// </summary>
        private static void Show(Color32[] pixels, Color32[][] mips, int width, int height, Rect rect, bool[] changedBlocks)
        {
            _shownPixels = pixels;
            _shownMips = mips;
            _shownWidth = width;
            _shownHeight = height;
            if (MapUploader.Usable && mips != null && mips.Length + 1 == UploadPlan.Levels(width, height))
            {
                Uploader.Begin(pixels, mips, width, height, Current as RenderTexture, changedBlocks);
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
        private static Texture2D Upload(Color32[] pixels, Color32[][] mips, int width, int height)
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
                tex.SetPixels32(pixels);
                tex.Apply(true, false);
                return tex;
            }
            tex.SetPixelData(pixels, 0);
            for (int m = 0; m < mips.Length; m++)
                tex.SetPixelData(mips[m], m + 1);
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
                ? ImageConversion.EncodeArrayToPNG(_shownPixels, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_SRGB, (uint)_shownWidth, (uint)_shownHeight)
                : (Current as Texture2D)?.EncodeToPNG();
            if (png == null)
            {
                Plugin.Log.LogInfo("There is no map to save.");
                return;
            }
            File.WriteAllBytes(path, png);
            Plugin.Log.LogInfo($"Map saved to {path}");
        }
    }

    /// <summary>What a change of water or lava level leads to (see <see cref="MapBuilder.WaterAction"/>).</summary>
    internal enum WaterResponse { None, Wait, Recolour, Rebuild }

    /// <summary>
    /// What a finished ground job leads to (see <see cref="MapBuilder.NextAfterGround"/>): show and save it; show it
    /// and then add trees and structures in a second job (saved after that); or nothing (stale or failed).
    /// </summary>
    internal enum AfterGround { ShowAndSave, ShowThenCover, Nothing }
}
