using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Minimap
{
    /// <summary>What the uploads of maps have in common, and the kinds of them.</summary>
    internal static class MapUploader
    {
        /// <summary>False when the graphics API can't copy regions into a RenderTexture, or once anything here failed.</summary>
        internal static bool Usable { get; set; } = Supported();

        /// <summary>For a map's picture, 4 MB a frame.</summary>
        internal static PieceUploader<Color32> ForPictures() =>
            new PieceUploader<Color32>(GraphicsFormat.R8G8B8A8_SRGB, FilterMode.Trilinear, -0.25f, 1024, "Minimap map");

        /// <summary>For a <see cref="LavaDepth"/>, 2 MB a frame.</summary>
        internal static PieceUploader<ulong> ForDepth() =>
            new PieceUploader<ulong>(GraphicsFormat.R16G16B16A16_SFloat, FilterMode.Bilinear, 0f, 256, "Minimap lava depth");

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
        /// Whether a map of this size can be written straight into the shown texture: same size and levels, and the
        /// texture still exists. Then no second, equally big texture is made (a full re-upload overwrites the shown
        /// map band by band: on the same hole only the water differs, so the few frames of mixing don't show).
        /// </summary>
        internal static bool ReuseShown(bool created, int shownWidth, int shownHeight, int shownLevels, int width, int height) =>
            created && shownWidth == width && shownHeight == height && shownLevels == UploadPlan.Levels(width, height);

        /// <summary>A texture's own memory for one of its levels.</summary>
        internal static unsafe Span<T> PixelsOf<T>(Texture2D texture, int level) where T : unmanaged
        {
            NativeArray<T> pixels = texture.GetPixelData<T>(level);
            return new Span<T>(NativeArrayUnsafeUtility.GetUnsafePtr(pixels), pixels.Length);
        }

        /// <summary>Fills a level of a texture (the caller then applies it).</summary>
        internal static void Put<T>(Texture2D texture, int level, BigArray<T> from) where T : unmanaged
        {
            Span<T> pixels = PixelsOf<T>(texture, level);
            if (pixels.Length != from.Length)
                throw new ArgumentException("The pixels must fill the level.");
            from.Span.CopyTo(pixels);
            GC.KeepAlive(from);
        }
    }

    /// <summary>
    /// Puts a map on the GPU a few MB per frame instead of all at once (a 25-36 MB upload cost one 8-14 ms frame).
    /// The map lives in a GPU-only RenderTexture with mipmaps; bands (<see cref="UploadPlan"/>) are written into small
    /// staging textures and copied in with <see cref="Graphics.CopyTexture"/>. Main thread only.
    /// </summary>
    internal sealed class PieceUploader<T> where T : unmanaged
    {
        /// <summary>Each frame's bands are packed into one staging atlas this wide and at most <see cref="_mostRows"/> tall.</summary>
        private const int AtlasWidth = 1024;

        private readonly GraphicsFormat _format;
        private readonly FilterMode _filter;
        private readonly float _mipBias;
        private readonly int _mostRows;
        private readonly string _name;
        private readonly Queue<UploadBand> _queue = new Queue<UploadBand>();
        private readonly List<Staging> _staging = new List<Staging>();
        private BigArray<T> _pixels;
        private BigArray<T>[] _mips;
        private int _width, _height;
        private RenderTexture _target;
        private bool _intoShown;

        private sealed class Staging
        {
            internal Texture2D Texture;
            internal int LastFrame = -10;
        }

        /// <param name="format">How the card reads a <typeparamref name="T"/>.</param>
        /// <param name="mostRows">Rows of 1024 in a frame: 64, 256 or 1024.</param>
        internal PieceUploader(GraphicsFormat format, FilterMode filter, float mipBias, int mostRows, string name)
        {
            _format = format;
            _filter = filter;
            _mipBias = mipBias;
            _mostRows = mostRows;
            _name = name;
        }

        internal bool Busy => _queue.Count > 0;
        /// <summary>The texture being filled; set once it holds the whole map (or the changed bands, into the shown one).</summary>
        internal RenderTexture Target => _target;
        internal bool IntoShown => _intoShown;

        /// <summary>
        /// Starts uploading a map. With <paramref name="into"/> (the shown texture, same size) and changed blocks,
        /// only those bands are copied into it; otherwise a new texture is filled with everything.
        /// </summary>
        internal void Begin(BigArray<T> pixels, BigArray<T>[] mips, int width, int height, RenderTexture into, bool[] dirty, bool quiet = false)
        {
            Cancel();
            _pixels = pixels;
            _mips = mips;
            _width = width;
            _height = height;
            bool reuse = into != null && MapUploader.ReuseShown(into.IsCreated(), into.width, into.height, into.mipmapCount, width, height);
            _intoShown = reuse;
            _target = reuse ? into : NewTarget(width, height);
            foreach (UploadBand b in UploadPlan.Bands(width, height, reuse ? dirty : null))
                _queue.Enqueue(b);
            _frames = 0;
            _worstMs = 0;
            _report = !quiet && (!reuse || dirty == null); // whole maps only, not each lava step
        }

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
                CopyBatch(UploadPlan.TakePacked(_queue, AtlasWidth, _mostRows, out int rows), rows);
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                _frames++;
                _worstMs = Math.Max(_worstMs, ms);
                if (_queue.Count == 0 && _report)
                    Hitches.Log($"Map uploaded ({_width}x{_height}) in {_frames} frames, {_worstMs:0.0} ms at most in one ({_staging.Count} staging textures).");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Uploading the map in pieces failed ({e.Message}); uploading it whole from now on.");
                MapUploader.Usable = false;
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

        private RenderTexture NewTarget(int width, int height)
        {
            var desc = new RenderTextureDescriptor(width, height, _format, 0)
            {
                useMipMap = true,
                autoGenerateMips = false,
                mipCount = UploadPlan.Levels(width, height),
                msaaSamples = 1,
            };
            var rt = new RenderTexture(desc)
            {
                filterMode = _filter,
                wrapMode = TextureWrapMode.Clamp,
                anisoLevel = 1,
                mipMapBias = _mipBias,
                hideFlags = HideFlags.HideAndDontSave,
                name = _name,
            };
            rt.Create();
            return rt;
        }

        /// <summary>Fills one staging atlas with this frame's pieces, uploads it once, and copies each piece into place.</summary>
        private void CopyBatch(List<UploadPiece> pieces, int rows)
        {
            if (pieces.Count == 0)
                return;
            Staging s = AtlasFor(UploadPlan.AtlasRows(rows));
            // Straight into the texture's own memory: nothing is made for it.
            Span<T> atlas = MapUploader.PixelsOf<T>(s.Texture, 0);
            foreach (UploadPiece p in pieces)
            {
                UploadBand b = p.Band;
                BigArray<T> src = b.Level == 0 ? _pixels : _mips[b.Level - 1];
                int lw = UploadPlan.LevelSize(_width, b.Level);
                for (int y = 0; y < b.Height; y++)
                    src.Span.Slice((b.Y + y) * lw + b.X, b.Width).CopyTo(atlas.Slice((p.AtlasY + y) * AtlasWidth + p.AtlasX, b.Width));
            }
            GC.KeepAlive(_pixels);
            GC.KeepAlive(_mips);
            s.Texture.Apply(false, false);
            foreach (UploadPiece p in pieces)
                Graphics.CopyTexture(s.Texture, 0, 0, p.AtlasX, p.AtlasY, p.Band.Width, p.Band.Height, _target, 0, p.Band.Level, p.Band.X, p.Band.Y);
        }

        /// <summary>
        /// A staging atlas of this height that no copy has used in the last two frames (the render thread may still
        /// be reading one from the frame before). Only three heights exist, so a handful serve every upload.
        /// </summary>
        private Staging AtlasFor(int height)
        {
            int frame = Time.frameCount;
            foreach (Staging s in _staging)
                if (s.Texture != null && s.Texture.height == height && s.LastFrame < frame - 2)
                {
                    s.LastFrame = frame;
                    return s;
                }
            var made = new Staging
            {
                Texture = new Texture2D(AtlasWidth, height, _format, TextureCreationFlags.None) { hideFlags = HideFlags.HideAndDontSave },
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
