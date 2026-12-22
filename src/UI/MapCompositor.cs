using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Minimap
{
    /// <summary>
    /// Draws the whole-hole map and any detail tiles into one opaque picture the size of the minimap, turned and
    /// placed for the current view. The minimap shows that one picture, so its opacity is applied once: tiles can't
    /// show as lighter or darker rectangles where they overlap the map, and fades between them look right.
    /// </summary>
    internal sealed class MapCompositor
    {
        private const float TileFadeSeconds = 0.25f;
        /// <summary>The largest picture (pixels) that is drawn at twice its size for smooth lava edges.</summary>
        private const long MostSmoothed = 1600000;

        private RenderTexture _target;
        private readonly Material _material;
        private readonly Texture2D _outOfBounds;
        private readonly bool _flipped;

        internal Texture Texture => _target;
        /// <summary>The picture comes out upside down on this GPU; show it with this uv rect.</summary>
        internal Rect UvRect => _flipped ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);

        internal MapCompositor()
        {
            _material = new Material(Canvas.GetDefaultCanvasMaterial()) { hideFlags = HideFlags.HideAndDontSave };
            _outOfBounds = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            _outOfBounds.SetPixel(0, 0, Palette.OutOfBounds);
            _outOfBounds.Apply(false, true);
            _flipped = DrawsUpsideDown();
            if (_flipped)
                Plugin.Log.LogInfo("Map pictures come out upside down on this GPU; correcting.");
        }

        internal void Destroy()
        {
            if (_target != null)
            {
                _target.Release();
                Object.Destroy(_target);
            }
            Object.Destroy(_material);
            Object.Destroy(_outOfBounds);
        }

        /// <summary>
        /// Redraws the picture: out of bounds everywhere, then the whole-hole map, then the tiles (each
        /// fading in once), then the moving lava if it is drawn live (at <paramref name="lavaLevel"/>).
        /// <paramref name="sizeCanvas"/> is the minimap's content size in canvas units; <paramref name="scale"/> converts
        /// those to screen pixels.
        /// </summary>
        internal void Render(MapFrame frame, Vector2 sizeCanvas, float scale, Texture map, Rect mapWorld, LavaOverlay lava, float lavaLevel,
                             List<DetailTiles.Tile> tiles, float now)
        {
            int w = Mathf.Max(2, Mathf.RoundToInt(sizeCanvas.x * scale));
            int h = Mathf.Max(2, Mathf.RoundToInt(sizeCanvas.y * scale));
            // The lava's edge is cut to whole pixels, so with it the picture is drawn at twice the size and shown at half.
            int times = lava != null && (long)w * h <= MostSmoothed ? 2 : 1;
            w *= times;
            h *= times;
            scale *= times;
            EnsureTarget(w, h, lava != null);

            RenderTexture previous = RenderTexture.active;
            bool previousSrgb = GL.sRGBWrite;
            RenderTexture.active = _target;
            GL.sRGBWrite = _target.sRGB;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, w, 0f, h);
            GL.Clear(lava != null, true, Color.clear); // with the stencil the lava is marked in

            var half = new Vector2(w * 0.5f, h * 0.5f);
            DrawQuad(_outOfBounds, new Vector2(0f, 0f), new Vector2(w, 0f), new Vector2(w, h), new Vector2(0f, h), 1f);
            DrawWorldRect(map, mapWorld, frame, scale, half, 1f);
            if (tiles != null)
                foreach (DetailTiles.Tile tile in tiles)
                    if (tile.Texture != null)
                        DrawWorldRect(tile.Texture, tile.World, frame, scale, half, Mathf.Clamp01((now - tile.Since) / TileFadeSeconds));
            if (lava != null)
            {
                Corners(mapWorld, frame, scale, half, out Vector2 p00, out Vector2 p10, out Vector2 p11, out Vector2 p01);
                LavaPainter.Draw(lava.Over, lava.Depth, Within(mapWorld, lava.DepthWorld), lavaLevel - lava.Reference, p00, p10, p11, p01);
            }

            GL.PopMatrix();
            GL.sRGBWrite = previousSrgb;
            RenderTexture.active = previous;
        }

        private void DrawWorldRect(Texture tex, Rect world, MapFrame frame, float scale, Vector2 half, float alpha)
        {
            Corners(world, frame, scale, half, out Vector2 p00, out Vector2 p10, out Vector2 p11, out Vector2 p01);
            DrawQuad(tex, p00, p10, p11, p01, alpha);
        }

        /// <summary>Where a world rect's corners are in the picture.</summary>
        private static void Corners(Rect world, MapFrame frame, float scale, Vector2 half, out Vector2 p00, out Vector2 p10, out Vector2 p11, out Vector2 p01)
        {
            p00 = frame.WorldToMap(new Vector2(world.xMin, world.yMin)) * scale + half;
            p10 = frame.WorldToMap(new Vector2(world.xMax, world.yMin)) * scale + half;
            p11 = frame.WorldToMap(new Vector2(world.xMax, world.yMax)) * scale + half;
            p01 = frame.WorldToMap(new Vector2(world.xMin, world.yMax)) * scale + half;
        }

        /// <summary>The part of a picture of <paramref name="outer"/> that shows <paramref name="inner"/>, as texture coordinates.</summary>
        internal static Rect Within(Rect inner, Rect outer) =>
            new Rect((inner.xMin - outer.xMin) / outer.width, (inner.yMin - outer.yMin) / outer.height, inner.width / outer.width, inner.height / outer.height);

        private void DrawQuad(Texture tex, Vector2 p00, Vector2 p10, Vector2 p11, Vector2 p01, float alpha)
        {
            LavaPainter.Quad(_material, tex, new Rect(0f, 0f, 1f, 1f), p00, p10, p11, p01, alpha);
        }

        private void EnsureTarget(int w, int h, bool stencil)
        {
            if (_target != null && _target.width == w && _target.height == h && _target.depth > 0 == stencil)
                return;
            if (_target != null)
            {
                _target.Release();
                Object.Destroy(_target);
            }
            _target = new RenderTexture(w, h, stencil ? 24 : 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
            };
            _target.Create();
        }

        /// <summary>
        /// Draws a quad over the bottom half of a small picture and reads it back: whether pictures drawn this way
        /// come out upside down when shown, which differs between graphics APIs.
        /// </summary>
        private bool DrawsUpsideDown()
        {
            var probe = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            var read = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                probe.Create();
                RenderTexture.active = probe;
                GL.PushMatrix();
                GL.LoadPixelMatrix(0f, 4f, 0f, 4f);
                GL.Clear(false, true, Color.black);
                DrawQuad(Texture2D.whiteTexture, new Vector2(0f, 0f), new Vector2(4f, 0f), new Vector2(4f, 2f), new Vector2(0f, 2f), 1f);
                GL.PopMatrix();
                read.ReadPixels(new Rect(0f, 0f, 4f, 4f), 0, 0, false);
                read.Apply(false);
                bool bottomWhite = read.GetPixel(1, 0).r > 0.5f;
                bool topWhite = read.GetPixel(1, 3).r > 0.5f;
                return !bottomWhite && topWhite;
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"Could not check how map pictures are drawn ({e.Message}); assuming the usual way up.");
                return false;
            }
            finally
            {
                RenderTexture.active = previous;
                probe.Release();
                Object.Destroy(probe);
                Object.Destroy(read);
            }
        }
    }
}
