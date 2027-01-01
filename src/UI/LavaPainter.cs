using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Object = UnityEngine.Object;

namespace Minimap
{
    /// <summary>Moving lava over a map drawn without it: its picture, and how deep the ground is under it.</summary>
    internal sealed class LavaOverlay
    {
        internal readonly MapView View;
        /// <summary>The lava's picture, covering the same world rect as the map.</summary>
        internal readonly RenderTexture Over;
        /// <summary>See <see cref="LavaDepth"/>; replaced when better heights are known.</summary>
        internal Texture Depth;
        internal Rect DepthWorld;
        internal float Reference;

        internal LavaOverlay(MapView view, RenderTexture over)
        {
            View = view;
            Over = over;
        }
    }

    /// <summary>
    /// Draws lava where the ground is below its level, on the GPU, with the game's own UI shader (mods can't bring one
    /// without a shader bundle): one pass marks the spots whose depth plus the level is above zero in the stencil, a
    /// second draws the lava there. The only thing that changes from frame to frame is one number.
    /// <see cref="Works"/> tries it on a tiny picture first; where that fails, the maps are redrawn as the level changes.
    /// </summary>
    internal static class LavaPainter
    {
        private const string ClipKeyword = "UNITY_UI_ALPHACLIP";
        private static readonly int Add = Shader.PropertyToID("_TextureSampleAdd");
        private static bool? _works;
        /// <summary>The added number has to be set for all shaders rather than on the material (found by the trial).</summary>
        private static bool _global;
        private static Material _mask, _lava;

        internal static bool Works
        {
            get
            {
                if (_works.HasValue)
                    return _works.Value;
                _works = Try();
                Plugin.Log?.LogInfo(_works.Value ? "Rising and falling lava is drawn on the graphics card."
                                                 : "Rising and falling lava can't be drawn on this graphics card; the map is redrawn at new levels instead.");
                return _works.Value;
            }
        }

        internal static void Shutdown()
        {
            if (_mask != null) Object.Destroy(_mask);
            if (_lava != null) Object.Destroy(_lava);
            _mask = _lava = null;
            _works = null;
        }

        /// <summary>
        /// Draws the lava over the map just drawn in the current target (which needs a cleared stencil). The corners are
        /// the map rect's, in target pixels.
        /// </summary>
        internal static void Draw(Texture over, Texture depth, Rect depthUv, float levelOverReference,
                                  Vector2 p00, Vector2 p10, Vector2 p11, Vector2 p01)
        {
            if (_mask == null || _lava == null)
                MakeMaterials();
            var add = new Vector4(0f, 0f, 0f, levelOverReference);
            Vector4 was = default;
            if (_global)
            {
                was = Shader.GetGlobalVector(Add);
                Shader.SetGlobalVector(Add, add);
            }
            else
                _mask.SetVector(Add, add);
            Quad(_mask, depth, depthUv, p00, p10, p11, p01, 1f);
            if (_global)
                Shader.SetGlobalVector(Add, was);
            Quad(_lava, over, new Rect(0f, 0f, 1f, 1f), p00, p10, p11, p01, 1f);
        }

        /// <summary>One textured quad in the current target.</summary>
        internal static void Quad(Material material, Texture tex, Rect uv, Vector2 p00, Vector2 p10, Vector2 p11, Vector2 p01, float alpha)
        {
            material.mainTexture = tex;
            material.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Color(new Color(1f, 1f, 1f, alpha));
            GL.TexCoord2(uv.xMin, uv.yMin); GL.Vertex3(p00.x, p00.y, 0f);
            GL.TexCoord2(uv.xMax, uv.yMin); GL.Vertex3(p10.x, p10.y, 0f);
            GL.TexCoord2(uv.xMax, uv.yMax); GL.Vertex3(p11.x, p11.y, 0f);
            GL.TexCoord2(uv.xMin, uv.yMax); GL.Vertex3(p01.x, p01.y, 0f);
            GL.End();
        }

        private static void MakeMaterials()
        {
            _mask = new Material(Canvas.GetDefaultCanvasMaterial()) { hideFlags = HideFlags.HideAndDontSave };
            _mask.EnableKeyword(ClipKeyword);
            _mask.SetFloat("_UseUIAlphaClip", 1f);
            _mask.SetFloat("_ColorMask", 0f);
            _mask.SetFloat("_Stencil", 1f);
            _mask.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.Always);
            _mask.SetFloat("_StencilOp", (float)UnityEngine.Rendering.StencilOp.Replace);
            _mask.SetFloat("_StencilWriteMask", 255f);
            _mask.SetFloat("_StencilReadMask", 255f);
            _lava = new Material(Canvas.GetDefaultCanvasMaterial()) { hideFlags = HideFlags.HideAndDontSave };
            _lava.SetFloat("_Stencil", 1f);
            _lava.SetFloat("_StencilComp", (float)UnityEngine.Rendering.CompareFunction.Equal);
            _lava.SetFloat("_StencilOp", (float)UnityEngine.Rendering.StencilOp.Keep);
            _lava.SetFloat("_StencilWriteMask", 0f);
            _lava.SetFloat("_StencilReadMask", 255f);
        }

        /// <summary>A texture of these depths, ready to draw with (a small one: the hole's own goes up in pieces).</summary>
        private static Texture2D DepthTexture(LavaDepth depth)
        {
            var tex = new Texture2D(depth.Width, depth.Height, GraphicsFormat.R16G16B16A16_SFloat,
                                    depth.Levels.Length > 1 ? TextureCreationFlags.MipChain : TextureCreationFlags.None)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = "Minimap lava depth",
            };
            for (int k = 0; k < depth.Levels.Length && k < tex.mipmapCount; k++)
                MapUploader.Put(tex, k, depth.Levels[k]);
            tex.Apply(false, true);
            return tex;
        }

        /// <summary>
        /// Ground 2 m and 8 m down from the reference, side by side, with the lava 5 m below it: only the deeper side may
        /// turn white, and at 9 m below neither.
        /// </summary>
        private static bool Try()
        {
            try
            {
                if (!SystemInfo.IsFormatSupported(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormatUsage.Linear))
                    return false;
                foreach (bool global in new[] { false, true })
                {
                    _global = global;
                    if (Trial(-5f, false, true) && Trial(-9f, false, false) && Trial(-1f, true, true))
                        return true;
                }
            }
            catch (Exception e)
            {
                Plugin.Log?.LogInfo($"Trying to draw lava on the graphics card failed ({e.GetType().Name}: {e.Message}).");
            }
            return false;
        }

        private static bool Trial(float level, bool leftWanted, bool rightWanted)
        {
            var heights = new BigArray<float>(4 * 4);
            for (int i = 0; i < heights.Length; i++)
                heights[i] = i % 4 < 2 ? -2f : -8f;
            LavaDepth depth = LavaDepth.Make(new GroundGrid(Vector2.zero, 1f, 4, 4, heights), 0f, null);
            RenderTexture target = null;
            Texture2D tex = null, read = null;
            RenderTexture previous = RenderTexture.active;
            try
            {
                tex = DepthTexture(depth);
                target = new RenderTexture(8, 8, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                target.Create();
                RenderTexture.active = target;
                GL.PushMatrix();
                GL.LoadPixelMatrix(0f, 8f, 0f, 8f);
                GL.Clear(true, true, Color.black);
                Vector2 p00 = new Vector2(0f, 0f), p10 = new Vector2(8f, 0f), p11 = new Vector2(8f, 8f), p01 = new Vector2(0f, 8f);
                var all = new Rect(0f, 0f, 1f, 1f);
                Draw(Texture2D.whiteTexture, tex, all, 100f, p00, p10, p11, p01); // everywhere: clearing must undo it
                GL.Clear(true, true, Color.black);
                Draw(Texture2D.whiteTexture, tex, all, level, p00, p10, p11, p01);
                GL.PopMatrix();
                read = new Texture2D(8, 8, TextureFormat.RGBA32, false);
                read.ReadPixels(new Rect(0f, 0f, 8f, 8f), 0, 0, false);
                read.Apply(false);
                return read.GetPixel(1, 4).r > 0.5f == leftWanted && read.GetPixel(6, 4).r > 0.5f == rightWanted;
            }
            finally
            {
                RenderTexture.active = previous;
                if (target != null)
                {
                    target.Release();
                    Object.Destroy(target);
                }
                if (tex != null) Object.Destroy(tex);
                if (read != null) Object.Destroy(read);
            }
        }
    }
}
