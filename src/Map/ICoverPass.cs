using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Minimap
{
    /// <summary>
    /// The optional phase of a <see cref="BakeJob"/> between ground sampling and composing: finds what stands on the
    /// ground (trees, structures) and fills the raster's cover arrays. Runs on the main thread, never while a worker
    /// holds the raster.
    /// </summary>
    internal interface ICoverPass
    {
        /// <summary>
        /// Runs until <paramref name="budget"/> passes <paramref name="budgetMs"/>, then yields. Must release everything
        /// it holds when it finishes, is cancelled, or its enumerator is disposed early.
        /// </summary>
        IEnumerable<bool> Steps(Stopwatch budget, float budgetMs);

        /// <summary>Why the pass failed, if it did; the job then ends without completing.</summary>
        Exception Error { get; }

        /// <summary>Releases everything the pass holds at once. Safe to call more than once.</summary>
        void Cancel();
    }
}
