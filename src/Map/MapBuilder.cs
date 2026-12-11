using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using BepInEx;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// Makes the current hole's map: from the cache when it has been built before, otherwise baked a little
    /// per frame (<see cref="Settings.MapBudgetMs"/>) and then cached.
    /// </summary>
    internal static class MapBuilder
    {
        /// <summary>Bumped whenever the map looks different for the same samples, so old saved maps are not reused.</summary>
        private const int StyleVersion = 4; // 2: smooth edges; 3: metre-scale blends, no outlines, edge shadow, new palette; 4: pools

        internal static Texture2D Current { get; private set; }
        /// <summary>World x/z rectangle covered by <see cref="Current"/>.</summary>
        internal static Rect CurrentWorldRect { get; private set; }
        internal static bool Building => _job != null;

        private static BakeJob _job;
        private static IEnumerator<bool> _steps;
        private static readonly Stopwatch Budget = new Stopwatch();
        private static readonly Stopwatch Total = new Stopwatch();
        private static string _key;
        private static bool _saveWhenDone;
        private static bool _wanted;
        private static MapRaster _lastRaster;
        private static int _lastRasterGeneration = -1;
        private static bool _recolourWanted;
        /// <summary>The last shown picture's arrays, free to fill again when the water next changes.</summary>
        private static BakeBuffers _spare;

        internal static void Init()
        {
            HoleContext.Changed += OnHoleChanged;
            HoleContext.WaterChanged += OnWaterChanged;
        }

        internal static void Shutdown()
        {
            HoleContext.Changed -= OnHoleChanged;
            HoleContext.WaterChanged -= OnWaterChanged;
            CancelJob();
            ReplaceCurrent(null, default);
        }

        private static void OnHoleChanged()
        {
            CancelJob();
            ReplaceCurrent(null, default);
            _lastRaster = null;
            _lastRasterGeneration = -1;
            _recolourWanted = false;
            _spare = null;
            _wanted = HoleContext.Hole != null;
        }

        private static void OnWaterChanged() => _recolourWanted = true;

        /// <summary>
        /// Whether to recolour the current samples now: the water changed, they are this hole's, and neither a job
        /// nor a cancelled job's worker is still using them (otherwise it waits and is not lost).
        /// </summary>
        internal static bool RecolourNow(bool wanted, bool jobRunning, bool rasterBusy, bool haveRaster) =>
            wanted && haveRaster && !jobRunning && !rasterBusy;

        /// <summary>Recolours the samples we already have; no resampling, and no caching (the key has no water level).</summary>
        private static void Recolour()
        {
            _recolourWanted = false;
            int generation = HoleContext.Generation;
            StartJob(new BakeJob(generation, _lastRaster, null, CurrentStyle(), HoleContext.Polygons, () => StillValid(generation),
                                 buildMips: true, buffers: _spare), null);
            _spare = null; // the new job owns them now
        }

        internal static void Tick()
        {
            if (Settings.ClearMapCache.Value)
            {
                MapCache.Clear();
                Settings.ClearMapCache.Value = false;
            }

            if (_wanted && ReadyToStart())
            {
                _wanted = false;
                LoadOrBake();
            }

            if (_job == null)
            {
                bool haveRaster = _lastRaster != null && _lastRasterGeneration == HoleContext.Generation;
                if (RecolourNow(_recolourWanted, false, haveRaster && _lastRaster.Busy, haveRaster))
                    Recolour();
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
        };

        internal static int StyleKey(MapStyle s) =>
            StyleVersion * 8 + (s.Hillshade ? 1 : 0) + (s.Boundary ? 2 : 0) + (s.Night ? 4 : 0);

        private static void LoadOrBake()
        {
            Rect bounds = HoleContext.BoundsWorld;
            float mapHeightPx = Screen.height * Settings.HeightPercent.Value / 100f;
            float mpp = MapDetail.MetresPerPixel(Settings.MapDetailOverride.Value, Settings.ZoomMeters.Value, mapHeightPx);
            mpp = MapDetail.FitSide(Mathf.Max(bounds.width, bounds.height), mpp);
            int w = Mathf.Max(1, Mathf.CeilToInt(bounds.width / mpp));
            int h = Mathf.Max(1, Mathf.CeilToInt(bounds.height / mpp));
            var rect = new Rect(bounds.xMin, bounds.yMin, w * mpp, h * mpp);

            MapStyle style = CurrentStyle();
            string key = MapCache.Key(HoleContext.SceneName, Application.version, HoleContext.Cup, mpp, StyleKey(style));
            if (MapCache.TryLoad(key, out Texture2D cached) && cached.width == w && cached.height == h)
            {
                ReplaceCurrent(cached, rect);
                Plugin.Log.LogInfo($"map from cache ({HoleContext.SceneName}, {w}x{h})");
                return;
            }
            if (cached != null)
                Object.Destroy(cached);

            var raster = new MapRaster(w, h, mpp, bounds.min);
            int generation = HoleContext.Generation;
            _lastRaster = raster;
            _lastRasterGeneration = HoleContext.Generation;
            var job = new BakeJob(generation, raster, (x, y) =>
            {
                Vector2 p = raster.PixelCentreWorld(x, y);
                return TerrainSampler.Sample(p.x, p.y);
            }, style, HoleContext.Polygons, () => StillValid(generation), buildMips: true);
            StartJob(job, key);
            Plugin.Log.LogInfo($"Building the map for {HoleContext.SceneName} ({w}x{h} at {mpp:0.##} m/px)...");
        }

        /// <summary>The hole the bake is for is still the live hole and its terrain is still loaded.</summary>
        internal static bool StillValid(int generation) =>
            generation == HoleContext.Generation && HoleContext.Hole != null && TerrainManager.TerrainSize != Vector2.zero;

        private static void StartJob(BakeJob job, string cacheKey)
        {
            _job = job;
            _key = cacheKey;
            _saveWhenDone = cacheKey != null;
            _steps = job.Steps(Budget, Settings.MapBudgetMs.Value).GetEnumerator();
            Total.Restart();
        }

        private static void Finish()
        {
            BakeJob job = _job;
            _job = null;
            _steps = null;
            if (job.Error != null)
                Plugin.Log.LogWarning($"The map could not be drawn: {job.Error}");
            // Never show or cache a map for a hole that is no longer the live one.
            if (!job.Completed || !StillValid(job.Generation))
                return;
            MapRaster r = job.Raster;
            Texture2D tex = Upload(job.Output, job.Mips, r.Width, r.Rows);
            var rect = new Rect(r.OriginWorld.x, r.OriginWorld.y, r.Width * r.MetresPerPixel, r.Rows * r.MetresPerPixel);
            ReplaceCurrent(tex, rect);
            if (_saveWhenDone)
            {
                // The saving worker reads the picture, so it is not handed on for reuse.
                MapCache.SaveInBackground(MapCache.MapPath(_key), job.Output, r.Width, r.Rows);
                _spare = null;
                Plugin.Log.LogInfo($"Map built in {Total.Elapsed.TotalSeconds:0.0} s ({HoleContext.SceneName}).");
            }
            else
            {
                _spare = new BakeBuffers(job.Output, job.Mips);
            }
        }

        /// <summary>
        /// Puts a finished picture on the GPU. Its mipmaps were made on the worker, so this is only copies: no
        /// mipmapping or new texture on the main thread when the current one is the same size (a recolour).
        /// </summary>
        private static Texture2D Upload(Color32[] pixels, Color32[][] mips, int width, int height)
        {
            Texture2D tex = Current;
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
            _steps = null;
        }

        private static void ReplaceCurrent(Texture2D tex, Rect rect)
        {
            if (Current != null && Current != tex)
                Object.Destroy(Current);
            Current = tex;
            CurrentWorldRect = rect;
        }

        /// <summary>Writes the current map to BepInEx/HenlosMinimap_dump_&lt;scene&gt;.png.</summary>
        internal static void Dump()
        {
            if (Current == null)
            {
                Plugin.Log.LogInfo(Building ? "The map is still being built." : "There is no map to save.");
                return;
            }
            string path = Path.Combine(Paths.BepInExRootPath, $"HenlosMinimap_dump_{HoleContext.SceneName}.png");
            File.WriteAllBytes(path, Current.EncodeToPNG());
            Plugin.Log.LogInfo($"Map saved to {path}");
        }
    }
}
