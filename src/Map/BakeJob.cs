using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// One hole's map, worked out a little per frame: sample the ground row by row, add the boundary, then
    /// compose the colours. Pure (the sampler is passed in), so it is tested without the game.
    /// </summary>
    internal sealed class BakeJob
    {
        private const int ComposeRowsPerStep = 4;

        internal readonly int Generation;
        internal readonly MapRaster Raster;
        private readonly Func<int, int, (byte layer, float height)> _sample;
        private readonly MapStyle _style;
        private readonly IReadOnlyList<IReadOnlyList<Vector2>> _polygons;
        private readonly Func<bool> _stillValid;

        internal bool Cancelled { get; private set; }
        internal bool Completed { get; private set; }
        /// <summary>The finished image (Raster.Width x Raster.Rows, bottom row first), or null until completed.</summary>
        internal Color32[] Output { get; private set; }

        internal BakeJob(int generation, MapRaster raster, Func<int, int, (byte layer, float height)> sample,
                         MapStyle style, IReadOnlyList<IReadOnlyList<Vector2>> polygons, Func<bool> stillValid = null)
        {
            _stillValid = stillValid;
            Generation = generation;
            Raster = raster;
            _sample = sample;
            _style = style;
            _polygons = polygons;
        }

        internal void Cancel() => Cancelled = true;

        /// <summary>Cancels when the hole or its terrain has gone (checked once per row and per step).</summary>
        private bool Gone()
        {
            if (!Cancelled && _stillValid != null && !_stillValid())
                Cancelled = true;
            return Cancelled;
        }

        /// <summary>
        /// Each step runs until <paramref name="budget"/> (restarted by the caller every frame) passes
        /// <paramref name="budgetMs"/>, then yields. Stops at once when cancelled.
        /// </summary>
        internal IEnumerable<bool> Steps(Stopwatch budget, float budgetMs)
        {
            int w = Raster.Width;
            // A null sampler reuses the raster's samples (a new water level only needs new colours).
            for (int y = 0; _sample != null && y < Raster.Rows; y++)
            {
                if (Gone()) yield break;
                for (int x = 0; x < w; x++)
                {
                    (byte layer, float height) = _sample(x, y);
                    int i = y * w + x;
                    Raster.Layer[i] = layer;
                    Raster.Height[i] = height;
                    Raster.Sampled[i] = layer != MapRaster.NoTerrain;
                }
                if (budget.Elapsed.TotalMilliseconds >= budgetMs)
                    yield return true;
            }

            if (Gone()) yield break;
            Raster.ClearBoundary();
            if (_polygons != null)
                foreach (IReadOnlyList<Vector2> polygon in _polygons)
                    Raster.DrawBoundary(polygon);

            var output = new Color32[w * Raster.Rows];
            foreach (bool _ in Raster.ComposeSteps(_style, output, ComposeRowsPerStep))
            {
                if (Gone()) yield break;
                if (budget.Elapsed.TotalMilliseconds >= budgetMs)
                    yield return true;
            }
            if (Gone()) yield break;
            Output = output;
            Completed = true;
        }
    }
}
