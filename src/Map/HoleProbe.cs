using System;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Minimap
{
    /// <summary>
    /// A first look at a hole from above, once, before its overhead renders: how bright its ground is, so that snow isn't
    /// washed out, and for each planned cut (<see cref="RoofPlan"/>) where something really is over it, so that the view
    /// is cut open there and nowhere else. A few small renders, one or two a frame. What can't be seen is taken as
    /// planned, in full light (<see cref="Error"/>).
    /// </summary>
    internal sealed class HoleProbe
    {
        /// <summary>The strengths of light the ground is looked at in: dim enough that nothing is washed out.</summary>
        private const float Dim = 0.4f, Brighter = 0.7f;
        /// <summary>How bright the ground may get: this much of it (the rest is brighter) at this brightness (0..1, as light adds up).</summary>
        private const float Share = 0.9f, Brightest = 0.72f;
        private const float LeastLight = 0.4f;
        private const int LightPixels = 256;
        /// <summary>Most pixels in a picture of what is over a cut; at least this fine (metres).</summary>
        private const float MostPixels = 4e6f, Finest = 0.25f;
        private const float GiveUpSeconds = 10f;

        internal readonly int Generation;
        private readonly RoofMap _plan;
        private readonly int _with, _ground;
        private readonly Rect _world;
        private readonly RoofMap _lightOutline;
        private readonly Color32[][] _light = new Color32[2][];
        private readonly Color32[][] _over;
        private readonly Queue<int> _heights = new Queue<int>();
        private int _lightWidth, _lightHeight, _width, _height;
        private float _pixel;
        private bool _lightAsked;
        private int _waiting;
        private volatile bool _worked;
        private bool _working;
        private readonly float _since = Time.unscaledTime;

        internal bool Done { get; private set; }
        internal string Error { get; private set; }
        /// <summary>How strong the fixed light is for this hole (1 = full).</summary>
        internal float Light { get; private set; } = 1f;
        /// <summary>Where the view is cut open; null when nothing is over the ground.</summary>
        internal RoofMap Roofs { get; private set; }

        /// <param name="with">The layers of everything shown.</param>
        /// <param name="ground">Those without the trees and structures.</param>
        internal HoleProbe(int generation, Rect world, RoofMap plan, int with, int ground, IReadOnlyList<IReadOnlyList<Vector2>> boundary)
        {
            Generation = generation;
            _world = world;
            _plan = Roofs = plan;
            _with = with;
            _ground = ground;
            var outline = new Vector2[boundary?.Count ?? 0][];
            for (int k = 0; k < outline.Length; k++)
                outline[k] = new List<Vector2>(boundary[k]).ToArray();
            _lightOutline = new RoofMap(world.min, 1f, 1, 1, new byte[1], new float[0], outline);
            _over = new Color32[plan?.Heights.Length ?? 0][];
            if (plan != null)
                foreach (int k in plan.UsedIn(world))
                    _heights.Enqueue(k);
        }

        /// <summary>One frame's share. Never throws.</summary>
        internal void Step()
        {
            if (Done)
                return;
            try
            {
                if (_working)
                {
                    Done = _worked;
                    return;
                }
                if (!_lightAsked)
                {
                    _lightAsked = true;
                    float side = Mathf.Max(_world.width, _world.height);
                    _lightWidth = Mathf.Max(1, Mathf.RoundToInt(_world.width / side * LightPixels));
                    _lightHeight = Mathf.Max(1, Mathf.RoundToInt(_world.height / side * LightPixels));
                    AskLight(0, Dim);
                    AskLight(1, Brighter);
                    return;
                }
                if (_heights.Count > 0)
                {
                    AskOver(_heights.Dequeue());
                    return;
                }
                if (_waiting > 0 && Time.unscaledTime - _since < GiveUpSeconds)
                    return;
                if (_waiting > 0)
                    Error ??= "its first renders never came back";
                _working = true;
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { WorkOut(); }
                    catch (Exception e) { Error = $"{e.GetType().Name}: {e.Message}"; }
                    finally { _worked = true; }
                });
            }
            catch (Exception e)
            {
                Error = $"{e.GetType().Name}: {e.Message}";
                Done = true;
            }
        }

        private void AskLight(int index, float strength) =>
            Ask(new OverheadShot { World = _world, CutAt = float.NaN, OnlyAbove = float.NaN, Mask = _ground, Background = SceneImage.Nothing },
                _lightWidth, _lightHeight, strength, px => _light[index] = px);

        private void AskOver(int index)
        {
            _pixel = Mathf.Max(Finest, Mathf.Sqrt(_world.width * _world.height / MostPixels));
            _width = Mathf.CeilToInt(_world.width / _pixel);
            _height = Mathf.CeilToInt(_world.height / _pixel);
            Ask(new OverheadShot
            {
                World = new Rect(_world.min, new Vector2(_width * _pixel, _height * _pixel)),
                CutAt = float.NaN,
                OnlyAbove = _plan.Heights[index],
                Mask = _with,
                Background = SceneImage.Nothing,
            }, _width, _height, 1f, px => _over[index] = px);
        }

        private void Ask(OverheadShot shot, int w, int h, float strength, Action<Color32[]> take)
        {
            RenderTexture rt = OverheadCamera.NewTarget(w, h);
            try
            {
                if (!OverheadCamera.Supported(rt))
                    return; // the renders themselves will say so
                using (new OverheadCamera.FixedLight(strength))
                    OverheadCamera.Render(shot, rt);
                RenderTexture reading = rt;
                _waiting++;
                AsyncGPUReadback.Request(reading, 0, TextureFormat.RGBA32, request =>
                {
                    _waiting--;
                    try
                    {
                        if (Done || _working || Generation != HoleContext.Generation)
                            return;
                        NativeArray<Color32> data = request.hasError ? default : request.GetData<Color32>();
                        if (data.Length != w * h)
                        {
                            Error ??= "a first render could not be read back";
                            return;
                        }
                        Color32[] px = PictureArrays.Rent(w * h);
                        data.CopyTo(px);
                        take(px);
                    }
                    finally
                    {
                        OverheadCamera.Release(reading);
                    }
                });
                rt = null;
            }
            finally
            {
                OverheadCamera.Release(rt);
            }
        }

        private void WorkOut()
        {
            if (_light[0] != null && _light[1] != null)
            {
                bool[] play = InPlay(_lightOutline, _world, _lightWidth, _lightHeight);
                Light = LightFor(Dim, Brightness(_light[0], play), Brighter, Brightness(_light[1], play));
            }
            if (_plan == null)
                return;
            bool any = false;
            foreach (Color32[] seen in _over)
                any |= seen != null;
            if (!any)
                return; // nothing was seen: as planned
            Roofs = RoofPlan.Refine(_plan, _width, _height, _pixel, _over);
            foreach (Color32[] seen in _over)
                PictureArrays.Return(seen);
        }

        private static bool[] InPlay(RoofMap outline, Rect world, int w, int h)
        {
            var play = new bool[w * h];
            var row = new bool[w];
            var crossings = new List<float>();
            for (int y = 0; y < h; y++)
            {
                outline.InPlay(world.yMin + (y + 0.5f) * world.height / h, world.xMin, world.width / w, row, crossings);
                Array.Copy(row, 0, play, y * w, w);
            }
            return play;
        }

        /// <summary>How bright (0..1, as light adds up) all but the brightest tenth of the ground in play is; 0 when there is none.</summary>
        internal static float Brightness(Color32[] picture, bool[] play)
        {
            const int steps = 1000;
            var count = new int[steps + 1];
            int all = 0;
            for (int i = 0; i < play.Length; i++)
            {
                Color32 c = picture[i];
                if (!play[i] || (c.r > 253 && c.g < 2 && c.b > 253))
                    continue;
                count[(int)(Luminance(c) * steps)]++;
                all++;
            }
            int below = 0;
            for (int k = 0; k <= steps; k++)
            {
                below += count[k];
                if (all > 0 && below >= all * Share)
                    return k / (float)steps;
            }
            return 0f;
        }

        private static float Luminance(Color32 c) => 0.2126f * Linear(c.r) + 0.7152f * Linear(c.g) + 0.0722f * Linear(c.b);

        private static float Linear(byte v)
        {
            float c = v / 255f;
            return c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);
        }

        /// <summary>
        /// The light in which the ground is as bright as it may be, from how bright it is in two weaker ones (it need not go
        /// dark without any); never more than full.
        /// </summary>
        internal static float LightFor(float dim, float atDim, float brighter, float atBrighter)
        {
            float slope = (atBrighter - atDim) / (brighter - dim);
            if (slope <= 0.01f)
                return 1f; // light makes no difference here
            return Mathf.Clamp((Brightest - atDim) / slope + dim, LeastLight, 1f);
        }
    }
}
