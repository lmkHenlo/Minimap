using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace HenlosMinimap
{
    /// <summary>
    /// Puts a map on the GPU a few MB per frame instead of all at once (a 25-36 MB upload cost one 8-14 ms frame).
    /// The map lives in a GPU-only RenderTexture with mipmaps; bands (<see cref="UploadPlan"/>) are written into small
    /// staging textures and copied in with <see cref="Graphics.CopyTexture"/>. Main thread only.
    /// </summary>
    internal sealed class MapUploader
    {
        internal const long BudgetBytes = 4L << 20;

        private readonly Queue<UploadBand> _queue = new Queue<UploadBand>();
        private readonly List<Staging> _staging = new List<Staging>();
        private Color32[] _pixels;
        private Color32[][] _mips;
        private int _width, _height;
        private RenderTexture _target;
        private bool _intoShown;

        private sealed class Staging
        {
            internal Texture2D Texture;
            internal Color32[] Data;
            internal int LastFrame = -10;
        }

        /// <summary>False when the graphics API can't copy regions into a RenderTexture, or once anything here failed.</summary>
        internal static bool Usable { get; private set; } = Supported();

        internal bool Busy => _queue.Count > 0;
        /// <summary>The texture being filled; set once it holds the whole map (or the changed bands, into the shown one).</summary>
        internal RenderTexture Target => _target;
        internal bool IntoShown => _intoShown;

        private static bool Supported()
        {
            try
            {
                CopyTextureSupport s = SystemInfo.copyTextureSupport;
                return (s & CopyTextureSupport.Basic) != 0 && (s & CopyTextureSupport.DifferentTypes) != 0 &&
                       (s & CopyTextureSupport.TextureToRT) != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Starts uploading a map. With <paramref name="into"/> (the shown texture, same size) and changed blocks,
        /// only those bands are copied into it; otherwise a new texture is filled with everything.
        /// </summary>
        internal void Begin(Color32[] pixels, Color32[][] mips, int width, int height, RenderTexture into, bool[] dirty)
        {
            Cancel();
            _pixels = pixels;
            _mips = mips;
            _width = width;
            _height = height;
            bool reuse = into != null && ReuseShown(into.IsCreated(), into.width, into.height, into.mipmapCount, width, height);
            _intoShown = reuse;
            _target = reuse ? into : NewTarget(width, height);
            foreach (UploadBand b in UploadPlan.Bands(width, height, reuse ? dirty : null))
                _queue.Enqueue(b);
            _frames = 0;
            _worstMs = 0;
            _report = !reuse || dirty == null; // whole maps only, not each lava step
        }

        /// <summary>
        /// Whether a map of this size can be written straight into the shown texture: same size and levels, and the
        /// texture still exists. Then no second, equally big texture is made (a full re-upload overwrites the shown
        /// map band by band: on the same hole only the water differs, so the few frames of mixing don't show).
        /// </summary>
        internal static bool ReuseShown(bool created, int shownWidth, int shownHeight, int shownLevels, int width, int height) =>
            created && shownWidth == width && shownHeight == height && shownLevels == UploadPlan.Levels(width, height);

        private int _frames;
        private double _worstMs;
        private bool _report;

        /// <summary>Copies this frame's bands. Returns false (and gives up for good) if Unity refuses something.</summary>
        internal bool Step()
        {
            if (_queue.Count == 0)
                return true;
            try
            {
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (UploadBand b in UploadPlan.Take(_queue, BudgetBytes))
                    Copy(b);
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                _frames++;
                _worstMs = Math.Max(_worstMs, ms);
                if (_queue.Count == 0 && _report)
                    Plugin.Log.LogInfo($"Map uploaded ({_width}x{_height}) in {_frames} frames, {_worstMs:0.0} ms at most in one.");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Uploading the map in pieces failed ({e.Message}); uploading it whole from now on.");
                Usable = false;
                Cancel();
                return false;
            }
        }

        /// <summary>Drops the upload; a new texture that never got shown is freed.</summary>
        internal void Cancel()
        {
            _queue.Clear();
            if (_target != null && !_intoShown && _target != MapBuilder.Current)
                UnityEngine.Object.Destroy(_target);
            _target = null;
            _intoShown = false;
            _pixels = null;
            _mips = null;
        }

        /// <summary>Hands over the filled texture (the caller now owns it).</summary>
        internal RenderTexture TakeFinished()
        {
            RenderTexture t = _target;
            _target = null;
            _intoShown = false;
            _pixels = null;
            _mips = null;
            return t;
        }

        private static RenderTexture NewTarget(int width, int height)
        {
            var desc = new RenderTextureDescriptor(width, height, GraphicsFormat.R8G8B8A8_SRGB, 0)
            {
                useMipMap = true,
                autoGenerateMips = false,
                mipCount = UploadPlan.Levels(width, height),
                msaaSamples = 1,
            };
            var rt = new RenderTexture(desc)
            {
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 1,
                mipMapBias = -0.25f,
                hideFlags = HideFlags.HideAndDontSave,
                name = "Henlo's Minimap map",
            };
            rt.Create();
            return rt;
        }

        private void Copy(UploadBand b)
        {
            Color32[] src = b.Level == 0 ? _pixels : _mips[b.Level - 1];
            int lw = UploadPlan.LevelSize(_width, b.Level);
            Staging s = StagingFor(b.Width, b.Height);
            int sw = s.Texture.width;
            for (int y = 0; y < b.Height; y++)
                Array.Copy(src, (b.Y + y) * lw + b.X, s.Data, y * sw, b.Width);
            s.Texture.SetPixelData(s.Data, 0);
            s.Texture.Apply(false, false);
            Graphics.CopyTexture(s.Texture, 0, 0, 0, 0, b.Width, b.Height, _target, 0, b.Level, b.X, b.Y);
        }

        /// <summary>
        /// A staging texture at least this big that no copy has used in the last two frames (the render thread may
        /// still be reading one from the frame before). Widths are rounded up to 64 so a few sizes serve every band.
        /// </summary>
        private Staging StagingFor(int width, int height)
        {
            int w = (width + 63) & ~63, h = Math.Max(1, height);
            int frame = Time.frameCount;
            foreach (Staging s in _staging)
                if (s.Texture != null && s.Texture.width == w && s.Texture.height == h && s.LastFrame < frame - 2)
                {
                    s.LastFrame = frame;
                    return s;
                }
            if (_staging.Count > 48)
                for (int i = _staging.Count - 1; i >= 0; i--)
                    if (_staging[i].LastFrame < frame - 300) // unused for ~5 s: another hole's width
                    {
                        if (_staging[i].Texture != null)
                            UnityEngine.Object.Destroy(_staging[i].Texture);
                        _staging.RemoveAt(i);
                    }
            var made = new Staging
            {
                Texture = new Texture2D(w, h, GraphicsFormat.R8G8B8A8_SRGB, TextureCreationFlags.None) { hideFlags = HideFlags.HideAndDontSave },
                Data = new Color32[w * h],
                LastFrame = frame,
            };
            _staging.Add(made);
            return made;
        }

        /// <summary>Frees the staging textures (on leaving a hole; they are remade as needed).</summary>
        internal void ReleaseStaging()
        {
            foreach (Staging s in _staging)
                if (s.Texture != null)
                    UnityEngine.Object.Destroy(s.Texture);
            _staging.Clear();
        }
    }
}
