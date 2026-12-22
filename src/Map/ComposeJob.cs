using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Composes one map style on a worker thread (as <see cref="BakeJob"/> composes the drawn map): the drawn map
    /// with the object cut-out over it, or the overhead render with the boundary shade, then the mipmaps. The main
    /// thread only checks <see cref="Done"/> once a frame. The arrays it is given are only read; its output is its own
    /// (or the reuse arrays handed to it). Never throws to the caller: a failure is <see cref="Error"/>.
    /// </summary>
    internal sealed class ComposeJob
    {
        internal readonly MapView View;
        internal readonly int Width, Height;

        private readonly Color32[] _drawn, _cutout, _satellite;
        private readonly bool _night;
        private readonly BoundaryShape _shadeFrom;
        private readonly Color32[] _reuseOutput;
        private readonly Color32[][] _reuseMips;
        private readonly bool _buildMips;
        private MovingScene _moving;
        private LavaLevels _from, _to;
        private volatile bool _done;
        private volatile bool _cancelled;

        /// <summary>The worker has finished (or failed, or stopped after a cancel).</summary>
        internal bool Done => _done;
        internal bool Cancelled => _cancelled;
        /// <summary>Why it failed (for example layers of different sizes), or null.</summary>
        internal Exception Error { get; private set; }
        /// <summary>The composed picture (Width x Height, bottom row first), or null if it failed or was cancelled.</summary>
        internal Color32[] Output { get; private set; }
        /// <summary>The smaller levels of <see cref="Output"/>, as <see cref="MipChain.Build"/> makes them (null when none were asked for).</summary>
        internal Color32[][] Mips { get; private set; }
        /// <summary>The boundary shade the satellite picture used: the one given, or the one worked out from the boundary.</summary>
        internal byte[] EdgeShade { get; private set; }

        private ComposeJob(MapView view, int width, int height, Color32[] drawn, Color32[] cutout, bool night,
                           Color32[] satellite, byte[] edgeShade, BoundaryShape shadeFrom, Color32[] reuseOutput, Color32[][] reuseMips,
                           bool buildMips)
        {
            _buildMips = buildMips;
            View = view;
            Width = width;
            Height = height;
            _drawn = drawn;
            _cutout = cutout;
            _night = night;
            _satellite = satellite;
            EdgeShade = edgeShade;
            _shadeFrom = shadeFrom;
            _reuseOutput = reuseOutput;
            _reuseMips = reuseMips;
        }

        /// <summary>
        /// Starts composing <paramref name="view"/> (Drawn: <paramref name="drawn"/> and <paramref name="cutout"/>,
        /// darkened on <paramref name="night"/> holes; Satellite: <paramref name="satellite"/> shaded by
        /// <paramref name="edgeShade"/>, or by the shade worked out from <paramref name="shadeFrom"/> when that is null
        /// and it is given; neither = no shade). Arrays in <paramref name="reuseOutput"/> and <paramref name="reuseMips"/>
        /// of the right sizes are filled instead of new ones. Without <paramref name="buildMips"/> no mipmaps are made
        /// (detail tiles: their texture makes its own).
        /// </summary>
        internal static ComposeJob Start(MapView view, int width, int height, Color32[] drawn, Color32[] cutout, bool night,
                                         Color32[] satellite, byte[] edgeShade, BoundaryShape shadeFrom = null,
                                         Color32[] reuseOutput = null, Color32[][] reuseMips = null, bool buildMips = true)
        {
            var job = new ComposeJob(view, width, height, drawn, cutout, night, satellite, edgeShade, shadeFrom, reuseOutput, reuseMips, buildMips);
            ThreadPool.QueueUserWorkItem(_ => job.Run());
            return job;
        }

        /// <summary>
        /// Like <see cref="Start"/>, from a hole's <see cref="MovingScene"/> with the lava at <paramref name="to"/>. With
        /// <paramref name="from"/>, <paramref name="output"/> and <paramref name="mips"/> hold this style's picture at that
        /// level and only what turned since is written.
        /// </summary>
        internal static ComposeJob StartMoving(MapView view, MovingScene moving, LavaLevels from, LavaLevels to, bool night, Color32[] atRest,
                                               byte[] edgeShade, BoundaryShape shadeFrom, Color32[] output, Color32[][] mips)
        {
            var job = new ComposeJob(view, moving.Width, moving.Rows, null, null, night, atRest, edgeShade, shadeFrom, output, mips, true)
            {
                _moving = moving,
                _from = from,
                _to = to,
            };
            ThreadPool.QueueUserWorkItem(_ => job.Run());
            return job;
        }

        /// <summary>The blocks that were written (null: all of them), for the upload.</summary>
        internal bool[] Blocks { get; private set; }
        /// <summary>The lava levels it shows, when composed from a <see cref="MovingScene"/>.</summary>
        internal LavaLevels Levels => _to;
        /// <summary>Whether it was composed from a <see cref="MovingScene"/>.</summary>
        internal bool Moving => _moving != null;

        /// <summary>Asks the worker to stop early; its result is then never used.</summary>
        internal void Cancel() => _cancelled = true;

        private void Run()
        {
            try
            {
                int n = Width * Height;
                bool reuse = _reuseOutput != null && _reuseOutput.Length == n;
                Color32[] output = reuse ? _reuseOutput : new Color32[n];
                if (!reuse || !MipChain.Fits(_reuseMips, Width, Height))
                    _from = null; // nothing to patch: all of it
                if (View == MapView.Satellite)
                {
                    if (EdgeShade == null && _shadeFrom != null)
                        EdgeShade = _shadeFrom.Shade();
                    if (_cancelled)
                        return;
                    if (_moving == null)
                        SceneImage.ComposeSatellite(_satellite, EdgeShade, output);
                }
                else if (_moving == null)
                    SceneImage.ComposeDrawn(_drawn, _cutout, _night, output);
                if (_moving != null)
                    Blocks = _moving.Compose(View, _from, _to, _night, _satellite, EdgeShade, output, () => _cancelled);
                if (_cancelled)
                    return;
                if (Blocks != null)
                {
                    MipChain.Update(_reuseMips, output, Width, Height, Blocks);
                    Mips = _reuseMips;
                    Output = output;
                    return;
                }
                Color32[][] mips = _buildMips ? MipChain.Build(output, Width, Height, _reuseMips) : null;
                if (_cancelled)
                    return;
                Mips = mips;
                Output = output;
            }
            catch (Exception e)
            {
                Error = e;
                Output = null;
                Mips = null;
            }
            finally
            {
                _done = true;
            }
        }
    }

    /// <summary>
    /// A map's boundary as its own copy (the hole's lists are refilled on the main thread when it changes), to work out
    /// the shade just inside it on a worker (see <see cref="MapRaster.BoundaryShadeFor"/>).
    /// </summary>
    internal sealed class BoundaryShape
    {
        private readonly int _width, _rows;
        private readonly float _metresPerPixel;
        private readonly Vector2 _origin;
        private readonly List<IReadOnlyList<Vector2>> _polygons;

        internal BoundaryShape(int width, int rows, float metresPerPixel, Vector2 originWorld, IReadOnlyList<IReadOnlyList<Vector2>> polygons)
        {
            _width = width;
            _rows = rows;
            _metresPerPixel = metresPerPixel;
            _origin = originWorld;
            _polygons = new List<IReadOnlyList<Vector2>>();
            if (polygons == null)
                return;
            foreach (IReadOnlyList<Vector2> poly in polygons)
            {
                var copy = new Vector2[poly?.Count ?? 0];
                for (int k = 0; k < copy.Length; k++)
                    copy[k] = poly[k];
                _polygons.Add(copy);
            }
        }

        internal byte[] Shade() => MapRaster.BoundaryShadeFor(_width, _rows, _metresPerPixel, _origin, _polygons);
    }

    /// <summary>
    /// Makes the object cut-out from a finished render pair on a worker: written over the "without" layer (no new
    /// array), while the "with" layer becomes the satellite picture. Never throws to the caller.
    /// </summary>
    internal sealed class CutoutJob
    {
        private readonly Color32[] _with, _without;
        private volatile bool _done;

        internal bool Done => _done;
        internal Exception Error { get; private set; }
        /// <summary>The overhead render with the objects (the satellite picture).</summary>
        internal Color32[] Satellite { get; private set; }
        /// <summary>The objects alone, with their alpha; null if it failed.</summary>
        internal Color32[] Cutout { get; private set; }

        private CutoutJob(Color32[] with, Color32[] without)
        {
            _with = with;
            _without = without;
        }

        /// <summary>Starts it; the arrays then belong to the job (the "without" one is overwritten).</summary>
        internal static CutoutJob Start(Color32[] with, Color32[] without)
        {
            var job = new CutoutJob(with, without);
            ThreadPool.QueueUserWorkItem(_ => job.Run());
            return job;
        }

        private void Run()
        {
            try
            {
                // Each pixel is read before it is written, so the cut-out can go over the "without" layer.
                SceneImage.Cutout(_with, _without, _without);
                Satellite = _with;
                Cutout = _without;
            }
            catch (Exception e)
            {
                Error = e;
            }
            finally
            {
                _done = true;
            }
        }
    }
}
