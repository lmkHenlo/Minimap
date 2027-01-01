using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Minimap
{
    /// <summary>One render from straight above: of what, from where and how lit.</summary>
    internal struct OverheadShot
    {
        internal Rect World;
        /// <summary>Everything above this height is left out (not a number: nothing is).</summary>
        internal float CutAt;
        /// <summary>Only what is above this height is shown (not a number: everything is).</summary>
        internal float OnlyAbove;
        internal bool Shadows;
        /// <summary>The layers shown.</summary>
        internal int Mask;
        internal Color Background;
    }

    /// <summary>
    /// The hidden orthographic camera that looks straight down, north up, and the fixed light it uses. Only draws pictures
    /// on this machine: every render setting touched is put back in the same call.
    /// </summary>
    internal static class OverheadCamera
    {
        /// <summary>How far above the cup the camera is.</summary>
        internal const float Height = 300f;
        private const float Near = 1f, Far = 1000f;

        private static GameObject _object;
        private static Camera _camera;
        private static UniversalAdditionalCameraData _extra;

        /// <summary>Whether this device can render into the texture on request.</summary>
        internal static bool Supported(RenderTexture target)
        {
            Make();
            return RenderPipeline.SupportsRenderRequest(_camera, new RenderPipeline.StandardRequest { destination = target });
        }

        /// <summary>Renders it, framing the world rect exactly.</summary>
        internal static void Render(in OverheadShot shot, RenderTexture target)
        {
            Make();
            // Lowered to the cut rather than clipped there: the game's shaders work out fog from the near plane, and a far
            // one paints everything in the fog's colour.
            float y = HoleContext.Cup.y + Height;
            if (!float.IsNaN(shot.CutAt))
                y = Mathf.Min(y, shot.CutAt + Near);
            _camera.nearClipPlane = Near;
            _camera.farClipPlane = float.IsNaN(shot.OnlyAbove) ? Far : Mathf.Max(Near + 0.01f, y - shot.OnlyAbove);
            _camera.orthographicSize = shot.World.height * 0.5f;
            _camera.aspect = shot.World.width / shot.World.height;
            _camera.cullingMask = shot.Mask;
            _camera.backgroundColor = shot.Background;
            _extra.renderShadows = shot.Shadows;
            _object.transform.SetPositionAndRotation(new Vector3(shot.World.center.x, y, shot.World.center.y), Quaternion.Euler(90f, 0f, 0f));
            RenderPipeline.SubmitRenderRequest(_camera, new RenderPipeline.StandardRequest { destination = target });
        }

        /// <summary>The camera is made once and reused.</summary>
        private static void Make()
        {
            if (_camera != null)
                return;
            if (_object != null)
                UnityEngine.Object.Destroy(_object);
            _object = new GameObject("Minimap overhead camera") { hideFlags = HideFlags.HideAndDontSave };
            _camera = _object.AddComponent<Camera>();
            _camera.enabled = false;
            _camera.orthographic = true;
            _camera.allowHDR = false;
            _camera.allowMSAA = false;
            // Baked occlusion is made for cameras inside the hole, not above it or just under a roof.
            _camera.useOcclusionCulling = false;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _extra = _camera.GetUniversalAdditionalCameraData();
            _extra.renderPostProcessing = false;
            _extra.antialiasing = AntialiasingMode.None;
        }

        internal static void Destroy()
        {
            if (_object != null)
                UnityEngine.Object.Destroy(_object);
            _object = null;
            _camera = null;
            _extra = null;
        }

        internal static RenderTexture NewTarget(int w, int h)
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

        internal static void Release(RenderTexture rt)
        {
            if (rt == null)
                return;
            rt.Release();
            UnityEngine.Object.Destroy(rt);
        }

        /// <summary>
        /// A fixed afternoon light from the north-west, full detail models and no fog, put back on dispose. At less than full
        /// <c>strength</c> on holes so bright (snow) that the view would be washed out.
        /// </summary>
        internal sealed class FixedLight : IDisposable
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

            internal FixedLight(float strength)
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
                    RenderSettings.ambientLight = Dimmed(new Color(0.62f, 0.64f, 0.68f), strength);
                    QualitySettings.lodBias = 1000f;
                    QualitySettings.maximumLODLevel = 0;
                    if (_urp != null)
                        _urp.shadowDistance = 1500f;
                    if (_sun != null)
                    {
                        _sun.enabled = true;
                        _sun.transform.rotation = Quaternion.Euler(55f, 135f, 0f); // from the north-west, toward the south-east
                        _sun.color = new Color(1f, 0.97f, 0.92f);
                        _sun.intensity = 1.1f * strength;
                    }
                }
                catch
                {
                    Dispose(); // a using block doesn't dispose when the constructor throws
                    throw;
                }
            }

            /// <summary>An ambient colour is set as it looks on screen, so the light in it is dimmed where light adds up.</summary>
            private static Color Dimmed(Color c, float strength) => strength >= 1f ? c : (c.linear * strength).gamma;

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
}
