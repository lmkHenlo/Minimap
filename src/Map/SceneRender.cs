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
        private static bool _broken;
        private static int _readbackErrors;
        /// <summary>Whether this graphics device reads textures back without stalling: 0 not asked yet, 1 yes, 2 no.</summary>
        private static int _asyncReadback;

        /// <summary>Readback errors in a session that turn the renders off; fewer only drop their pairs.</summary>
        internal const int MaxReadbackErrors = 3;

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
        internal static RenderPair Request(Rect world, int w, int h, int generation, int waterKey)
        {
            var pair = new RenderPair(world, w, h, generation, waterKey);
            if (!Works || w <= 0 || h <= 0 || world.width <= 0f || world.height <= 0f)
            {
                pair.Fail();
                return pair;
            }
            return Queue.Add(pair);
        }

        /// <summary>Submits the next waiting pair, if any (called once per frame from Plugin.Update).</summary>
        internal static void Tick()
        {
            if (Queue.Count == 0)
                return;
            if (!Works)
            {
                Queue.Clear();
                return;
            }
            RenderPair pair = Queue.Next(HoleContext.Generation);
            if (pair == null)
                return;
            try
            {
                Submit(pair);
            }
            catch (Exception e)
            {
                pair.Fail();
                Disable($"Overhead renders failed ({e.GetType().Name}: {e.Message}), so the map shows the plain drawn style.");
            }
        }

        /// <summary>Drops waiting renders and any still being read back (on hole change or when the map is replaced).</summary>
        internal static void Clear()
        {
            Queue.Clear();
            foreach (RenderPair pair in InFlight)
                pair.Fail();
            InFlight.Clear();
        }

        /// <summary>Drops everything and destroys the camera (when the plugin is unloaded). Readbacks still landing release their own textures.</summary>
        internal static void Shutdown()
        {
            Clear();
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

        private static void Submit(RenderPair pair)
        {
            CoverMasks cover = CoverLayers.Current;
            int objects = cover.Foliage | cover.Solid | cover.Raised;
            SceneExclusions? ex = SceneLayers.ReadGame();
            if (ex == null)
            {
                pair.Fail(); // the game isn't loaded: not a failure of the renders
                return;
            }
            Camera main = Camera.main;
            int with = SceneLayers.StaticMask(main != null ? main.cullingMask : ~0, ex.Value);
            int without = with & ~objects;

            Camera cam = CameraFor(pair.World);
            RenderTexture withRt = null, withoutRt = null;
            try
            {
                withRt = NewTarget(pair.Width, pair.Height);
                if (!RenderPipeline.SupportsRenderRequest(cam, new RenderPipeline.StandardRequest { destination = withRt }))
                {
                    pair.Fail();
                    Disable("Overhead renders aren't supported here, so the map shows the plain drawn style.");
                    return;
                }
                withoutRt = NewTarget(pair.Width, pair.Height);
                // Both in the same frame under the same light, so animated shaders can't show up as a difference.
                using (new FixedLight())
                {
                    Render(cam, with, withRt);
                    Render(cam, without, withoutRt);
                }
                InFlight.Add(pair);
                // Handed over one at a time: once a readback is started its callback owns the texture.
                Read(pair, withRt, true);
                withRt = null;
                Read(pair, withoutRt, false);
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
        private static void Read(RenderPair pair, RenderTexture rt, bool with) =>
            AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, request => Landed(pair, rt, with, request));

        /// <summary>
        /// A layer's readback has landed (on the main thread). The time spent here is added to the pair, so the
        /// once-per-hole render log line shows the main thread's share.
        /// </summary>
        private static void Landed(RenderPair pair, RenderTexture rt, bool with, AsyncGPUReadbackRequest request)
        {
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
                switch (OnLanded(failed, stale, error, length, pair.Width * pair.Height))
                {
                    case Readback.Ignore:
                        InFlight.Remove(pair); // cleared, replaced or abandoned while in flight: never copied or shown
                        return;
                    case Readback.Drop:
                        Drop(pair);
                        return;
                    case Readback.Error:
                        Drop(pair);
                        _readbackErrors++;
                        if (ReadbackErrorDisables(_readbackErrors))
                            Disable($"Overhead renders couldn't be read back ({_readbackErrors} times), so the map shows the plain drawn style.");
                        else
                            Plugin.Log?.LogInfo("An overhead render couldn't be read back; it is dropped and asked for again.");
                        return;
                    case Readback.WrongSize:
                        Drop(pair);
                        Disable($"An overhead render came back the wrong size ({length} pixels for {pair.Width} x {pair.Height}), so the map shows the plain drawn style.");
                        return;
                }
                var px = new Color32[pair.Width * pair.Height];
                data.CopyTo(px);
                if (with)
                    pair.With = px;
                else
                    pair.Without = px;
                if (pair.With != null && pair.Without != null)
                {
                    pair.Done = true;
                    InFlight.Remove(pair);
                }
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

        private static void Drop(RenderPair pair)
        {
            pair.Fail();
            InFlight.Remove(pair);
        }

        private static void Release(RenderTexture rt)
        {
            if (rt == null)
                return;
            rt.Release();
            UnityEngine.Object.Destroy(rt);
        }

        /// <summary>The hidden camera, made once and reused, placed straight above the rect's centre and framing it exactly. North is up.</summary>
        private static Camera CameraFor(Rect b)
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
                _camera.clearFlags = CameraClearFlags.SolidColor;
                UniversalAdditionalCameraData extra = _camera.GetUniversalAdditionalCameraData();
                extra.renderPostProcessing = false;
                extra.antialiasing = AntialiasingMode.None;
                extra.renderShadows = true;
            }
            _camera.orthographicSize = b.height * 0.5f;
            _camera.aspect = b.width / b.height;
            _cameraObject.transform.SetPositionAndRotation(new Vector3(b.center.x, HoleContext.Cup.y + 300f, b.center.y),
                Quaternion.Euler(90f, 0f, 0f));
            return _camera;
        }

        /// <summary>A fixed afternoon light from the north-west, full detail models and no fog, put back on dispose.</summary>
        private sealed class FixedLight : IDisposable
        {
            private readonly bool _fog = RenderSettings.fog;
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
                    RenderSettings.fog = false;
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
