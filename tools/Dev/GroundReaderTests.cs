using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Minimap.Dev
{
    internal static partial class Tests
    {
        /// <summary>Two terrains side by side, made up, with ground laid over one of them.</summary>
        private sealed unsafe class MadeUpTerrain
        {
            internal const int Heights = 33, Layers = 32, Kinds = 3, RaisedColumns = 11, RaisedRows = 7;
            internal readonly BigArray<float> Height = new BigArray<float>(2 * Heights * Heights), Layer = new BigArray<float>(2 * Layers * Layers * Kinds), Raised = new BigArray<float>(RaisedColumns * RaisedRows);
            internal readonly List<GroundPiece> Pieces = new List<GroundPiece>();
            internal static readonly Vector2 Size = new Vector2(100f, 100f);

            internal MadeUpTerrain()
            {
                var rng = new System.Random(3);
                for (int i = 0; i < Height.Length; i++) Height[i] = (float)rng.NextDouble();
                for (int i = 0; i < Layer.Length; i++) Layer[i] = rng.Next(256) / 255f;
                for (int i = 0; i < Raised.Length; i++) Raised[i] = i % 13 == 4 ? float.MinValue : 15f + 30f * (float)rng.NextDouble();
                for (int k = 0; k < 2; k++)
                    Pieces.Add(new GroundPiece
                    {
                        MinX = 100f * k, MinZ = -100f, MaxX = 100f * k + 100f, MaxZ = 0f, Column = k, Row = -1,
                        Corner = new Vector2(100f * k, -100f), Size = Size, BaseHeight = 5f, HeightScale = 40f,
                        HeightsAcross = Heights, HeightStart = k * Heights * Heights,
                        LayersAcross = Layers, LayersUp = Layers, Kinds = Kinds, LayerStart = k * Layers * Layers * Kinds,
                        RaisedColumn = 9, RaisedRow = 14, RaisedColumns = k == 0 ? RaisedColumns : 0, RaisedRows = k == 0 ? RaisedRows : 0,
                    });
            }

            internal GroundReader Reader(bool raisedToo = true, int raisedLength = -1) =>
                new GroundReader(Pieces, Size, new byte[] { 7, 9, 4 }, raisedToo, Height.Pointer, Layer.Pointer, Raised.Pointer, raisedLength < 0 ? Raised.Length : raisedLength);

            /// <summary>The same answers worked out the long way round.</summary>
            internal (byte, float) Expected(float x, float z)
            {
                if (x < 0f || x > 200f || z < -100f || z > 0f) return (255, -10000f);
                int k = x < 100f || x == 100f ? 0 : 1;
                double u = (x - 100.0 * k) / 100.0 * (Heights - 1), v = (z + 100.0) / 100.0 * (Heights - 1);
                int i = Math.Min((int)u, Heights - 2), j = Math.Min((int)v, Heights - 2);
                double H(int a, int b) => Height[(k * Heights + b) * Heights + a];
                double fu = u - i, fv = v - j;
                double terrain = 5.0 + 40.0 * (fu > fv ? H(i, j) * (1 - fu) + H(i + 1, j) * (fu - fv) + H(i + 1, j + 1) * fv : H(i, j) * (1 - fv) + H(i, j + 1) * (fv - fu) + H(i + 1, j + 1) * fu);

                u = (x - 100.0 * k) / 100.0 * (Layers - 1);
                v = (z + 100.0) / 100.0 * (Layers - 1);
                i = Math.Min((int)u, Layers - 2);
                j = Math.Min((int)v, Layers - 2);
                fu = u - i;
                fv = v - j;
                int most = 0;
                double best = double.MinValue;
                for (int c = 0; c < Kinds; c++)
                {
                    double W(int a, int b) => Layer[((k * Layers + b) * Layers + a) * Kinds + c];
                    double share = (W(i, j) * (1 - fu) + W(i + 1, j) * fu) * (1 - fv) + (W(i, j + 1) * (1 - fu) + W(i + 1, j + 1) * fu) * fv;
                    if (share >= best) { best = share; most = c; }
                }
                if (k == 0 && i >= 9 && i + 1 < 9 + RaisedColumns && j >= 14 && j + 1 < 14 + RaisedRows)
                {
                    double R(int a, int b) => Raised[(a - 9) * RaisedRows + b - 14];
                    double raised = (R(i, j) * (1 - fu) + R(i + 1, j) * fu) * (1 - fv) + (R(i, j + 1) * (1 - fu) + R(i + 1, j + 1) * fu) * fv;
                    if (raised >= terrain) terrain = raised;
                }
                return (new byte[] { 7, 9, 4 }[most], (float)terrain);
            }
        }

        private static void GroundReaderTests()
        {
            var made = new MadeUpTerrain();
            GroundReader reader = made.Reader();
            var rng = new System.Random(8);
            int layers = 0, heights = 0, raised = 0, outside = 0;
            const int points = 20000;
            for (int k = 0; k < points; k++)
            {
                float x = (float)rng.NextDouble() * 220f - 10f, z = (float)rng.NextDouble() * 120f - 110f;
                (byte layer, float height) want = made.Expected(x, z), got = reader.At(x, z);
                if (got.layer == want.layer) layers++;
                if (Mathf.Abs(got.height - want.height) < 0.001f) heights++;
                if (want.height > made.Reader(false).At(x, z).height + 0.01f) raised++;
                if (want.layer == 255) outside++;
            }
            Check(layers >= points - 2 && heights >= points - 2, $"the ground reader gives the ground worked out by hand ({points - layers} types, {points - heights} heights differ)");
            Check(raised > 50 && outside > 1000, $"also on raised ground and outside the terrain ({raised}, {outside} points)");
            Check(reader.At(0f, -100f).layer != 255 && reader.At(200f, 0f).layer != 255 && reader.At(100f, 0f).layer != 255, "the terrain's own edge belongs to it");

            var map = new MapRaster(180, 90, 1f, new Vector2(5f, -95f));
            map.EnsureSamples();
            bool all = true;
            for (int y = 0; y < map.Rows; y++) all &= reader.Row(map, y);
            bool same = all;
            for (int i = 0; i < map.Layer.Length && same; i++)
            {
                Vector2 c = map.PixelCentreWorld(i % map.Width, i / map.Width);
                (byte layer, float height) at = reader.At(c.x, c.y);
                same = map.Layer[i] == at.layer && map.Height[i] == at.height && map.Sampled[i];
            }
            Check(same, "a map's rows are read as its points are");

            // The same map whether its ground is looked up point by point or read on the worker.
            var style = new MapStyle { WaterHeight = 12f, WaterType = OutOfBoundsHazard.Water, Hillshade = true };
            BigArray<Color32> Map(Func<int, int, (byte, float)> sample, GroundReader ground)
            {
                var job = new BakeJob(1, new MapRaster(180, 90, 1f, new Vector2(5f, -95f)), sample, style, null, ground: ground);
                var clock = new System.Diagnostics.Stopwatch();
                foreach (bool _ in job.Steps(clock, 5f)) Thread.Sleep(1);
                return job.Output;
            }
            BigArray<Color32> slow = Map((x, y) => reader.At(5f + x + 0.5f, -95f + y + 0.5f), null), quick = Map((x, y) => throw new Exception("not asked"), reader);
            Check(SameImage(slow, quick), "a map read on the worker is the same picture");

            Check(LiveTerrain.Differences(reader, new Rect(5f, -95f, 190f, 90f), (x, z) => reader.At(x, z)) == null, "a reader that agrees with the game is used");
            string why = LiveTerrain.Differences(reader, new Rect(5f, -95f, 190f, 90f), (x, z) => { var at = reader.At(x, z); return (at.layer, at.height + 0.5f); });
            Check(why != null && why.Contains("160 of 160"), $"one that doesn't is not ({why})");

            // Freed while it is being read: closing waits for the row in hand, and nothing is read afterwards.
            GroundReader shared = made.Reader();
            int rows = 0;
            bool stopped = false;
            var worker = new Thread(() =>
            {
                while (shared.Row(map, Interlocked.Increment(ref rows) % map.Rows)) { }
                stopped = true;
            });
            worker.Start();
            while (Volatile.Read(ref rows) < 20) Thread.Yield();
            shared.Close();
            Check(shared.Closed && !shared.Row(map, 0) && shared.At(50f, -50f).layer == 255, "nothing is read once it is closed");
            Check(worker.Join(5000) && stopped, "and a worker using it stops");
            var gone = new BakeJob(1, new MapRaster(20, 20, 1f, new Vector2(5f, -95f)), (x, y) => ((byte)1, 0f), style, null, ground: shared);
            foreach (bool _ in gone.Steps(new System.Diagnostics.Stopwatch(), 5f)) Thread.Sleep(1);
            Check(!gone.Completed && gone.Error == null, "a map whose hole is unloaded meanwhile is dropped, not half made");

            GroundPiece p = made.Pieces[1];
            Check(p.Fits(made.Height.Length, made.Layer.Length) && !p.Fits(made.Height.Length - 1, made.Layer.Length) && !p.Fits(made.Height.Length, made.Layer.Length - 1), "arrays shorter than the terrain needs are not read");
            // Seen on four snow holes: the raised ground's part is longer than its array. The game takes what is missing as 0.
            const int had = 5 * MadeUpTerrain.RaisedRows;
            GroundReader cut = made.Reader(true, had), none = made.Reader(false);
            float step = 100f / (MadeUpTerrain.Layers - 1);
            Vector2 At(int column, int row) => new Vector2((9 + column) * step, (14 + row) * step - 100f);
            bool before = true, past = true;
            for (int row = 1; row < MadeUpTerrain.RaisedRows - 1; row++)
            {
                Vector2 a = At(2, row), b = At(8, row);
                before &= cut.At(a.x, a.y) == reader.At(a.x, a.y);
                past &= cut.At(b.x, b.y) == none.At(b.x, b.y);
            }
            Check(before && past, "raised ground past the end of its array is no raised ground, the rest stays");
            GC.KeepAlive(made);
        }
    }
}
