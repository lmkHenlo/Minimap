using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using UnityEngine;

namespace Minimap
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
        private readonly ICoverPass _cover;
        private readonly bool _fullCompose;

        private readonly GroundReader _ground;
        private volatile bool _cancelled;
        private volatile bool _workerDone;
        private Exception _workerError;
        private BigArray<Color32> _workerOutput;
        private BigArray<Color32>[] _workerMips;
        private bool _workerInPlace;
        private int _workerChanged;
        private int _workerScanned;
        private bool[] _workerBlocks;

        internal bool Cancelled => _cancelled;
        internal bool Completed { get; private set; }
        /// <summary>Why the worker failed, if it did.</summary>
        internal Exception Error { get; private set; }
        /// <summary>The finished image (Raster.Width x Raster.Rows, bottom row first), or null until completed.</summary>
        internal BigArray<Color32> Output { get; private set; }
        /// <summary>With buildMips: the smaller levels, half size each down to 1 x 1 (level 1 first).</summary>
        internal BigArray<Color32>[] Mips { get; private set; }
        /// <summary>The level change was drawn by patching the shown picture (only the shoreline), not in full.</summary>
        internal bool InPlace { get; private set; }
        /// <summary>With <see cref="InPlace"/>: how many pixels turned to or from water.</summary>
        internal int ChangedPixels { get; private set; }
        /// <summary>With <see cref="InPlace"/>: how many pixels it looked at to find the ones that turned.</summary>
        internal int ScannedPixels { get; private set; }
        /// <summary>With <see cref="InPlace"/>: the 32 x 32 blocks that changed (for uploading only those).</summary>
        internal bool[] ChangedBlocks { get; private set; }

        /// <param name="ground">Reads the ground on the worker instead of <paramref name="sample"/>, when there is one.</param>
        /// <param name="buffers">Arrays from a finished job of the same size to fill again, instead of allocating.</param>
        internal BakeJob(int generation, MapRaster raster, Func<int, int, (byte layer, float height)> sample,
                         MapStyle style, IReadOnlyList<IReadOnlyList<Vector2>> polygons, Func<bool> stillValid = null,
                         bool buildMips = false, BakeBuffers buffers = null,
                         ICoverPass cover = null, bool fullCompose = false, GroundReader ground = null)
        {
            _ground = ground;
            _cover = cover;
            _fullCompose = fullCompose;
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

        internal void Cancel()
        {
            _cancelled = true;
            _cover?.Cancel();
        }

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
            if (_sample != null && (_ground != null || !Raster.SamplesReady))
            {
                foreach (bool _ in RunOnWorker(MakeSamples))
                    yield return true;
                if (Gone() || Error != null) yield break;
            }

            int w = Raster.Width;
            BigArray<byte> layers = _sample != null ? Raster.Layer : null;
            BigArray<float> heights = _sample != null ? Raster.Height : null;
            BigArray<bool> sampled = _sample != null ? Raster.Sampled : null;
            // A null sampler reuses the raster's samples (a new water level only needs new colours).
            for (int y = 0; _sample != null && _ground == null && y < Raster.Rows; y++)
            {
                // A row can be slow (the game's lookups cost more on some holes), so the budget is checked within it.
                int x = 0;
                while (x < w)
                {
                    if (Gone()) yield break;
                    x = SampleSpan(y, x, w, layers, heights, sampled, budget, budgetMs);
                    if (x < 0) yield break;
                    if (budget.Elapsed.TotalMilliseconds >= budgetMs)
                        yield return true;
                }
            }

            if (Gone()) yield break;
            if (_cover != null)
            {
                // The foreach disposes the pass's steps if this enumerator is disposed early.
                foreach (bool _ in _cover.Steps(budget, budgetMs))
                {
                    if (Gone())
                    {
                        _cover.Cancel();
                        yield break;
                    }
                    yield return true;
                }
                if (_cover.Error != null)
                {
                    Error = _cover.Error;
                    yield break;
                }
                if (Gone())
                {
                    _cover.Cancel();
                    yield break;
                }
            }

            foreach (bool _ in RunOnWorker(Compose))
                yield return true;
            if (Gone() || Error != null) yield break;
            Output = _workerOutput;
            Mips = _workerMips;
            InPlace = _workerInPlace;
            ChangedPixels = _workerChanged;
            ScannedPixels = _workerScanned;
            ChangedBlocks = _workerBlocks;
            Completed = true;
        }

        /// <summary>Worker: the arrays for the samples, and the samples themselves where they can be read here.</summary>
        private void MakeSamples()
        {
            Raster.EnsureSamples();
            for (int y = 0; _ground != null && y < Raster.Rows && !_cancelled; y++)
                if (!_ground.Row(Raster, y))
                    _cancelled = true; // the game is unloading the hole
        }

        /// <summary>
        /// Samples row <paramref name="y"/> from <paramref name="x"/> until the row ends or the budget is spent;
        /// returns where it stopped, or -1 (with <see cref="Error"/> set) when the sampler throws, which most likely
        /// means a game update changed what it reads. The job then ends without completing.
        /// </summary>
        private int SampleSpan(int y, int x, int w, BigArray<byte> layers, BigArray<float> heights, BigArray<bool> sampled, Stopwatch budget, float budgetMs)
        {
            try
            {
                while (x < w)
                {
                    (byte layer, float height) = _sample(x, y);
                    int i = y * w + x;
                    layers[i] = layer;
                    heights[i] = height;
                    sampled[i] = layer != MapRaster.NoTerrain;
                    x++;
                    if ((x & 15) == 0 && budget.Elapsed.TotalMilliseconds >= budgetMs)
                        break;
                }
                return x;
            }
            catch (Exception e)
            {
                Error = e;
                return -1;
            }
        }

        /// <summary>Runs <paramref name="work"/> on a worker, yielding once a frame until it is done.</summary>
        private IEnumerable<bool> RunOnWorker(Action work)
        {
            _workerDone = false;
            _workerError = null;
            Raster.SetBusy(true);
            Workers.Run(() =>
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
            int n = Raster.Width * Raster.Rows;
            BigArray<Color32> shown = _buffers?.Output;
            if (_sample == null && !_fullCompose && shown != null && shown.Length == n && Raster.CanRecolourInPlace(_style, shown))
            {
                int changed = Raster.RecolourInPlace(_style, shown, () => _cancelled);
                if (changed < 0)
                    return; // cancelled: the raster now asks for a full recolour next time
                BigArray<Color32>[] patched = null;
                if (_buildMips)
                {
                    patched = _buffers.Mips;
                    if (MipChain.Fits(patched, Raster.Width, Raster.Rows))
                        MipChain.Update(patched, shown, Raster.Width, Raster.Rows, Raster.DirtyBlocks);
                    else
                        patched = MipChain.Build(shown, Raster.Width, Raster.Rows, patched);
                }
                if (Raster.DirtyBlocks != null)
                {
                    _workerBlocks = (bool[])Raster.DirtyBlocks.Clone(); // what the upload must copy
                    Array.Clear(Raster.DirtyBlocks, 0, Raster.DirtyBlocks.Length);
                }
                _workerOutput = shown;
                _workerMips = patched;
                _workerInPlace = true;
                _workerChanged = changed;
                _workerScanned = Raster.LastScanned;
                return;
            }

            Raster.ClearBoundary();
            if (_polygons != null)
                foreach (Vector2[] polygon in _polygons)
                    Raster.DrawBoundary(polygon);
            BigArray<Color32> output = _buffers?.Output != null && _buffers.Output.Length == n ? _buffers.Output : new BigArray<Color32>(n);
            foreach (bool _ in Raster.ComposeSteps(_style, output, WorkerRowsPerCheck))
                if (_cancelled)
                    return;
            BigArray<Color32>[] mips = null;
            if (_buildMips)
                mips = MipChain.Build(output, Raster.Width, Raster.Rows, _buffers?.Mips);
            _workerOutput = output;
            _workerMips = mips;
        }
    }

    /// <summary>A finished picture's arrays, handed to the next job of the same size to fill again.</summary>
    internal sealed class BakeBuffers
    {
        internal readonly BigArray<Color32> Output;
        internal readonly BigArray<Color32>[] Mips;

        internal BakeBuffers(BigArray<Color32> output, BigArray<Color32>[] mips)
        {
            Output = output;
            Mips = mips;
        }
    }

    /// <summary>Mipmap levels made on the CPU (off the main thread), the sizes Unity expects.</summary>
    internal static class MipChain
    {
        private const int BlockShift = 5; // 32 px blocks
        internal const int BlockSize = 1 << BlockShift;

        internal static int BlocksAcross(int size) => (size + (1 << BlockShift) - 1) >> BlockShift;

        /// <summary>Marks the blocks covering pixels x0..x1, y0..y1 (inclusive) of a picture <paramref name="width"/> wide.</summary>
        internal static void MarkDirty(bool[] blocks, int width, int x0, int y0, int x1, int y1)
        {
            int across = BlocksAcross(width);
            for (int by = Math.Max(0, y0) >> BlockShift; by <= y1 >> BlockShift; by++)
            for (int bx = Math.Max(0, x0) >> BlockShift; bx <= x1 >> BlockShift; bx++)
                blocks[by * across + bx] = true;
        }

        /// <summary>Whether <paramref name="levels"/> is a full chain for a picture of this size (as Build makes).</summary>
        internal static bool Fits(BigArray<Color32>[] levels, int width, int height)
        {
            if (levels == null)
                return false;
            int w = width, h = height, k = 0;
            while (w > 1 || h > 1)
            {
                w = Math.Max(1, w >> 1);
                h = Math.Max(1, h >> 1);
                if (k >= levels.Length || levels[k] == null || levels[k].Length != w * h)
                    return false;
                k++;
            }
            return k == levels.Length;
        }

        /// <summary>
        /// Recomputes, in every level, only the pixels under the marked blocks of <paramref name="pixels"/>, exactly as
        /// <see cref="Build"/> would. The blocks are left marked (the caller clears them).
        /// </summary>
        internal static void Update(BigArray<Color32>[] levels, BigArray<Color32> pixels, int width, int height, bool[] blocks)
        {
            int across = BlocksAcross(width), down = BlocksAcross(height);
            BigArray<Color32> src = pixels;
            int w = width, h = height;
            for (int k = 0; k < levels.Length; k++)
            {
                int nw = Math.Max(1, w >> 1), nh = Math.Max(1, h >> 1), shift = k + 1;
                BigArray<Color32> dst = levels[k];
                for (int by = 0; by < down; by++)
                for (int bx = 0; bx < across; bx++)
                {
                    if (!blocks[by * across + bx])
                        continue;
                    int xs = (bx << BlockShift) >> shift, xe = Math.Min(nw - 1, ((bx << BlockShift) + (1 << BlockShift) - 1) >> shift);
                    int ys = (by << BlockShift) >> shift, ye = Math.Min(nh - 1, ((by << BlockShift) + (1 << BlockShift) - 1) >> shift);
                    for (int y = ys; y <= ye; y++)
                    {
                        int y0 = Math.Min(y * 2, h - 1), y1 = Math.Min(y * 2 + 1, h - 1);
                        for (int x = xs; x <= xe; x++)
                        {
                            int x0 = Math.Min(x * 2, w - 1), x1 = Math.Min(x * 2 + 1, w - 1);
                            Color32 a = src[y0 * w + x0], b = src[y0 * w + x1], c = src[y1 * w + x0], d = src[y1 * w + x1];
                            dst[y * nw + x] = new Color32((byte)((a.r + b.r + c.r + d.r + 2) >> 2), (byte)((a.g + b.g + c.g + d.g + 2) >> 2),
                                                          (byte)((a.b + b.b + c.b + d.b + 2) >> 2), (byte)((a.a + b.a + c.a + d.a + 2) >> 2));
                        }
                    }
                }
                src = dst;
                w = nw;
                h = nh;
            }
        }

        /// <summary>
        /// Levels 1.. for a <paramref name="width"/> x <paramref name="height"/> picture (bottom row first): each half
        /// the last (rounded down, at least 1), each pixel the average of the 2 x 2 it covers. Arrays in
        /// <paramref name="reuse"/> of the right sizes are filled instead of new ones.
        /// </summary>
        internal static BigArray<Color32>[] Build(BigArray<Color32> pixels, int width, int height, BigArray<Color32>[] reuse = null)
        {
            var levels = new List<BigArray<Color32>>();
            BigArray<Color32> src = pixels;
            int w = width, h = height;
            while (w > 1 || h > 1)
            {
                int nw = Math.Max(1, w >> 1), nh = Math.Max(1, h >> 1);
                int k = levels.Count;
                BigArray<Color32> dst = reuse != null && k < reuse.Length && reuse[k] != null && reuse[k].Length == nw * nh ? reuse[k] : new BigArray<Color32>(nw * nh);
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
