using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Minimap
{
    /// <summary>
    /// Renders world rects from straight above (<see cref="OverheadCamera"/>), a few times over (the scenery, the ground and
    /// the trees and structures, each alone), reads the renders back without stalling the frame and puts them together
    /// on a worker (<see cref="SceneImage.Separate"/>). At most two renders a frame, only when asked (never every frame).
    /// If rendering can't work here (or reading renders back fails again and again) it says so once and stays off for the
    /// session; callers then show the plain drawn map. A single failed readback only drops that pair.
    /// </summary>
    internal static class SceneRender
    {
        private static readonly Color Background = new Color(0.08f, 0.10f, 0.12f, 1f);
        private static readonly RenderQueue Queue = new RenderQueue();
        private static readonly List<RenderPair> InFlight = new List<RenderPair>();
        private static readonly Color NothingBehind = SceneImage.Nothing;
        /// <summary>The scan of the current hole's roofs and then the look at its light, made before its first render.</summary>
        private static RoofScan _roofs;
        /// <summary>The highest the main water or lava of that hole gets; minus infinity when it stays where it is.</summary>
        private static float _highest;
        private static HoleProbe _probe;
        /// <summary>The hole whose <see cref="Ground"/> is wanted though nothing is to be rendered.</summary>
        private static int _groundWanted = -1;
        /// <summary>The pair being rendered, a few renders a frame, and what is left of it.</summary>
        private static RenderPair _current;
        private static readonly Queue<(Part part, Layer layer)> Passes = new Queue<(Part, Layer)>();
        /// <summary>Parts begun and not put together yet; few at once, each takes five pictures of the hole.</summary>
        private static int _openParts;
        private const int MostOpenParts = 2, SmallPassesPerFrame = 2;
        /// <summary>Parts bigger than this (pixels) are made one at a time: each holds five pictures.</summary>
        private const int BigPart = 5_000_000, SmallPart = 1_000_000;
        private static bool _broken;
        private static int _readbackErrors;
        /// <summary>Whether this graphics device reads textures back without stalling: 0 not asked yet, 1 yes, 2 no.</summary>
        private static int _asyncReadback;

        /// <summary>Readback errors in a session that turn the renders off; fewer only drop their pairs.</summary>
        internal const int MaxReadbackErrors = 3;
        /// <summary>Shade on the ground narrower than this (metres) is no shadow, nor are loose pieces smaller than this (square metres).</summary>
        private const float ScanShare = 0.12f;
        private const float ThinnestShadow = 1.25f, LeastShadow = 6f;

        /// <summary>
        /// Whether overhead renders can be made: the game members exist, the device can read renders back, the layers
        /// are known (read directly, so a failure of the older sampled trees-and-structures pass doesn't stop the
        /// renders), and rendering hasn't been turned off.
        /// </summary>
        internal static bool Works =>
            !_broken && GameAccess.FeatureWorks(GameAccess.SceneRenderFeature) && WorksFrom(false, true, AsyncReadback, CoverLayers.Current);

        /// <summary>See <see cref="Works"/>: all of these must hold, and the trees, structures and raised layers must all be found.</summary>
        internal static bool WorksFrom(bool broken, bool featureWorks, bool asyncReadback, CoverMasks cover) =>
            !broken && featureWorks && asyncReadback && cover.Foliage != 0 && cover.Solid != 0 && cover.Raised != 0;

        /// <summary>Whether the <paramref name="errors"/>-th readback error of the session turns the renders off.</summary>
        internal static bool ReadbackErrorDisables(int errors) => errors >= MaxReadbackErrors;

        /// <summary>
        /// What a render that has landed does: nothing for a pair already failed, replaced or abandoned; drop a pair for an
        /// earlier hole; count an error; else its pixels are used.
        /// </summary>
        internal static Readback OnLanded(bool failed, bool stale, bool hasError)
        {
            if (failed)
                return Readback.Ignore;
            if (stale)
                return Readback.Drop;
            return hasError ? Readback.Error : Readback.Use;
        }

        /// <summary>Asked once: a device without async readback would leave every render waiting, so the map stays drawn.</summary>
        private static bool AsyncReadback
        {
            get
            {
                if (_asyncReadback == 0)
                {
                    bool ok;
                    try
                    {
                        ok = ReadSupportsAsyncReadback();
                    }
                    catch (Exception)
                    {
                        ok = false;
                    }
                    _asyncReadback = ok ? 1 : 2;
                    if (!ok)
                        Plugin.Log?.LogWarning("This graphics device can't read renders back without stalling, so the map shows the plain drawn style.");
                }
                return _asyncReadback == 1;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ReadSupportsAsyncReadback() => SystemInfo.supportsAsyncGPUReadback;

        /// <summary>Renders being made or read back, or the hole still being looked over before the first.</summary>
        internal static bool Working => Readbacks.Busy || _groundWanted == HoleContext.Generation || _current != null || Queue.Count > 0 || InFlight.Count > 0 || (_roofs != null && !_roofs.Done) || (_probe != null && !_probe.Done);

        /// <summary>
        /// Asks for a render of the world rect at w × h for this generation and water level. Returns the pair to
        /// watch; it is already Failed if rendering doesn't work.
        /// </summary>
        internal static RenderPair Request(Rect world, int w, int h, int generation, int waterKey) =>
            Request(new RenderPair(world, w, h, generation, waterKey));

        /// <summary>Like <see cref="Request(Rect, int, int, int, int)"/>, without the lava (or water) that rises and falls here, and with it alone.</summary>
        internal static RenderPair RequestDry(Rect world, int w, int h, int generation) =>
            Request(new RenderPair(world, w, h, generation, 0, dry: true));

        /// <summary>Like <see cref="Request(Rect, int, int, int, int)"/>, without the lava (or water) that rises and falls here.</summary>
        internal static RenderPair RequestWithoutLava(Rect world, int w, int h, int generation, int waterKey) =>
            Request(new RenderPair(world, w, h, generation, waterKey, dry: true, skipLava: true));

        private static RenderPair Request(RenderPair pair)
        {
            int w = pair.Width, h = pair.Height;
            Rect world = pair.World;
            if (!Works || w <= 0 || h <= 0 || world.width <= 0f || world.height <= 0f)
            {
                pair.Fail();
                return pair;
            }
            return Queue.Add(pair);
        }

        /// <summary>
        /// Makes the next renders of the pair being made, else starts the next waiting one (called once per frame from
        /// Plugin.Update). The hole's roofs are found first, a little a frame, the first time a render is wanted.
        /// </summary>
        internal static void Tick()
        {
            Readbacks.Tick();
            for (int k = InFlight.Count - 1; k >= 0; k--)
                if (InFlight[k].Done || InFlight[k].Failed)
                    InFlight.RemoveAt(k);
            if (_current != null && (_current.Failed || _current.Generation != HoleContext.Generation))
                StopCurrent();
            if (_current == null && Queue.Count == 0 && _groundWanted != HoleContext.Generation)
                return;
            if (!Works)
            {
                StopCurrent();
                Queue.Clear();
                _groundWanted = -1;
                return;
            }
            try
            {
                if (_current == null)
                {
                    if (!HoleKnown())
                        return;
                    _groundWanted = -1;
                    _current = Queue.Next(HoleContext.Generation);
                    if (_current == null)
                        return;
                    MakeParts(_current);
                }
                // One a frame, since each draws the whole hole (two of a zoomed-in tile's), and only once the last ones have been asked back.
                for (int k = 0; k < SmallPassesPerFrame && Passes.Count > 0 && !Readbacks.Full; k++)
                {
                    (Part part, Layer layer) = Passes.Peek();
                    int pixels = part.Area.width * part.Area.height;
                    if (k > 0 && pixels > SmallPart)
                        break;
                    if (!part.Begun && System.Threading.Volatile.Read(ref _openParts) >= (pixels > BigPart ? 1 : MostOpenParts))
                        return;
                    Passes.Dequeue();
                    Submit(part, layer);
                    if (part.Pair.Failed)
                        Close(part); // stopped at its last render, with the others landed: nothing else would
                    if (pixels > SmallPart)
                        break;
                }
                if (Passes.Count == 0)
                    _current = null; // all of it is on its way
            }
            catch (Exception e)
            {
                StopCurrent();
                Disable($"Overhead renders failed ({e.GetType().Name}: {e.Message}), so the map shows the plain drawn style.");
            }
        }

        private static void StopCurrent(string why = null)
        {
            _current?.Fail(why);
            _current = null;
            foreach ((Part part, Layer _) in Passes)
                Close(part); // begun or not, no more of it will come
            Passes.Clear();
        }

        /// <summary>The renders a part is put together from (see <see cref="SceneImage.Separate"/>); of the lava alone, the lit ones.</summary>
        private enum Layer { Flat, Objects, FlatGround, LitGround, Lit }

        /// <summary>A piece of a pair: all of it, the part under some roofs, or the lava alone.</summary>
        private sealed class Part
        {
            internal readonly RenderPair Pair;
            /// <summary>The cut this part shows (an index into the roofs' heights), or -1.</summary>
            internal readonly int Cut;
            internal readonly RoofMap Roofs;
            internal readonly bool LavaOnly;
            /// <summary>The part of the pair's picture it covers.</summary>
            internal readonly RectInt Area;
            internal readonly BigArray<Color32>[] Renders = new BigArray<Color32>[5];
            /// <summary>Renders still to land.</summary>
            internal int Left;
            internal bool Begun, Closed;

            /// <summary>That part's place in the world.</summary>
            internal Rect World
            {
                get
                {
                    float x = Pair.World.width / Pair.Width, y = Pair.World.height / Pair.Height;
                    return new Rect(Pair.World.xMin + Area.x * x, Pair.World.yMin + Area.y * y, Area.width * x, Area.height * y);
                }
            }

            /// <summary>Nothing under a roof has shadows: the roof's own would cover all of it.</summary>
            internal Layer[] Layers => LavaOnly ? new[] { Layer.Lit, Layer.LitGround }
                                     : Cut >= 0 || (Roofs != null && Roofs.NoShadows) ? new[] { Layer.Flat, Layer.Objects, Layer.FlatGround }
                                     : new[] { Layer.Flat, Layer.Objects, Layer.FlatGround, Layer.LitGround, Layer.Lit };

            internal Part(RenderPair pair, int cut = -1, RoofMap roofs = null, bool lavaOnly = false)
            {
                Area = cut < 0 ? new RectInt(0, 0, pair.Width, pair.Height) : roofs.PixelArea(cut, pair.World, pair.Width, pair.Height);
                Pair = pair;
                Cut = cut;
                Roofs = roofs;
                LavaOnly = lavaOnly;
                Left = Layers.Length;
            }
        }

        private static void MakeParts(RenderPair pair)
        {
            Passes.Clear();
            RoofMap roofs = _probe?.Roofs;
            var parts = new List<Part> { new Part(pair, roofs: roofs) };
            if (roofs != null)
                foreach (int k in roofs.UsedIn(pair.World))
                {
                    var part = new Part(pair, k, roofs);
                    if (part.Area.width > 0 && part.Area.height > 0)
                        parts.Add(part);
                }
            if (pair.Dry && !pair.SkipLava)
                parts.Add(new Part(pair, lavaOnly: true));
            pair.PartsLeft = parts.Count;
            foreach (Part part in parts)
                foreach (Layer layer in part.Layers)
                    Passes.Enqueue((part, layer));
        }

        /// <summary>The layers of everything to show and of the objects in it, or false while the game's own aren't known.</summary>
        private static bool Masks(out int with, out int objects)
        {
            CoverMasks cover = CoverLayers.Current;
            objects = with = 0;
            SceneExclusions? ex = SceneLayers.ReadGame();
            if (ex == null)
                return false;
            Camera main = Camera.main;
            with = SceneLayers.StaticMask(main != null ? main.cullingMask : ~0, ex.Value);
            objects = with & (cover.Foliage | cover.Solid | cover.Raised);
            return true;
        }

        /// <summary>
        /// Time per frame for the roof search: a little, since it comes on top of whatever else the map needs then. The same
        /// share of a frame at any frame rate, or the search would take four times as long at 60 fps as at 240.
        /// </summary>
        internal static float ScanBudgetMs(float settingMs, float frameMs, bool hurrying) =>
            hurrying ? settingMs : Mathf.Clamp(frameMs * ScanShare, Mathf.Max(0.5f, settingMs * 0.25f), Mathf.Max(0.5f, settingMs));

        /// <summary>Whether this hole's roofs and light are known; steps the search for them until they are.</summary>
        private static bool HoleKnown()
        {
            int generation = HoleContext.Generation;
            if (_roofs == null || _roofs.Generation != generation)
            {
                _roofs?.Cancel();
                _roofs = null;
                _probe = null;
                CoverMasks cover = CoverLayers.Current;
                var ground = new List<Vector3> { HoleContext.Cup };
                if (HoleContext.Tee.HasValue)
                    ground.Add(HoleContext.Tee.Value);
                // The water or lava as high as it gets: it may rise before the renders are made.
                var pools = new List<WaterPool>();
                foreach (WaterPool pool in HoleContext.Pools)
                    pools.Add(pool.At(LavaSurface.Highest(pool.Height)));
                float highest = LavaSurface.Highest(HoleContext.WaterHeight);
                _highest = highest > HoleContext.WaterHeight ? highest : float.NegativeInfinity;
                using (Hitches.Measure(Hitches.LookingUnderRoofs)) _roofs = new RoofScan(generation, HoleContext.BoundsWorld, cover.Solid, cover.Raised, SceneLayers.TerrainMask(),
                                      HoleContext.Cup.y + OverheadCamera.Height - 1f, ground, highest, pools, HoleContext.Polygons);
            }
            if (!_roofs.Done)
            {
                using (Hitches.Measure(Hitches.LookingUnderRoofs)) _roofs.Step(ScanBudgetMs(HoleCaching.BudgetMs, Time.unscaledDeltaTime * 1000f, HoleCaching.Hurrying));
                if (!_roofs.Done)
                    return false;
                if (_roofs.Error != null)
                    Plugin.Log?.LogWarning($"Roofs and overhangs could not be looked for on {HoleContext.SceneName}, so they may hide what is below them ({_roofs.Error.GetType().Name}: {_roofs.Error.Message}).");
            }
            if (_probe == null)
            {
                if (!Masks(out int with, out int objects))
                    return true; // the render itself will say so
                _probe = new HoleProbe(generation, HoleContext.BoundsWorld, _roofs.Roofs, with, with & ~objects, CoverLayers.Current.Foliage, _roofs.Ground, HoleContext.Polygons);
            }
            if (_probe.Done)
                return true;
            _probe.Step();
            if (!_probe.Done)
                return false;
            if (_probe.Error != null)
                Plugin.Log?.LogInfo($"{HoleContext.SceneName} could not be looked over before rendering it ({_probe.Error}); roofs are cut as planned.");
            if (_roofs.Error == null)
                Plugin.Log?.LogInfo(RoofLine(HoleContext.SceneName, _probe.Roofs, _roofs.Roofs, _roofs.Seconds, _highest));
            if (_probe.Giants > 0)
                Plugin.Log?.LogInfo(TreesLine(HoleContext.SceneName, _probe.Giants, _probe.Widest, _probe.UnderTrees, _probe.Roofs != null && _probe.Roofs.NoShadows));
            if (_probe.Light < 1f)
                Plugin.Log?.LogInfo(LightLine(HoleContext.SceneName, _probe.Light));
            return true;
        }

        /// <summary>Looks at a hole's ground even if nothing of it is to be rendered (see <see cref="Ground"/>).</summary>
        internal static void WantGround(int generation)
        {
            if (Works && Ground(generation) == null && (_roofs == null || _roofs.Generation != generation || !_roofs.Done))
                _groundWanted = generation;
        }

        /// <summary>The ground of this hole as the roofs' grid has it, or null when that isn't known (yet).</summary>
        internal static GroundGrid Ground(int generation) => _roofs != null && _roofs.Generation == generation ? _roofs.Ground : null;

        /// <summary>The once-per-hole log line about roofs: what is cut, and how much more the search alone would have cut.</summary>
        internal static string RoofLine(string scene, RoofMap roofs, RoofMap planned, double seconds, float highest = float.NegativeInfinity)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            if (roofs == null || roofs.CutCells == 0)
                return string.Format(culture, planned == null ? "No roofs to look under on {0} ({1:0.0} s)." : "Nothing over the ground to look under on {0} after all ({1:0.0} s).", scene, seconds);
            return string.Format(culture, "Looking under the roofs on {0}: {1:0.#}% of the map (of {4:0}% looked at), cut at {2} m{5} ({3:0.0} s).",
                                 scene, 100.0 * roofs.CutCells / roofs.Cut.Length,
                                 string.Join(", ", Array.ConvertAll(new ArraySegment<float>(roofs.Heights, 0, roofs.FirstTree).ToArray(), m => m.ToString("0", culture))), seconds,
                                 planned == null ? 0.0 : 100.0 * planned.CutCells / planned.Cut.Length,
                                 float.IsNegativeInfinity(highest) ? "" : string.Format(culture, "; the water or lava gets up to {0:0.#} m", highest));
        }

        internal static string TreesLine(string scene, int giants, float widest, float covered, bool opened) =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "Giant trees on {0}: {1}, up to {2:0} m wide, over {3:0.#}% of what is in play; {4}.",
                          scene, giants, widest, covered * 100f, opened ? "the view is opened under them" : "left whole");

        internal static string LightLine(string scene, float light) =>
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} is bright: its overhead view is lit at {1:0}%.", scene, light * 100f);

        /// <summary>Drops waiting renders and any still being read back (on hole change or when the map is replaced).</summary>
        internal static void Clear()
        {
            StopCurrent();
            Queue.Clear();
            foreach (RenderPair pair in InFlight)
                pair.Fail();
            InFlight.Clear();
            if (_roofs != null && _roofs.Generation != HoleContext.Generation)
            {
                _roofs.Cancel();
                _roofs = null;
                _probe = null;
            }
        }

        /// <summary>Drops everything and destroys the camera (when the plugin is unloaded). Readbacks still landing release their own textures.</summary>
        internal static void Shutdown()
        {
            Clear();
            _roofs?.Cancel();
            _roofs = null;
            _probe = null;
            Readbacks.Shutdown();
            OverheadCamera.Destroy();
        }

        /// <summary>Turns the renders off for the session (when their per-frame step is turned off after an error).</summary>
        internal static void TurnOff() =>
            Disable("Overhead renders stopped after an error, so the map shows the plain drawn style.");

        /// <summary>Turns the renders off until the game restarts, and says why once.</summary>
        private static void Disable(string reason)
        {
            Clear();
            if (_broken)
                return;
            _broken = true;
            Plugin.Log?.LogWarning(reason);
        }

        /// <summary>Makes one of a part's renders and starts reading it back.</summary>
        private static void Submit(Part part, Layer layer)
        {
            using Hitches.Scope timed = Hitches.Measure(Hitches.MakingRenders);
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            RenderPair pair = part.Pair;
            if (!Masks(out int with, out int objects))
            {
                StopCurrent("the game's layers aren't known yet"); // not a failure of the renders
                return;
            }
            int lavaLayer = -1;
            if (pair.Dry)
            {
                lavaLayer = LavaSurface.SpareLayer(LayerMask.LayerToName);
                if (lavaLayer < 0)
                {
                    StopCurrent("the game leaves no layer free");
                    return;
                }
                with &= ~(1 << lavaLayer);
                objects &= ~(1 << lavaLayer);
            }
            var shot = new OverheadShot
            {
                World = part.World,
                CutAt = part.Cut < 0 ? float.NaN : part.Roofs.Heights[part.Cut],
                OnlyAbove = float.NaN,
                Shadows = layer == Layer.Lit || layer == Layer.LitGround,
                // Nothing at all under a cut must show as that, so that the whole view is kept there.
                Background = layer == Layer.Objects || part.Cut >= 0 ? NothingBehind : Background,
                Mask = part.LavaOnly ? (layer == Layer.Lit ? 1 << lavaLayer : 0)
                     : layer == Layer.Objects ? objects
                     : layer == Layer.Flat || layer == Layer.Lit ? with : with & ~objects,
            };
            int w = part.Area.width, h = part.Area.height, whole = pair.Width * pair.Height;
            RenderTexture rt = Readbacks.Target(w, h);
            try
            {
                if (!OverheadCamera.Supported(rt))
                {
                    StopCurrent();
                    Disable("Overhead renders aren't supported here, so the map shows the plain drawn style.");
                    return;
                }
                if (!pair.Begun)
                {
                    pair.Begun = true;
                    pair.ShownKey = DetailTiles.WaterKey();
                }
                if (!part.Begun)
                {
                    part.Begun = true;
                    System.Threading.Interlocked.Increment(ref _openParts);
                }
                using (new OverheadCamera.FixedLight(_probe?.Light ?? 1f))
                using (lavaLayer < 0 ? null : new LavaSurface.OnLayer(lavaLayer))
                    OverheadCamera.Render(shot, rt);
                if (!InFlight.Contains(pair))
                    InFlight.Add(pair);
                // Parts of a whole-hole picture use arrays of its full size, so that they can be used again.
                BigArray<Color32> px = PictureArrays.Rent(whole >= PictureArrays.Smallest ? whole : w * h);
                Readbacks.Read(rt, w, h, px, () => !pair.Failed && pair.Generation == HoleContext.Generation, read => Landed(part, layer, px, read));
                rt = null; // theirs from now on
            }
            finally
            {
                Readbacks.GiveBack(rt); // not handed over: something threw first
                pair.AddMainMs((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            }
        }

        /// <summary>A part is finished with, or will never be: another may begin. Counted once, from any thread.</summary>
        private static void Close(Part part)
        {
            lock (part)
            {
                if (!part.Begun || part.Closed)
                    return;
                part.Closed = true;
            }
            System.Threading.Interlocked.Decrement(ref _openParts);
        }

        /// <summary>A render has landed in memory (told on the main thread), or never will.</summary>
        private static void Landed(Part part, Layer layer, BigArray<Color32> px, bool read)
        {
            RenderPair pair = part.Pair;
            bool going = false;
            try
            {
                bool failed = pair.Failed, stale = pair.Generation != HoleContext.Generation;
                switch (OnLanded(failed, stale, !failed && !stale && !read))
                {
                    case Readback.Ignore:
                        InFlight.Remove(pair); // cleared, replaced or abandoned while in flight: never shown
                        return;
                    case Readback.Drop:
                        Drop(pair);
                        return;
                    case Readback.Error:
                        Drop(pair, "it could not be read back");
                        _readbackErrors++;
                        if (ReadbackErrorDisables(_readbackErrors))
                            Disable($"Overhead renders couldn't be read back ({_readbackErrors} times), so the map shows the plain drawn style.");
                        else
                            Plugin.Log?.LogInfo("An overhead render couldn't be read back; it is dropped and asked for again.");
                        return;
                }
                part.Renders[(int)layer] = px;
                going = true;
                if (--part.Left == 0)
                    PutTogether(part);
            }
            catch (Exception e)
            {
                Drop(pair);
                Disable($"Overhead renders failed ({e.GetType().Name}: {e.Message}), so the map shows the plain drawn style.");
            }
            finally
            {
                if (!going)
                {
                    PictureArrays.Return(px);
                    Close(part); // the pair was dropped
                }
            }
        }

        /// <summary>Makes a part's picture from its renders on a worker; the last part puts them all together.</summary>
        private static void PutTogether(Part part)
        {
            RenderPair pair = part.Pair;
            Workers.Run(() =>
            {
                try
                {
                    if (pair.Failed)
                        return; // dropped meanwhile
                    BigArray<Color32>[] renders = part.Renders;
                    BigArray<Color32> lit = renders[(int)Layer.Lit], litGround = renders[(int)Layer.LitGround], made;
                    int count = part.Area.width * part.Area.height;
                    float metres = pair.World.width / pair.Width;
                    if (part.LavaOnly)
                    {
                        SceneImage.Cutout(lit, litGround, litGround);
                        made = litGround;
                    }
                    else
                        made = SceneImage.Separate(renders[(int)Layer.Flat], renders[(int)Layer.FlatGround], renders[(int)Layer.Objects], lit, litGround,
                                                   count, part.Area.width, ShadowReach(metres), Mathf.CeilToInt(LeastShadow / (metres * metres)));
                    for (int k = 0; k < renders.Length; k++)
                    {
                        if (renders[k] != made)
                            PictureArrays.Return(renders[k]);
                        renders[k] = null;
                    }
                    pair.Add(part.LavaOnly ? RenderPiece.Lava : part.Cut < 0 ? RenderPiece.Whole : RenderPiece.UnderRoof, made,
                             into => part.Roofs.Blend(part.Cut, pair.World, pair.Width, pair.Height, part.Area, made, into));
                }
                catch (Exception e)
                {
                    pair.Fail("it could not be put together");
                    Plugin.Log?.LogWarning($"An overhead render could not be put together ({e.GetType().Name}: {e.Message}).");
                }
                finally
                {
                    Close(part);
                    if (pair.Done || pair.Failed)
                        PictureArrays.Trim();
                }
            });
        }

        /// <summary>Half the width, in pixels, of the thinnest shadow kept.</summary>
        internal static int ShadowReach(float metresPerPixel) => Mathf.Clamp(Mathf.FloorToInt(ThinnestShadow * 0.5f / metresPerPixel), 1, 8);

        private static void Drop(RenderPair pair, string why = null)
        {
            pair.Fail(why);
            InFlight.Remove(pair);
        }
    }

    /// <summary>What a landing readback does (see <see cref="SceneRender.OnLanded"/>).</summary>
    internal enum Readback { Ignore, Drop, Error, Use }
}
