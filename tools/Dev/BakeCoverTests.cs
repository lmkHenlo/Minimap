using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The bake job's optional cover phase: it runs between sampling and composing, and is cancelled and released cleanly.</summary>
    internal static partial class Tests
    {
        /// <summary>A cover pass that stamps one structure, yields twice, and records whether it was cancelled and released.</summary>
        private sealed class FakeCoverPass : ICoverPass
        {
            internal MapRaster Raster;
            internal Exception Fail;
            internal bool Cancelled, Released, Started;
            public Exception Error { get; private set; }
            public void Cancel() { Cancelled = true; Released = true; }

            public IEnumerable<bool> Steps(Stopwatch budget, float budgetMs)
            {
                Started = true;
                try
                {
                    yield return true;
                    if (Fail != null) { Error = Fail; yield break; }
                    Raster.StampCover(new Vector2(16f, 16f), 3f, CoverKind.Structure, 100);
                    yield return true;
                }
                finally
                {
                    Released = true;
                }
            }
        }

        private static void BakeCoverTests()
        {
            var style = new MapStyle { WaterHeight = -50f, WaterType = OutOfBoundsHazard.Water, Foliage = true, Structures = true };
            Func<int, int, (byte, float)> ground = (x, y) => ((byte)1, 1f);
            int centre = 16 * 32 + 16;

            var groundJob = new BakeJob(1, new MapRaster(32, 32, 1f, Vector2.zero), ground, style, null);
            RunToEnd(groundJob, 1000f, out _);

            var raster = new MapRaster(32, 32, 1f, Vector2.zero);
            var pass = new FakeCoverPass { Raster = raster };
            var withPass = new BakeJob(1, raster, ground, style, null, cover: pass);
            RunToEnd(withPass, 1000f, out _);
            Check(withPass.Completed && pass.Released && !pass.Cancelled && raster.Cover[centre] == (byte)CoverKind.Structure,
                  "the pass runs between sampling and composing");
            Check(groundJob.Completed && withPass.Output != null && !Same(withPass.Output[centre], groundJob.Output[centre]),
                  "the composed picture shows the cover");

            var failRaster = new MapRaster(32, 32, 1f, Vector2.zero);
            var boom = new InvalidOperationException("pass failed");
            var failPass = new FakeCoverPass { Raster = failRaster, Fail = boom };
            var failing = new BakeJob(1, failRaster, ground, style, null, cover: failPass);
            RunToEnd(failing, 1000f, out _);
            Check(!failing.Completed && ReferenceEquals(failing.Error, boom) && failing.Output == null,
                  "a failing pass ends the job without a picture");

            Check(MapBuilder.CoverPassFailed(failing.Error, failPass), "the pass's own error turns trees and structures off");
            var sampleBoom = new InvalidOperationException("sampling failed");
            var otherRaster = new MapRaster(32, 32, 1f, Vector2.zero);
            var okPass = new FakeCoverPass { Raster = otherRaster };
            var otherFail = new BakeJob(1, otherRaster, (x, y) => throw sampleBoom, style, null, cover: okPass);
            RunToEnd(otherFail, 1000f, out _);
            Check(otherFail.Error != null && !MapBuilder.CoverPassFailed(otherFail.Error, okPass) && !MapBuilder.CoverPassFailed(null, okPass) &&
                  !MapBuilder.CoverPassFailed(otherFail.Error, null),
                  "any other error in a cover job is a map failure, not a cover one");

            var cancelRaster = new MapRaster(32, 32, 1f, Vector2.zero);
            var cancelPass = new FakeCoverPass { Raster = cancelRaster };
            var cancelJob = new BakeJob(1, cancelRaster, ground, style, null, cover: cancelPass);
            IEnumerator<bool> it = cancelJob.Steps(new Stopwatch(), 1000f).GetEnumerator();
            for (int k = 0; k < 100000 && !cancelPass.Started && it.MoveNext(); k++) System.Threading.Thread.Sleep(0);
            Check(cancelPass.Started && !cancelPass.Released, "the pass is mid-run before the job is cancelled");
            cancelJob.Cancel();
            bool more = it.MoveNext();
            Check(!more && !cancelJob.Completed && cancelPass.Cancelled && cancelPass.Released,
                  "cancelling the job cancels and releases the pass");

            // Dropping the job's steps early disposes the pass's enumerator, which releases the pass.
            var dropRaster = new MapRaster(32, 32, 1f, Vector2.zero);
            var dropPass = new FakeCoverPass { Raster = dropRaster };
            var dropJob = new BakeJob(1, dropRaster, ground, style, null, cover: dropPass);
            IEnumerator<bool> dit = dropJob.Steps(new Stopwatch(), 1000f).GetEnumerator();
            for (int k = 0; k < 100000 && !dropPass.Started && dit.MoveNext(); k++) System.Threading.Thread.Sleep(0);
            dit.Dispose();
            Check(dropPass.Started && dropPass.Released && !dropPass.Cancelled, "disposing the job's steps early releases the pass");

            // The hole going away mid pass cancels the pass too.
            bool valid = true;
            var goneRaster = new MapRaster(32, 32, 1f, Vector2.zero);
            var gonePass = new FakeCoverPass { Raster = goneRaster };
            var goneJob = new BakeJob(1, goneRaster, ground, style, null, () => valid, cover: gonePass);
            IEnumerator<bool> git = goneJob.Steps(new Stopwatch(), 1000f).GetEnumerator();
            for (int k = 0; k < 100000 && !gonePass.Started && git.MoveNext(); k++) System.Threading.Thread.Sleep(0);
            valid = false;
            git.MoveNext();
            Check(gonePass.Cancelled && !goneJob.Completed, "a hole that goes away mid pass cancels the pass");

            var full = new BakeJob(1, raster, null, style, null, buffers: new BakeBuffers(withPass.Output, withPass.Mips), fullCompose: true);
            RunToEnd(full, 1000f, out _);
            Check(full.Completed && !full.InPlace, "fullCompose never patches in place");
        }
    }
}
