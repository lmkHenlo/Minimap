using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Minimap
{
    /// <summary>
    /// Holes where lava (or water) rises and falls: gets ready, once, a picture of the map without the lava, one of the
    /// lava, and the depth of the ground under it. From then on the lava is drawn at its level every frame on the GPU
    /// (<see cref="LavaPainter"/>), and nothing is rendered, coloured or uploaded again however much it moves.
    /// <see cref="MapBuilder"/> asks it each frame; its slow work runs on workers and its uploads a few MB a frame.
    /// </summary>
    internal static class LavaFollow
    {
        private const int RenderTries = 2;
        /// <summary>The smallest thing (square metres) that stands out of the lava, and where lava was missing at rest.</summary>
        private const float LeastStanding = 10f, LeastCovering = 1f;
        /// <summary>How far (metres) under the level at rest the ground must be for lava to be sure to show there.</summary>
        private const float SurelyUnder = 1f;
        /// <summary>How much a separate pool's level must move (metres), and how often at most (seconds), to work out the depth again.</summary>
        private const float PoolStep = 0.02f, PoolSeconds = 0.5f;
        private const float GroundWaitSeconds = 3f;

        private static int _generation = -1;
        /// <summary>Not possible on this hole: at all, only with the renders (Drawn and Satellite), or only with the drawn map (Drawn and Plain).</summary>
        private static bool _failed, _failedRenders, _failedDrawn;

        private static RenderPair _pair;
        private static int _drops;
        private static Work<Scenery> _sceneryWork;
        private static Scenery _scenery;
        /// <summary>Whether the saved scenery was looked for on this hole, and whether it is what the work above is.</summary>
        private static bool _savedTried, _savedLoading;
        /// <summary>Since when everything is there but the ground's heights.</summary>
        private static float _groundMissedAt = -1f;
        private static Work<DrawnEnds> _endsWork;
        private static DrawnEnds _ends;
        private static Work<Pictures> _picturesWork;
        /// <summary>Made, its lava on the GPU or on its way there; its ground waits to be shown.</summary>
        private static Pictures _pictures;
        private static RenderTexture _over;
        private static readonly PieceUploader<Color32> Uploader = MapUploader.ForPictures();
        private static readonly PieceUploader<ulong> DepthUploader = MapUploader.ForDepth();
        internal static bool Working => _pair != null || _sceneryWork != null || _endsWork != null || _picturesWork != null || _depthWork != null || Uploader.Busy || DepthUploader.Busy;

        private static Work<LavaDepth> _depthWork;
        private static bool _depthWorkFine, _depthFine;
        private static RenderTexture _depth;
        /// <summary>A depth on its way to the graphics card.</summary>
        private static LavaDepth _depthSent;
        private static LavaDepth _depthInfo;
        private static LavaLevels _depthLevels, _depthWorkLevels, _live;
        private static float _nextPools;

        /// <summary>What the map on screen is drawn with, or null.</summary>
        internal static LavaOverlay Shown { get; private set; }
        /// <summary>Goes with a map without lava that is on its way to the GPU: on screen from the same frame as that one.</summary>
        private static LavaOverlay _next;

        /// <summary>The hole without its lava: the render (alpha: what is an object or shaded), what stands out of the lava, and the lava alone.</summary>
        private sealed class Scenery
        {
            internal BigArray<Color32> Dry, Lava;
            internal BigArray<bool> Stands;
            internal bool LavaIsObject;
            /// <summary>What it is saved as.</summary>
            internal string Key;
        }

        /// <summary>The drawn map with no water and with water everywhere.</summary>
        internal sealed class DrawnEnds
        {
            internal BigArray<Color32> Dry, Wet;
        }

        /// <summary>One style's two pictures with their smaller levels.</summary>
        internal sealed class Pictures
        {
            internal MapView View;
            internal int Width, Height;
            internal BigArray<Color32> Ground, Over;
            internal BigArray<Color32>[] GroundMips, OverMips;
            internal BigArray<byte> EdgeShade;
        }

        /// <summary>What <see cref="MapBuilder"/> has at hand this frame.</summary>
        internal struct Inputs
        {
            internal int Generation, Width, Height;
            internal MapView View;
            internal Rect World;
            internal float MetresPerPixel;
            internal bool Night, Boundary;
            /// <summary>The hole's render with the lava in place, or null.</summary>
            internal BigArray<Color32> AtRest;
            /// <summary>The main level it shows.</summary>
            internal float AtRestLevel;
            /// <summary>The hole's raster once it has all its samples, or null.</summary>
            internal MapRaster Ground;
            internal MapStyle Style;
            internal BigArray<byte> EdgeShade;
            /// <summary>The overhead styles' pictures are to be saved even if the style shown doesn't need them.</summary>
            internal bool Keep;
        }

        /// <summary>Something running on a worker; polled once a frame.</summary>
        private sealed class Work<T> where T : class
        {
            private volatile bool _done;
            internal bool Done => _done;
            internal T Result { get; private set; }
            internal Exception Error { get; private set; }

            internal static Work<T> Start(Func<T> make)
            {
                var work = new Work<T>();
                Workers.Run(() =>
                {
                    try { work.Result = make(); }
                    catch (Exception e) { work.Error = e; }
                    finally { work._done = true; }
                });
                return work;
            }
        }

        /// <summary>Whether this style will be (or is) followed on this hole.</summary>
        internal static bool Expected(MapView view)
        {
            Follow(HoleContext.Generation);
            return !_failed && (view == MapView.Plain || (!_failedRenders && SceneRender.Works)) && (view == MapView.Satellite || !_failedDrawn) &&
                   LavaSurface.Current.Count > 0 && MapUploader.Usable && LavaPainter.Works;
        }

        /// <summary>Whether what is shown (or on its way to the screen) is this style, whole.</summary>
        internal static bool Covers(MapView view)
        {
            LavaOverlay o = _next ?? Shown;
            return o != null && o.View == view && o.Over.IsCreated();
        }

        /// <summary>Whether this style's pictures are ready to be shown (see <see cref="Publish"/>).</summary>
        internal static bool Ready(MapView view) =>
            _pictures != null && _pictures.View == view && _over != null && _depth != null;

        /// <summary>
        /// Whether what the overhead styles need on this hole is still to be made and saved. Once it isn't,
        /// <see cref="SavedScenery"/> says which files it is in.
        /// </summary>
        internal static bool SceneryToCome => Expected(MapView.Satellite) && _scenery == null;

        /// <summary>The saved view without lava and that of the lava alone, or nulls where there are none.</summary>
        internal static (string dry, string lava) SavedScenery => _scenery?.Key == null ? (null, null) : RenderCache.LavaPaths(RenderCache.Folder, _scenery.Key);

        /// <summary>Only makes and saves what the overhead styles need (going through every hole).</summary>
        internal static void StepSaving(Inputs now)
        {
            Follow(now.Generation);
            StepScenery(now);
        }

        /// <summary>Hands over the picture without lava, to be put in the map's place; its lava shows once it is there (<see cref="Landed"/>).</summary>
        internal static Pictures Publish()
        {
            Free(_next?.Over);
            _next = new LavaOverlay(_pictures.View, _over) { Depth = _depth, DepthWorld = _depthInfo.World, Reference = _depthInfo.Reference };
            _over = null;
            Pictures p = _pictures;
            _pictures = null;
            return p;
        }

        /// <summary>Another picture is on screen from now on: one without lava (<paramref name="needsLava"/>), or one with its own.</summary>
        internal static void Landed(bool needsLava)
        {
            if (needsLava && _next == null)
                return; // the same picture again (its GPU copy was lost)
            Free(Shown?.Over);
            Shown = needsLava ? _next : null;
            if (!needsLava)
                Free(_next?.Over);
            _next = null;
        }

        /// <summary>Moves the preparations on, one step a frame.</summary>
        internal static void Step(Inputs now)
        {
            Follow(now.Generation);
            if (Shown != null && !Shown.Over.IsCreated())
            {
                Free(Shown.Over); // the graphics were reset: made again
                Shown = null;
            }
            StepUpload();
            StepDepth(now);
            if (now.View != MapView.Plain || now.Keep)
                StepScenery(now);
            StepEnds(now);
            StepPictures(now);
        }

        private static void StepScenery(Inputs now)
        {
            if (_scenery != null || _failedRenders)
                return;
            if (_sceneryWork != null)
            {
                if (!_sceneryWork.Done)
                    return;
                Work<Scenery> work = _sceneryWork;
                _sceneryWork = null;
                _scenery = work.Result;
                if (_savedLoading)
                {
                    _savedLoading = false;
                    if (_scenery != null)
                        Plugin.Log?.LogInfo($"lava from cache ({HoleContext.SceneName}, {now.Width}x{now.Height})");
                    else if (work.Error != null)
                        Plugin.Log?.LogInfo($"The saved lava of {HoleContext.SceneName} could not be used ({work.Error.Message}); rendering it again.");
                    return; // rendered from the next frame on if there was none
                }
                if (_scenery != null)
                    RenderCache.SaveLava(RenderCache.Folder, _scenery.Key, _scenery.Dry, _scenery.Lava, now.Width, now.Height, RenderCache.FolderLimitBytes);
                else
                    RendersFailed(work.Error != null ? work.Error.Message : "its surface did not show in the render");
                return;
            }
            if (_pair != null)
            {
                RenderPair pair = _pair;
                if (!pair.Failed && !pair.Done)
                    return;
                _pair = null;
                if (pair.Failed || pair.Picture == null || pair.Lava == null)
                {
                    if (++_drops >= RenderTries)
                        RendersFailed(pair.Why ?? "it could not be rendered on its own");
                    return;
                }
                bool lavaIsObject = LavaIsObject();
                string key = KeyOf(now);
                BigArray<Color32> dry = pair.Picture, lava = pair.Lava, atRest = now.AtRest;
                int width = pair.Width, height = pair.Height;
                float pixel = now.MetresPerPixel * now.MetresPerPixel, sure = now.AtRestLevel - SurelyUnder;
                int least = Mathf.CeilToInt(LeastStanding / pixel), leastSure = Mathf.CeilToInt(LeastCovering / pixel);
                Rect world = now.World;
                GroundGrid coarse = SceneRender.Ground(now.Generation);
                _sceneryWork = Work<Scenery>.Start(() =>
                    MakeScenery(dry, lava, atRest, coarse?.Under(sure, world, width, height), width, least, leastSure, lavaIsObject, key));
                return;
            }
            if (!_savedTried)
            {
                _savedTried = _savedLoading = true;
                bool lavaIsObject = LavaIsObject();
                string key = KeyOf(now), folder = RenderCache.Folder;
                int width = now.Width, height = now.Height;
                _sceneryWork = Work<Scenery>.Start(() => RenderCache.TryLoadLava(folder, key, width, height, out BigArray<Color32> dry, out BigArray<Color32> lava)
                    ? new Scenery { Dry = dry, Lava = lava, LavaIsObject = lavaIsObject, Stands = LavaPicture.Unpack(lava), Key = key } : null);
                return;
            }
            if (now.AtRest == null)
                return; // the hole's own render comes first
            _pair = SceneRender.RequestDry(now.World, now.Width, now.Height, now.Generation);
        }

        private static Scenery MakeScenery(BigArray<Color32> dry, BigArray<Color32> lava, BigArray<Color32> atRest, BigArray<bool> under, int width, int least, int leastSure, bool lavaIsObject, string key)
        {
            if (!ShowsLava(lava))
                return null;
            BigArray<bool> stands = LavaPicture.Standing(dry, atRest, under, width, least, leastSure);
            LavaPicture.Pack(lava, stands);
            return new Scenery { Dry = dry, Lava = lava, LavaIsObject = lavaIsObject, Stands = stands, Key = key };
        }

        private static string KeyOf(Inputs now) => RenderCache.HoleKey(HoleContext.SceneName, Application.version, HoleContext.Cup, now.MetresPerPixel);

        /// <summary>Whether the lava itself is on one of the layers of objects.</summary>
        private static bool LavaIsObject()
        {
            CoverMasks cover = CoverLayers.Current;
            return LavaSurface.IsOn(cover.Foliage | cover.Solid | cover.Raised);
        }

        private static bool ShowsLava(BigArray<Color32> lava)
        {
            for (int i = 0; i < lava.Length; i++)
                if (lava[i].a > 127)
                    return true;
            return false;
        }

        private static void RendersFailed(string why)
        {
            _failedRenders = true;
            if (SceneRender.Works)
                Plugin.Log?.LogInfo($"The lava or water on {HoleContext.SceneName} can't be followed in the overhead styles ({why}); they are rendered again once it is at rest.");
        }

        private static void StepEnds(Inputs now)
        {
            if (_ends != null || _failedDrawn)
                return;
            if (_endsWork != null)
            {
                if (!_endsWork.Done)
                    return;
                Work<DrawnEnds> work = _endsWork;
                _endsWork = null;
                _ends = work.Result;
                if (_ends == null)
                {
                    _failedDrawn = true;
                    Plugin.Log?.LogInfo($"The lava or water on {HoleContext.SceneName} can't be followed smoothly in the drawn styles ({work.Error?.Message}).");
                }
                return;
            }
            // Satellite doesn't need them; they are made after it is up, so that switching styles is quick.
            if (now.Ground == null || now.Ground.Busy || (now.View == MapView.Satellite && !Covers(MapView.Satellite)))
                return;
            MapRaster ground = now.Ground;
            MapStyle style = now.Style;
            style.Pools = Copy(style.Pools); // the hole's own list changes on the main thread
            Vector2[][] outline = Copy(HoleContext.Polygons);
            ground.SetBusy(true); // nothing else may draw with it meanwhile
            _endsWork = Work<DrawnEnds>.Start(() =>
            {
                try { return MakeEnds(ground, style, outline); }
                finally { ground.SetBusy(false); }
            });
        }

        private static WaterPool[] Copy(IReadOnlyList<WaterPool> pools) => pools == null ? new WaterPool[0] : new List<WaterPool>(pools).ToArray();

        /// <summary>The hole's own lists are refilled on the main thread, so workers get copies.</summary>
        private static Vector2[][] Copy(IReadOnlyList<IReadOnlyList<Vector2>> polygons)
        {
            var copy = new Vector2[polygons?.Count ?? 0][];
            for (int k = 0; k < copy.Length; k++)
                copy[k] = new List<Vector2>(polygons[k]).ToArray();
            return copy;
        }

        /// <summary>Colours the drawn map at both ends, with the hole's own raster (which has all it needs for that already).</summary>
        internal static DrawnEnds MakeEnds(MapRaster ground, MapStyle style, Vector2[][] outline)
        {
            return new DrawnEnds { Dry = Colour(ground, LavaPicture.AtLevel(style, LavaPicture.Below), outline), Wet = Colour(ground, LavaPicture.AtLevel(style, LavaPicture.Above), outline) };
        }

        private static BigArray<Color32> Colour(MapRaster raster, MapStyle style, Vector2[][] outline)
        {
            BigArray<Color32> output = PictureArrays.Rent(raster.Width * raster.Rows);
            raster.ClearBoundary();
            foreach (Vector2[] polygon in outline)
                raster.DrawBoundary(polygon);
            foreach (bool _ in raster.ComposeSteps(style, output, 64)) { }
            return output;
        }

        private static void StepPictures(Inputs now)
        {
            if (_picturesWork != null)
            {
                if (!_picturesWork.Done)
                    return;
                Work<Pictures> work = _picturesWork;
                _picturesWork = null;
                if (work.Error != null)
                {
                    _failed = true;
                    Plugin.Log?.LogInfo($"The lava or water on {HoleContext.SceneName} can't be followed smoothly ({work.Error.Message}).");
                    return;
                }
                if (work.Result.View != now.View)
                    return; // the style was changed meanwhile
                _pictures = work.Result;
                Uploader.Begin(_pictures.Over, _pictures.OverMips, _pictures.Width, _pictures.Height, null, null, quiet: true);
                return;
            }
            if (_pictures != null)
            {
                if (_pictures.View == now.View)
                    return; // on its way, or waiting to be shown
                Uploader.Cancel();
                Free(_over);
                _over = null;
                _pictures = null;
            }
            if (Covers(now.View) || (now.View != MapView.Satellite && _ends == null) || (now.View != MapView.Plain && _scenery == null))
                return;
            Scenery scenery = _scenery;
            DrawnEnds ends = _ends;
            BoundaryShape shape = now.View == MapView.Satellite && now.Boundary && now.EdgeShade == null
                ? new BoundaryShape(now.Width, now.Height, now.MetresPerPixel, now.World.min, HoleContext.Polygons) : null;
            _picturesWork = Work<Pictures>.Start(() => MakePictures(now, scenery, ends, shape));
        }

        private static Pictures MakePictures(Inputs now, Scenery scenery, DrawnEnds ends, BoundaryShape shape)
        {
            int n = now.Width * now.Height;
            var p = new Pictures
            {
                View = now.View,
                Width = now.Width,
                Height = now.Height,
                Ground = PictureArrays.Rent(n),
                Over = PictureArrays.Rent(n),
            };
            switch (now.View)
            {
                case MapView.Satellite:
                    p.EdgeShade = now.Boundary ? now.EdgeShade ?? shape?.Shade() : null;
                    LavaPicture.Satellite(scenery.Dry, scenery.Stands, scenery.Lava, p.EdgeShade, p.Ground, p.Over);
                    break;
                case MapView.Drawn:
                    LavaPicture.Drawn(ends.Dry, ends.Wet, scenery.Dry, scenery.Stands, scenery.Lava, scenery.LavaIsObject, now.Night, p.Ground, p.Over);
                    break;
                default:
                    ends.Dry.CopyTo(p.Ground, n);
                    ends.Wet.CopyTo(p.Over, n);
                    break;
            }
            p.GroundMips = MipChain.Build(p.Ground, p.Width, p.Height);
            p.OverMips = MipChain.Build(p.Over, p.Width, p.Height);
            return p;
        }

        private static void StepUpload()
        {
            if (_pictures == null || _over != null || !Uploader.Busy)
                return;
            if (!Uploader.Step())
            {
                _failed = true; // uploading in pieces doesn't work here
                _pictures = null;
                return;
            }
            if (Uploader.Busy)
                return;
            _over = Uploader.TakeFinished();
            Uploader.ReleaseStaging();
            PictureArrays.Return(_pictures.Over);
            _pictures.Over = null;
            _pictures.OverMips = null;
        }

        /// <summary>
        /// The ground's depth: from the roofs' grid (known a second after the hole loads) until the drawn map's samples
        /// are complete, then from those. Again if a separate pool changes its level.
        /// </summary>
        private static void StepDepth(Inputs now)
        {
            if (_depthWork != null)
            {
                if (!_depthWork.Done)
                    return;
                Work<LavaDepth> work = _depthWork;
                _depthWork = null;
                if (work.Error != null)
                {
                    _failed = true;
                    Plugin.Log?.LogInfo($"The lava or water on {HoleContext.SceneName} can't be followed smoothly ({work.Error.Message}).");
                    return;
                }
                _depthSent = work.Result;
                DepthUploader.Begin(_depthSent.Levels[0], _depthSent.Smaller, _depthSent.Width, _depthSent.Height, null, null, quiet: true);
                return;
            }
            if (_depthSent != null)
            {
                if (!DepthUploader.Step())
                {
                    _failed = true; // uploading in pieces doesn't work here
                    _depthSent = null;
                    return;
                }
                if (DepthUploader.Busy)
                    return;
                RenderTexture old = _depth;
                _depthInfo = _depthSent;
                _depthSent = null;
                _depth = DepthUploader.TakeFinished();
                foreach (BigArray<ulong> texels in _depthInfo.Levels)
                    texels.Dispose(); // it is on the graphics card now
                _depthFine = _depthWorkFine;
                _depthLevels = _depthWorkLevels;
                SetDepth(Shown);
                SetDepth(_next);
                Free(old);
                return;
            }
            if (_depth != null && !_depth.IsCreated())
            {
                Free(_depth); // the graphics were reset: made again
                _depth = null;
            }
            GroundGrid coarse = now.Ground == null ? SceneRender.Ground(now.Generation) : null;
            bool fine = now.Ground != null;
            if (!fine && coarse == null)
            {
                // Usually the drawn map's samples are on their way. Where they aren't, nothing has looked at the ground when all
                // the rest came from disk.
                if (_scenery == null)
                    _groundMissedAt = -1f;
                else if (_groundMissedAt < 0f)
                    _groundMissedAt = Time.unscaledTime;
                else if (Time.unscaledTime - _groundMissedAt > GroundWaitSeconds)
                    SceneRender.WantGround(now.Generation);
                return;
            }
            int pools = HoleContext.Pools.Count;
            if (_live == null || _live.Pools.Length != pools)
                _live = new LavaLevels(0f, new float[pools]);
            HoleContext.ReadLevels(_live);
            bool wanted = _depth == null || (fine && !_depthFine);
            if (!wanted && Time.unscaledTime >= _nextPools)
                wanted = _depthLevels.PoolDistance(_live) > PoolStep;
            if (!wanted)
                return;
            _nextPools = Time.unscaledTime + PoolSeconds;
            var level = new LavaLevels(_live.Main, (float[])_live.Pools.Clone());
            WaterPool[] at = Copy(HoleContext.Pools);
            for (int k = 0; k < at.Length; k++)
                at[k] = at[k].At(level.Pools[k]);
            MapRaster ground = now.Ground;
            _depthWorkFine = fine;
            _depthWorkLevels = level;
            _depthWork = Work<LavaDepth>.Start(() => LavaDepth.Make(fine ? GroundGrid.From(ground) : coarse, level.Main, at));
        }

        private static void SetDepth(LavaOverlay overlay)
        {
            if (overlay == null)
                return;
            overlay.Depth = _depth;
            overlay.DepthWorld = _depthInfo.World;
            overlay.Reference = _depthInfo.Reference;
        }

        private static void Follow(int generation)
        {
            if (_generation == generation)
                return;
            Reset();
            _generation = generation;
        }

        /// <summary>Forgets everything (on hole change and shutdown); work still running is never used.</summary>
        internal static void Reset()
        {
            _generation = -1;
            _failed = _failedRenders = _failedDrawn = false;
            _pair?.Fail();
            _pair = null;
            _drops = 0;
            _sceneryWork = null;
            _scenery = null;
            _savedTried = _savedLoading = false;
            _groundMissedAt = -1f;
            _endsWork = null;
            _ends = null;
            _picturesWork = null;
            _pictures = null;
            _depthWork = null;
            _depthInfo = null;
            _depthFine = false;
            _depthLevels = null;
            Uploader.Cancel();
            Uploader.ReleaseStaging();
            DepthUploader.Cancel();
            DepthUploader.ReleaseStaging();
            _depthSent = null;
            Free(_over);
            _over = null;
            Free(Shown?.Over);
            Shown = null;
            Free(_next?.Over);
            _next = null;
            Free(_depth);
            _depth = null;
            PictureArrays.Clear();
        }

        private static void Free(RenderTexture rt)
        {
            if (rt == null)
                return;
            rt.Release();
            Object.Destroy(rt);
        }
    }
}
