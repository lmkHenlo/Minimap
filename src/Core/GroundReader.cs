using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Minimap
{
    /// <summary>One of a hole's terrains, as the game's own arrays hold it.</summary>
    internal struct GroundPiece
    {
        /// <summary>Where it is found: a point on its edge belongs to it.</summary>
        internal float MinX, MinZ, MaxX, MaxZ;
        /// <summary>Its place among the terrains, which are all the same size.</summary>
        internal int Column, Row;
        internal Vector2 Corner, Size;
        internal float BaseHeight, HeightScale;

        /// <summary>Heights (0..1, a square of this many each way), from here on in the array of them all.</summary>
        internal int HeightsAcross, HeightStart;
        /// <summary>How much of each ground type there is at each of these points, all the types of one point together.</summary>
        internal int LayersAcross, LayersUp, Kinds, LayerStart;
        /// <summary>World heights of the pieces of ground laid over it, on the same grid of points; column by column.</summary>
        internal int RaisedColumn, RaisedRow, RaisedColumns, RaisedRows, RaisedStart;

        /// <summary>Whether its heights and ground types lie inside arrays this long (the raised ground may reach past its own, as it does on some snow holes).</summary>
        internal bool Fits(long heights, long layers) =>
            HeightsAcross > 1 && LayersAcross > 1 && LayersUp > 1 && Kinds > 0 && Kinds < 255 && Size.x > 0f && Size.y > 0f &&
            HeightStart >= 0 && HeightStart + (long)HeightsAcross * HeightsAcross <= heights &&
            LayerStart >= 0 && LayerStart + (long)LayersAcross * LayersUp * Kinds <= layers;
    }

    /// <summary>
    /// Gives the ground type and height of a hole's points from the arrays the game keeps them in, on any thread: the same
    /// answers as its own lookups (<see cref="TerrainSampler.Sample"/>), which only work on the main thread and took
    /// most of a map's time there. Only reads. The arrays are the game's, freed when it unloads the hole: nothing reads
    /// them once <see cref="Close"/> has returned.
    /// </summary>
    internal sealed unsafe class GroundReader
    {
        /// <summary>Where the game's lookups are asked from: raised ground above this is not seen.</summary>
        internal const float From = 1000f;
        private const float RaisedMargin = 0.1f;

        private readonly GroundPiece[] _pieces;
        private readonly Vector2 _size;
        private readonly byte[] _kindOfLayer;
        private readonly bool _raisedToo;
        private readonly float* _heights, _layers, _raised;
        private readonly int _raisedLength;
        private int _reading, _closed;

        /// <param name="size">The size every terrain has.</param>
        /// <param name="kindOfLayer">The game's number for each of the level's own ground types.</param>
        /// <param name="raisedToo">Heights of the ground laid over the terrain too.</param>
        internal GroundReader(IReadOnlyList<GroundPiece> pieces, Vector2 size, byte[] kindOfLayer, bool raisedToo, float* heights, float* layers, float* raised, int raisedLength)
        {
            _pieces = new List<GroundPiece>(pieces).ToArray();
            _size = size;
            _kindOfLayer = kindOfLayer;
            _raisedToo = raisedToo;
            _heights = heights;
            _layers = layers;
            _raised = raised;
            _raisedLength = raised == null ? 0 : raisedLength;
        }

        internal bool Closed => Volatile.Read(ref _closed) != 0;

        /// <summary>After this nothing is read any more; waits for a row being read, a fraction of a millisecond.</summary>
        internal void Close()
        {
            Interlocked.Exchange(ref _closed, 1);
            var wait = new SpinWait();
            while (Volatile.Read(ref _reading) != 0)
                wait.SpinOnce();
        }

        private bool Enter()
        {
            Interlocked.Increment(ref _reading); // first, so that Close either waits for it or is seen here
            if (!Closed)
                return true;
            Interlocked.Decrement(ref _reading);
            return false;
        }

        /// <summary>Fills a row of a map; false once closed.</summary>
        internal bool Row(MapRaster into, int y)
        {
            if (!Enter())
                return false;
            try
            {
                BigArray<byte> layer = into.Layer;
                BigArray<float> height = into.Height;
                BigArray<bool> sampled = into.Sampled;
                int w = into.Width;
                for (int x = 0; x < w; x++)
                {
                    Vector2 c = into.PixelCentreWorld(x, y);
                    int i = y * w + x;
                    (layer[i], height[i]) = Read(c.x, c.y);
                    sampled[i] = layer[i] != MapRaster.NoTerrain;
                }
                return true;
            }
            finally
            {
                Interlocked.Decrement(ref _reading);
            }
        }

        /// <summary>One point; no terrain there once closed.</summary>
        internal (byte layer, float height) At(float x, float z)
        {
            if (!Enter())
                return (MapRaster.NoTerrain, TerrainSampler.NoHeight);
            try
            {
                return Read(x, z);
            }
            finally
            {
                Interlocked.Decrement(ref _reading);
            }
        }

        private (byte layer, float height) Read(float x, float z)
        {
            int on = -1;
            for (int k = 0; k < _pieces.Length && on < 0; k++)
                if (x >= _pieces[k].MinX && x <= _pieces[k].MaxX && z >= _pieces[k].MinZ && z <= _pieces[k].MaxZ)
                    on = k;
            if (on < 0)
                return (MapRaster.NoTerrain, TerrainSampler.NoHeight);
            float terrain = Terrain(ref _pieces[on], x, z), height = terrain;

            // The ground type and the raised ground are looked up by place, which is another terrain only on an edge.
            int column = Mathf.FloorToInt(x / _size.x), row = Mathf.FloorToInt(z / _size.y);
            if (_pieces[on].Column != column || _pieces[on].Row != row)
            {
                on = -1;
                for (int k = 0; k < _pieces.Length && on < 0; k++)
                    if (_pieces[k].Column == column && _pieces[k].Row == row)
                        on = k;
            }
            byte layer = 0;
            if (on >= 0)
            {
                ref GroundPiece p = ref _pieces[on];
                float fx = Mathf.Clamp(x - p.Corner.x, 0f, p.Size.x) / (p.Size.x / (p.LayersAcross - 1)), fz = Mathf.Clamp(z - p.Corner.y, 0f, p.Size.y) / (p.Size.y / (p.LayersUp - 1));
                int x0 = Mathf.FloorToInt(fx), z0 = Mathf.FloorToInt(fz);
                fx -= x0;
                fz -= z0;
                x0 = Math.Min(x0, p.LayersAcross - 1);
                z0 = Math.Min(z0, p.LayersUp - 1);
                int x1 = Math.Min(x0 + 1, p.LayersAcross - 1), z1 = Math.Min(z0 + 1, p.LayersUp - 1);
                int kind = Most(ref p, x0, z0, x1, z1, fx, fz);
                layer = kind < _kindOfLayer.Length ? _kindOfLayer[kind] : (byte)0;
                if (_raisedToo && p.RaisedColumns > 0 && p.RaisedRows > 0)
                {
                    x0 -= p.RaisedColumn;
                    x1 -= p.RaisedColumn;
                    z0 -= p.RaisedRow;
                    z1 -= p.RaisedRow;
                    if (x0 >= 0 && x1 < p.RaisedColumns && z0 >= 0 && z1 < p.RaisedRows)
                    {
                        float low = Blend(Raised(ref p, x0, z0), Raised(ref p, x1, z0), fx), high = Blend(Raised(ref p, x0, z1), Raised(ref p, x1, z1), fx);
                        float raised = Blend(low, high, fz);
                        if (raised >= terrain && raised <= From + RaisedMargin)
                            height = raised;
                    }
                }
            }
            return (layer, float.IsNaN(height) || float.IsInfinity(height) ? TerrainSampler.NoHeight : height);
        }

        /// <summary>Past the end of what the game has there is no raised ground, which it takes as a height of 0.</summary>
        private float Raised(ref GroundPiece p, int column, int row)
        {
            long at = p.RaisedStart + (long)column * p.RaisedRows + row;
            return at >= 0 && at < _raisedLength ? _raised[at] : 0f;
        }

        private static float Blend(float a, float b, float t) => a + t * (b - a);

        /// <summary>The terrain's own height, as the engine gives it: each square of four points is two triangles.</summary>
        private float Terrain(ref GroundPiece p, float x, float z)
        {
            int last = p.HeightsAcross - 1;
            float fx = Mathf.Clamp01((x - p.Corner.x) / p.Size.x) * last, fz = Mathf.Clamp01((z - p.Corner.y) / p.Size.y) * last;
            int x0 = Math.Min((int)fx, last), z0 = Math.Min((int)fz, last);
            fx -= x0;
            fz -= z0;
            int x1 = Math.Min(x0 + 1, last), z1 = Math.Min(z0 + 1, last);
            float* at = _heights + p.HeightStart;
            float a = at[z0 * p.HeightsAcross + x0], d = at[z1 * p.HeightsAcross + x1], h;
            if (fx > fz)
            {
                float b = at[z0 * p.HeightsAcross + x1];
                h = a + (b - a) * fx + (d - b) * fz;
            }
            else
            {
                float c = at[z1 * p.HeightsAcross + x0];
                h = a + (d - c) * fx + (c - a) * fz;
            }
            return p.BaseHeight + h * p.HeightScale;
        }

        /// <summary>The ground type there is most of; of two as much, the later one.</summary>
        private int Most(ref GroundPiece p, int x0, int z0, int x1, int z1, float fx, float fz)
        {
            int kinds = p.Kinds, found = 0;
            float* at = _layers + p.LayerStart;
            float* a = at + (z0 * p.LayersAcross + x0) * kinds, b = at + (z0 * p.LayersAcross + x1) * kinds;
            float* c = at + (z1 * p.LayersAcross + x0) * kinds, d = at + (z1 * p.LayersAcross + x1) * kinds;
            float most = float.MinValue;
            for (int k = 0; k < kinds; k++)
            {
                float share = Blend(Blend(a[k], b[k], fx), Blend(c[k], d[k], fx), fz);
                if (share >= most)
                {
                    most = share;
                    found = k;
                }
            }
            return found;
        }
    }
}
