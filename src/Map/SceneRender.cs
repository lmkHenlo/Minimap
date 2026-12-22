using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Minimap
{
    /// <summary>
    /// Renders world rects from straight above with a hidden orthographic camera under a fixed light, twice in one
    /// frame (the scenery with and without the trees and structures), and reads both pictures back without stalling
    /// the frame. At most one pair per frame, only when asked (never every frame). Only draws pictures on this
    /// machine: every render setting touched is put back in the same call. If rendering can't work here (or reading
    /// renders back fails again and again) it says so once and stays off for the session; callers then show the plain
    /// drawn map. A single failed readback only drops that pair.
    /// </summary>
    internal static class SceneRender
    {
        private static readonly Color Background = new Color(0.08f, 0.10f, 0.12f, 1f);
        private static readonly RenderQueue Queue = new RenderQueue();
        private static readonly List<RenderPair> InFlight = new List<RenderPair>();
        private static GameObject _cameraObject;
        private static Camera _camera;
        private static UniversalAdditionalCameraData _cameraExtra;
        /// <summary>The scan of the current hole's roofs, made before its first render.</summary>
        private static RoofScan _roofs;
        /// <summary>The pair being rendered, a part a frame, and what is left of it.</summary>
        private static RenderPair _current;
        private static readonly Queue<Part> Parts = new Queue<Part>();
        private static bool _broken;
        private static int _readbackErrors;
        /// <summary>Whether this graphics device reads textures back without stalling: 0 not asked yet, 1 yes, 2 no.</summary>
        private static int _asyncReadback;

        /// <summary>Readback errors in a session that turn the renders off; fewer only drop their pairs.</summary>
        internal const int MaxReadbackErrors = 3;
        /// <summary>How far above the cup the camera is.</summary>
        private const float CameraHeight = 300f;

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
        /// What a landing readback does: nothing for a pair already failed, replaced or abandoned (not even the copy); drop
        /// a pair for an earlier hole; count an error; turn renders off for the wrong size; else copy the pixels.
        /// </summary>
        internal static Readback OnLanded(bool failed, bool stale, bool hasError, int length, int expected)
        {
            if (failed)
                return Readback.Ignore;
            if (stale)
                return Readback.Drop;
            if (hasError)
                return Readback.Error;
            return length == expected ? Readback.Copy : Readback.WrongSize;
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
        /// Renders the next part of the pair being made, else starts the next waiting one (called once per frame from
        /// Plugin.Update). The hole's roofs are found first, a little a frame, the first time a render is wanted.
        /// </summary>
        internal static void Tick()
        {
            for (int k = InFlight.Count - 1; k >= 0; k--)
                if (InFlight[k].Done || InFlight[k].Failed)
                    InFlight.RemoveAt(k);
            if (_current != null && (_current.Failed || _current.Generation != HoleContext.Generation))
                StopCurrent();
            if (_current == null && Queue.Count == 0)
                return;
            if (!Works)
            {
                StopCurrent();
                Queue.Clear();
                return;
            }
            try
            {
                if (_current == null)
                {
                    if (!RoofsReady())
                        return;
                    _current = Queue.Next(HoleContext.Generation);
                    if (_current == null)
                        return;
                    MakeParts(_current);
                }
                Submit(Parts.Dequeue());
                if (Parts.Count == 0)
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
            Parts.Clear();
        }

        /// <summary>One render (with and without the objects) of a pair: all of it, the part under some roofs, or the lava alone.</summary>
        private sealed class Part
        {
            internal readonly RenderPair Pair;
            /// <summary>The cut this part shows (an index into the roofs' heights), or -1.</summary>
            internal readonly int Cut;
            internal readonly RoofMap Roofs;
            internal readonly bool LavaOnly;
            /// <summary>The part of the pair's picture it covers.</summary>
            internal readonly RectInt Area;
            internal Color32[] With, Without;

            /// <summary>That part's place in the world.</summary>
            internal Rect World
            {
                get
                {
                    float x = Pair.World.width / Pair.Width, y = Pair.World.height / Pair.Height;
                    return new Rect(Pair.World.xMin + Area.x * x, Pair.World.yMin + Area.y * y, Area.width * x, Area.height * y);
                }
            }

            internal Part(RenderPair pair, int cut = -1, RoofMap roofs = null, bool lavaOnly = false)
            {
                Area = cut < 0 ? new RectInt(0, 0, pair.Width, pair.Height) : roofs.PixelArea(cut, pair.World, pair.Width, pair.Height);
                Pair = pair;
                Cut = cut;
                Roofs = roofs;
                LavaOnly = lavaOnly;
            }
        }

        private static void MakeParts(RenderPair pair)
        {
            Parts.Clear();
            Parts.Enqueue(new Part(pair));
            RoofMap roofs = _roofs?.Roofs;
            if (roofs != null)
                foreach (int k in roofs.UsedIn(pair.World))
                {
                    var part = new Part(pair, k, roofs);
                    if (part.Area.width > 0 && part.Area.height > 0)
                        Parts.Enqueue(part);
                }
            if (pair.Dry && !pair.SkipLava)
                Parts.Enqueue(new Part(pair, lavaOnly: true));
            pair.PartsLeft = Parts.Count;
        }

        /// <summary>Whether this hole's roofs are known; steps the search for them until they are.</summary>
        private static bool RoofsReady()
        {
            int generation = HoleContext.Generation;
            if (_roofs == null || _roofs.Generation != generation)
            {
                _roofs?.Cancel();
                _roofs = null;
                CoverMasks cover = CoverLayers.Current;
                var ground = new List<Vector3> { HoleContext.Cup };
                if (HoleContext.Tee.HasValue)
                    ground.Add(HoleContext.Tee.Value);
                _roofs = new RoofScan(generation, HoleContext.BoundsWorld, cover.Solid, cover.Raised, SceneLayers.TerrainMask(),
                                      HoleContext.Cup.y + CameraHeight - 1f, ground, HoleContext.WaterHeight, HoleContext.Polygons);
            }
            if (_roofs.Done)
                return true;
            _roofs.Step(Mathf.Max(0.5f, Settings.MapBudgetMs.Value));
            if (!_roofs.Done)
                return false;
            if (_roofs.Error != null)
                Plugin.Log?.LogWarning($"Roofs and overhangs could not be looked for on {HoleContext.SceneName}, so they may hide what is below them ({_roofs.Error.GetType().Name}: {_roofs.Error.Message}).");
            else
                Plugin.Log?.LogInfo(RoofLine(HoleContext.SceneName, _roofs.Roofs, _roofs.Seconds));
            return true;
        }

        /// <summary>The ground of this hole as the roofs' grid has it, or null when that isn't known (yet).</summary>
        internal static GroundGrid Ground(int generation) => _roofs != null && _roofs.Generation == generation ? _roofs.Ground : null;

        /// <summary>The once-per-hole log line about roofs.</summary>
        internal static string RoofLine(string scene, RoofMap roofs, double seconds)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            if (roofs == null)
                return string.Format(culture, "No roofs to look under on {0} ({1:0.0} s).", scene, seconds);
            int cells = 0;
            foreach (byte c in roofs.Cut)
                if (c != 0) cells++;
            return string.Format(culture, "Looking under the roofs on {0}: {1:0}% of the map, cut at {2} m ({3:0.0} s).",
                                 scene, 100.0 * cells / roofs.Cut.Length,
                                 string.Join(", ", Array.ConvertAll(roofs.Heights, m => m.ToString("0", culture))), seconds);
        }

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
            }
        }

        /// <summary>Drops everything and destroys the camera (when the plugin is unloaded). Readbacks still landing release their own textures.</summary>
        internal static void Shutdown()
        {
            Clear();
            _roofs?.Cancel();
            _roofs = null;
            if (_cameraObject != null)
                UnityEngine.Object.Destroy(_cameraObject);
            _cameraObject = null;
            _camera = null;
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

        private static void Submit(Part part)
        {
            RenderPair pair = part.Pair;
            CoverMasks cover = CoverLayers.Current;
            int objects = cover.Foliage | cover.Solid | cover.Raised;
            SceneExclusions? ex = SceneLayers.ReadGame();
            if (ex == null)
            {
                StopCurrent("the game's layers aren't known yet"); // not a failure of the renders
                return;
            }
            Camera main = Camera.main;
            int with = SceneLayers.StaticMask(main != null ? main.cullingMask : ~0, ex.Value);
            int without = with & ~objects;
            int lavaLayer = -1;
            if (pair.Dry)
            {
                lavaLayer = LavaSurface.SpareLayer(LayerMask.LayerToName);
                if (lavaLayer < 0)
                {
                    StopCurrent("the game leaves no layer free");
                    return;
                }
                with = part.LavaOnly ? 1 << lavaLayer : with & ~(1 << lavaLayer);
                without = part.LavaOnly ? 0 : without & ~(1 << lavaLayer);
            }

            Camera cam = CameraFor(part.World, part.Cut < 0 ? float.NaN : part.Roofs.Heights[part.Cut]);
            RenderTexture withRt = null, withoutRt = null;
            try
            {
                withRt = NewTarget(part.Area.width, part.Area.height);
                if (!RenderPipeline.SupportsRenderRequest(cam, new RenderPipeline.StandardRequest { destination = withRt }))
                {
                    StopCurrent();
                    Disable("Overhead renders aren't supported here, so the map shows the plain drawn style.");
                    return;
                }
                withoutRt = NewTarget(part.Area.width, part.Area.height);
                // Both in the same frame under the same light, so animated shaders can't show up as a difference.
                using (new FixedLight())
                using (lavaLayer < 0 ? null : new LavaSurface.OnLayer(lavaLayer))
                {
                    Render(cam, with, withRt);
                    Render(cam, without, withoutRt);
                }
                if (!InFlight.Contains(pair))
                    InFlight.Add(pair);
                // Handed over one at a time: once a readback is started its callback owns the texture.
                Read(part, withRt, true);
                withRt = null;
                Read(part, withoutRt, false);
                withoutRt = null;
            }
            finally
            {
                // Whatever wasn't handed to a readback (something threw first) is released here.
                Release(withRt);
                Release(withoutRt);
            }
        }

        private static RenderTexture NewTarget(int w, int h)
        {
            var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 };
            var rt = new RenderTexture(desc) { hideFlags = HideFlags.HideAndDontSave };
            bool made = false;
            try
            {
                made = rt.Create();
            }
            finally
            {
                if (!made)
                    Release(rt);
            }
            if (!made)
                throw new InvalidOperationException($"couldn't make a {w} x {h} render texture");
            return rt;
        }

        private static void Render(Camera cam, int mask, RenderTexture target)
        {
            cam.cullingMask = mask;
            cam.backgroundColor = Background;
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = target });
        }

        /// <summary>Starts the readback of one layer; once started, the texture is released when it lands, whatever happens.</summary>
        private static void Read(Part part, RenderTexture rt, bool with) =>
            AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, request => Landed(part, rt, with, request));

        /// <summary>
        /// A layer's readback has landed (on the main thread). The time spent here is added to the pair, so the
        /// once-per-hole render log line shows the main thread's share.
        /// </summary>
        private static void Landed(Part part, RenderTexture rt, bool with, AsyncGPUReadbackRequest request)
        {
            RenderPair pair = part.Pair;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                bool failed = pair.Failed, stale = pair.Generation != HoleContext.Generation;
                bool error = !failed && !stale && request.hasError;
                NativeArray<Color32> data = default;
                int length = 0;
                if (!failed && !stale && !error)
                {
                    data = request.GetData<Color32>();
                    length = data.Length;
                }
                int expected = part.Area.width * part.Area.height;
                switch (OnLanded(failed, stale, error, length, expected))
                {
                    case Readback.Ignore:
                        InFlight.Remove(pair); // cleared, replaced or abandoned while in flight: never copied or shown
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
                    case Readback.WrongSize:
                        Drop(pair);
                        Disable($"An overhead render came back the wrong size ({length} pixels for {part.Area.width} x {part.Area.height}), so the map shows the plain drawn style.");
                        return;
                }
                // Parts of a whole-hole picture use arrays of its full size, so that they can be used again.
                int whole = pair.Width * pair.Height;
                Color32[] px = PictureArrays.Rent(whole >= PictureArrays.Smallest ? whole : expected);
                NativeArray<Color32>.Copy(data, px, expected);
                if (with)
                    part.With = px;
                else
                    part.Without = px;
                if (part.With == null || part.Without == null)
                    return;
                if (part.Cut < 0 && !part.LavaOnly)
                {
                    // The first part to land: the others are put into its pictures.
                    pair.SetFirst(part.With, part.Without);
                    PartDone(pair);
                }
                else
                    pair.OnceFirstLanded(() => PutTogether(part, pair.With, pair.Without));
            }
            catch (Exception e)
            {
                Drop(pair);
                Disable($"Overhead renders failed ({e.GetType().Name}: {e.Message}), so the map shows the plain drawn style.");
            }
            finally
            {
                Release(rt);
                pair.AddReadbackMs((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            }
        }

        /// <summary>Puts a landed part into its pair's pictures on a worker (each part has its own pixels, so they can't clash).</summary>
        private static void PutTogether(Part part, Color32[] with, Color32[] without)
        {
            RenderPair pair = part.Pair;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (part.LavaOnly)
                    {
                        SceneImage.Cutout(part.With, part.Without, part.Without);
                        pair.Lava = part.Without;
                        PictureArrays.Return(part.With);
                    }
                    else
                    {
                        part.Roofs.Blend(part.Cut, pair.World, pair.Width, pair.Height, part.Area, part.With, with);
                        part.Roofs.Blend(part.Cut, pair.World, pair.Width, pair.Height, part.Area, part.Without, without);
                        PictureArrays.Return(part.With);
                        PictureArrays.Return(part.Without);
                    }
                    PartDone(pair);
                }
                catch (Exception e)
                {
                    pair.Fail("it could not be put together");
                    Plugin.Log?.LogWarning($"An overhead render could not be put together ({e.GetType().Name}: {e.Message}).");
                }
            });
        }

        /// <summary>Counts a finished part; the last one makes the pair done (unless it was dropped meanwhile). Any thread.</summary>
        internal static void PartDone(RenderPair pair)
        {
            if (System.Threading.Interlocked.Decrement(ref pair.PartsLeft) <= 0 && !pair.Failed)
                pair.Done = true;
        }

        private static void Drop(RenderPair pair, string why = null)
        {
            pair.Fail(why);
            InFlight.Remove(pair);
        }

        private static void Release(RenderTexture rt)
        {
            if (rt == null)
                return;
            rt.Release();
            UnityEngine.Object.Destroy(rt);
        }

        /// <summary>The hidden camera, made once and reused, placed straight above the rect's centre and framing it exactly. North is
        /// up. Everything above <paramref name="cutAt"/> (if given) is left out, its shadows too.</summary>
        private static Camera CameraFor(Rect b, float cutAt = float.NaN)
        {
            if (_camera == null)
            {
                if (_cameraObject != null)
                    UnityEngine.Object.Destroy(_cameraObject);
                _cameraObject = new GameObject("Minimap overhead camera") { hideFlags = HideFlags.HideAndDontSave };
                _camera = _cameraObject.AddComponent<Camera>();
                _camera.enabled = false;
                _camera.orthographic = true;
                _camera.nearClipPlane = 1f;
                _camera.farClipPlane = 1000f;
                _camera.allowHDR = false;
                _camera.allowMSAA = false;
                // Baked occlusion is made for cameras inside the hole, not above it or just under a roof.
                _camera.useOcclusionCulling = false;
                _camera.clearFlags = CameraClearFlags.SolidColor;
                UniversalAdditionalCameraData extra = _camera.GetUniversalAdditionalCameraData();
                extra.renderPostProcessing = false;
                extra.antialiasing = AntialiasingMode.None;
                _cameraExtra = extra;
            }
            bool cut = !float.IsNaN(cutAt);
            // Lowered to the cut rather than clipped there: the game's shaders work out fog from the near plane, and a far
            // one paints everything in the fog's colour.
            float cameraY = HoleContext.Cup.y + CameraHeight;
            if (cut)
                cameraY = Mathf.Min(cameraY, cutAt + _camera.nearClipPlane);
            _cameraExtra.renderShadows = !cut;
            _camera.orthographicSize = b.height * 0.5f;
            _camera.aspect = b.width / b.height;
            _cameraObject.transform.SetPositionAndRotation(new Vector3(b.center.x, cameraY, b.center.y),
                Quaternion.Euler(90f, 0f, 0f));
            return _camera;
        }

        /// <summary>A fixed afternoon light from the north-west, full detail models and no fog, put back on dispose.</summary>
        private sealed class FixedLight : IDisposable
        {
            /// <summary>The game's tint on ground the rising lava can reach (1 = shown), a hint for players in the scene.</summary>
            private static readonly int ShowLavaReach = Shader.PropertyToID("_showLavaMaxHeight");
            private readonly float _lavaReach = Shader.GetGlobalFloat(ShowLavaReach);
            private readonly bool _fog = RenderSettings.fog;
            private readonly float _fogStart = RenderSettings.fogStartDistance, _fogEnd = RenderSettings.fogEndDistance, _fogDensity = RenderSettings.fogDensity;
            private readonly AmbientMode _ambientMode = RenderSettings.ambientMode;
            private readonly Color _ambient = RenderSettings.ambientLight;
            private readonly float _lodBias = QualitySettings.lodBias;
            private readonly int _maxLod = QualitySettings.maximumLODLevel;
            private readonly UniversalRenderPipelineAsset _urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            private readonly float _shadowDistance;
            private readonly Light _sun = RenderSettings.sun;
            private readonly Quaternion _sunRotation;
            private readonly Color _sunColour;
            private readonly float _sunIntensity;
            private readonly bool _sunEnabled;

            internal FixedLight()
            {
                _shadowDistance = _urp != null ? _urp.shadowDistance : 0f;
                if (_sun != null)
                {
                    _sunRotation = _sun.transform.rotation;
                    _sunColour = _sun.color;
                    _sunIntensity = _sun.intensity;
                    _sunEnabled = _sun.enabled;
                }
                try
                {
                    // Some of the game's shaders add fog whether it is on or not, so its distances go out of reach too.
                    RenderSettings.fog = false;
                    RenderSettings.fogStartDistance = 1e6f;
                    RenderSettings.fogEndDistance = 2e6f;
                    RenderSettings.fogDensity = 0f;
                    Shader.SetGlobalFloat(ShowLavaReach, 0f);
                    RenderSettings.ambientMode = AmbientMode.Flat;
                    RenderSettings.ambientLight = new Color(0.62f, 0.64f, 0.68f);
                    QualitySettings.lodBias = 1000f;
                    QualitySettings.maximumLODLevel = 0;
                    if (_urp != null)
                        _urp.shadowDistance = 1500f;
                    if (_sun != null)
                    {
                        _sun.enabled = true;
                        _sun.transform.rotation = Quaternion.Euler(55f, 135f, 0f); // from the north-west, toward the south-east
                        _sun.color = new Color(1f, 0.97f, 0.92f);
                        _sun.intensity = 1.1f;
                    }
                }
                catch
                {
                    Dispose(); // a using block doesn't dispose when the constructor throws
                    throw;
                }
            }

            public void Dispose()
            {
                // The sun is put back in its own block, so a failure there or in the global settings can't skip the other.
                try
                {
                    RenderSettings.fog = _fog;
                    RenderSettings.fogStartDistance = _fogStart;
                    RenderSettings.fogEndDistance = _fogEnd;
                    RenderSettings.fogDensity = _fogDensity;
                    Shader.SetGlobalFloat(ShowLavaReach, _lavaReach);
                    RenderSettings.ambientMode = _ambientMode;
                    RenderSettings.ambientLight = _ambient;
                    QualitySettings.lodBias = _lodBias;
                    QualitySettings.maximumLODLevel = _maxLod;
                    if (_urp != null)
                        _urp.shadowDistance = _shadowDistance;
                }
                finally
                {
                    if (_sun != null)
                    {
                        _sun.transform.rotation = _sunRotation;
                        _sun.color = _sunColour;
                        _sun.intensity = _sunIntensity;
                        _sun.enabled = _sunEnabled;
                    }
                }
            }
        }
    }

    /// <summary>What a landing readback does (see <see cref="SceneRender.OnLanded"/>).</summary>
    internal enum Readback { Ignore, Drop, Error, WrongSize, Copy }
}
