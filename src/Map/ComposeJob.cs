using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Composes one map style on a worker thread (as <see cref="BakeJob"/> composes the drawn map): the drawn map
    /// with the trees, structures and their shadows over it, or the overhead render with the boundary shade, then the mipmaps. The main
    /// thread only checks <see cref="Done"/> once a frame. The arrays it is given are only read; its output is its own
    /// (or the reuse arrays handed to it). Never throws to the caller: a failure is <see cref="Error"/>.
    /// </summary>
    internal sealed class ComposeJob
    {
        internal readonly MapView View;
        internal readonly int Width, Height;

        private readonly BigArray<Color32> _drawn, _cutout, _satellite;
        private readonly bool _night;
        private readonly BoundaryShape _shadeFrom;
        private readonly BigArray<Color32> _reuseOutput;
        private readonly BigArray<Color32>[] _reuseMips;
        private readonly bool _buildMips;
        private volatile bool _done;
        private volatile bool _cancelled;

        /// <summary>The worker has finished (or failed, or stopped after a cancel).</summary>
        internal bool Done => _done;
        internal bool Cancelled => _cancelled;
        /// <summary>Why it failed (for example layers of different sizes), or null.</summary>
        internal Exception Error { get; private set; }
        /// <summary>The composed picture (Width x Height, bottom row first), or null if it failed or was cancelled.</summary>
        internal BigArray<Color32> Output { get; private set; }
        /// <summary>The smaller levels of <see cref="Output"/>, as <see cref="MipChain.Build"/> makes them (null when none were asked for).</summary>
        internal BigArray<Color32>[] Mips { get; private set; }
        /// <summary>The boundary shade the satellite picture used: the one given, or the one worked out from the boundary.</summary>
        internal BigArray<byte> EdgeShade { get; private set; }

        private ComposeJob(MapView view, int width, int height, BigArray<Color32> drawn, BigArray<Color32> cutout, bool night,
                           BigArray<Color32> satellite, BigArray<byte> edgeShade, BoundaryShape shadeFrom, BigArray<Color32> reuseOutput, BigArray<Color32>[] reuseMips,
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
        internal static ComposeJob Start(MapView view, int width, int height, BigArray<Color32> drawn, BigArray<Color32> cutout, bool night,
                                         BigArray<Color32> satellite, BigArray<byte> edgeShade, BoundaryShape shadeFrom = null,
                                         BigArray<Color32> reuseOutput = null, BigArray<Color32>[] reuseMips = null, bool buildMips = true)
        {
            var job = new ComposeJob(view, width, height, drawn, cutout, night, satellite, edgeShade, shadeFrom, reuseOutput, reuseMips, buildMips);
            ThreadPool.QueueUserWorkItem(_ => job.Run());
            return job;
        }

        /// <summary>Asks the worker to stop early; its result is then never used.</summary>
        internal void Cancel() => _cancelled = true;

        private void Run()
        {
            try
            {
                int n = Width * Height;
                bool reuse = _reuseOutput != null && _reuseOutput.Length == n;
                BigArray<Color32> output = reuse ? _reuseOutput : PictureArrays.Rent(n);
                if (View == MapView.Satellite)
                {
                    if (EdgeShade == null && _shadeFrom != null)
                        EdgeShade = _shadeFrom.Shade();
                    if (_cancelled)
                        return;
                    SceneImage.ComposeSatellite(_satellite, EdgeShade, output);
                }
                else
                    SceneImage.ComposeDrawn(_drawn, _cutout, _night, output);
                if (_cancelled)
                    return;
                BigArray<Color32>[] mips = _buildMips ? MipChain.Build(output, Width, Height, _reuseMips) : null;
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

        internal BigArray<byte> Shade() => MapRaster.BoundaryShadeFor(_width, _rows, _metresPerPixel, _origin, _polygons);
    }
}
