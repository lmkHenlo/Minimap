using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// One hole's map (or one detail tile). Only terrain sampling needs the game, so only it runs on the main
    /// thread, a row at a time within the frame budget. Making the arrays, drawing the boundary, composing the
    /// colours and the mipmaps all run on a worker thread while the main thread just checks in once a frame.
    /// Pure (the sampler is passed in), so it is tested without the game.
    /// </summary>
    internal sealed class BakeJob
    {
        private const int WorkerRowsPerCheck = 16;

        internal readonly int Generation;
        internal readonly MapRaster Raster;
        private readonly Func<int, int, (byte layer, float height)> _sample;
        private readonly MapStyle _style;
        private readonly Vector2[][] _polygons;
        private readonly Func<bool> _stillValid;
        private readonly bool _buildMips;
        private readonly BakeBuffers _buffers;

        private volatile bool _cancelled;
        private volatile bool _workerDone;
        private Exception _workerError;
        private Color32[] _workerOutput;
        private Color32[][] _workerMips;

        internal bool Cancelled => _cancelled;
        internal bool Completed { get; private set; }
        /// <summary>Why the worker failed, if it did.</summary>
        internal Exception Error { get; private set; }
        /// <summary>The finished image (Raster.Width x Raster.Rows, bottom row first), or null until completed.</summary>
        internal Color32[] Output { get; private set; }
        /// <summary>With buildMips: the smaller levels, half size each down to 1 x 1 (level 1 first).</summary>
        internal Color32[][] Mips { get; private set; }

        /// <param name="buffers">Arrays from a finished job of the same size to fill again, instead of allocating.</param>
        internal BakeJob(int generation, MapRaster raster, Func<int, int, (byte layer, float height)> sample,
                         MapStyle style, IReadOnlyList<IReadOnlyList<Vector2>> polygons, Func<bool> stillValid = null,
                         bool buildMips = false, BakeBuffers buffers = null)
        {
            _stillValid = stillValid;
            Generation = generation;
            Raster = raster;
            _sample = sample;
            _buildMips = buildMips;
            _buffers = buffers;
            // The worker gets its own copies: the hole's lists are refilled on the main thread when it changes.
            _style = style;
            if (style.Pools != null)
                _style.Pools = new List<WaterPool>(style.Pools);
            if (polygons != null)
            {
                _polygons = new Vector2[polygons.Count][];
                for (int i = 0; i < polygons.Count; i++)
                {
                    IReadOnlyList<Vector2> poly = polygons[i];
                    var copy = new Vector2[poly?.Count ?? 0];
                    for (int k = 0; k < copy.Length; k++)
                        copy[k] = poly[k];
                    _polygons[i] = copy;
                }
            }
        }

        internal void Cancel() => _cancelled = true;

        /// <summary>Cancels when the hole or its terrain has gone (checked on the main thread, each step).</summary>
        private bool Gone()
        {
            if (!_cancelled && _stillValid != null && !_stillValid())
                _cancelled = true;
            return _cancelled;
        }

        /// <summary>
        /// Each step runs until <paramref name="budget"/> (restarted by the caller every frame) passes
        /// <paramref name="budgetMs"/>, then yields; while the worker runs, each step only checks on it.
        /// Stops at once when cancelled.
        /// </summary>
        internal IEnumerable<bool> Steps(Stopwatch budget, float budgetMs)
        {
            if (Gone()) yield break;
            if (_sample != null && !Raster.SamplesReady)
            {
                foreach (bool _ in RunOnWorker(Raster.EnsureSamples))
                    yield return true;
                if (Gone() || Error != null) yield break;
            }

            int w = Raster.Width;
            byte[] layers = _sample != null ? Raster.Layer : null;
            float[] heights = _sample != null ? Raster.Height : null;
            bool[] sampled = _sample != null ? Raster.Sampled : null;
            // A null sampler reuses the raster's samples (a new water level only needs new colours).
            for (int y = 0; _sample != null && y < Raster.Rows; y++)
            {
                if (Gone()) yield break;
                for (int x = 0; x < w; x++)
                {
                    (byte layer, float height) = _sample(x, y);
                    int i = y * w + x;
                    layers[i] = layer;
                    heights[i] = height;
                    sampled[i] = layer != MapRaster.NoTerrain;
                }
                if (budget.Elapsed.TotalMilliseconds >= budgetMs)
                    yield return true;
            }

            if (Gone()) yield break;
            foreach (bool _ in RunOnWorker(Compose))
                yield return true;
            if (Gone() || Error != null) yield break;
            Output = _workerOutput;
            Mips = _workerMips;
            Completed = true;
        }

        /// <summary>Runs <paramref name="work"/> on a worker, yielding once a frame until it is done.</summary>
        private IEnumerable<bool> RunOnWorker(Action work)
        {
            _workerDone = false;
            _workerError = null;
            Raster.SetBusy(true);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (!_cancelled)
                        work();
                }
                catch (Exception e)
                {
                    _workerError = e;
                }
                finally
                {
                    Raster.SetBusy(false);
                    _workerDone = true;
                }
            });
            while (!_workerDone)
            {
                if (Gone()) yield break; // the worker stops at its next check and lets go of the raster
                yield return true;
            }
            if (_workerError != null)
                Error = _workerError;
        }

        /// <summary>Worker: the boundary, the colours and (if asked) the mipmaps.</summary>
        private void Compose()
        {
            Raster.ClearBoundary();
            if (_polygons != null)
                foreach (Vector2[] polygon in _polygons)
                    Raster.DrawBoundary(polygon);
            int n = Raster.Width * Raster.Rows;
            Color32[] output = _buffers?.Output != null && _buffers.Output.Length == n ? _buffers.Output : new Color32[n];
            foreach (bool _ in Raster.ComposeSteps(_style, output, WorkerRowsPerCheck))
                if (_cancelled)
                    return;
            Color32[][] mips = null;
            if (_buildMips)
                mips = MipChain.Build(output, Raster.Width, Raster.Rows, _buffers?.Mips);
            _workerOutput = output;
            _workerMips = mips;
        }
    }

    /// <summary>A finished picture's arrays, handed to the next job of the same size to fill again.</summary>
    internal sealed class BakeBuffers
    {
        internal readonly Color32[] Output;
        internal readonly Color32[][] Mips;

        internal BakeBuffers(Color32[] output, Color32[][] mips)
        {
            Output = output;
            Mips = mips;
        }
    }

    /// <summary>Mipmap levels made on the CPU (off the main thread), the sizes Unity expects.</summary>
    internal static class MipChain
    {
        /// <summary>
        /// Levels 1.. for a <paramref name="width"/> x <paramref name="height"/> picture (bottom row first): each half
        /// the last (rounded down, at least 1), each pixel the average of the 2 x 2 it covers. Arrays in
        /// <paramref name="reuse"/> of the right sizes are filled instead of new ones.
        /// </summary>
        internal static Color32[][] Build(Color32[] pixels, int width, int height, Color32[][] reuse = null)
        {
            var levels = new List<Color32[]>();
            Color32[] src = pixels;
            int w = width, h = height;
            while (w > 1 || h > 1)
            {
                int nw = Math.Max(1, w >> 1), nh = Math.Max(1, h >> 1);
                int k = levels.Count;
                Color32[] dst = reuse != null && k < reuse.Length && reuse[k] != null && reuse[k].Length == nw * nh ? reuse[k] : new Color32[nw * nh];
                for (int y = 0; y < nh; y++)
                {
                    int y0 = Math.Min(y * 2, h - 1), y1 = Math.Min(y * 2 + 1, h - 1);
                    for (int x = 0; x < nw; x++)
                    {
                        int x0 = Math.Min(x * 2, w - 1), x1 = Math.Min(x * 2 + 1, w - 1);
                        Color32 a = src[y0 * w + x0], b = src[y0 * w + x1], c = src[y1 * w + x0], d = src[y1 * w + x1];
                        dst[y * nw + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) >> 2), (byte)((a.g + b.g + c.g + d.g + 2) >> 2),
                                                      (byte)((a.b + b.b + c.b + d.b + 2) >> 2), (byte)((a.a + b.a + c.a + d.a + 2) >> 2));
                    }
                }
                levels.Add(dst);
                src = dst;
                w = nw;
                h = nh;
            }
            return levels.ToArray();
        }
    }
}
