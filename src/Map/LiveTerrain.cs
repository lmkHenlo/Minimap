using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// The live hole's <see cref="GroundReader"/>, checked against the game's own lookups before it is used; without it the
    /// ground is looked up on the main thread as the game does, a little a frame. Main thread only.
    /// </summary>
    internal static class LiveTerrain
    {
        private const int PointsAcross = 16, PointsUp = 10;
        /// <summary>Points that may differ (on the line between two ground types), and how far apart heights may be (metres).</summary>
        private const int MostWrong = 1;
        private const float Near = 0.02f;

        private static GroundReader _reader;
        private static int _generation = -1;
        private static bool _said;

        /// <summary>Set once the game tells before it frees its terrain arrays: until then nothing may be read elsewhere.</summary>
        internal static bool Ready;

        /// <summary>The reader for this hole, or null when its ground has to be looked up on the main thread.</summary>
        internal static GroundReader For(int generation)
        {
            if (!Ready)
                return null;
            if (_generation == generation && (_reader == null || !_reader.Closed))
                return _reader;
            Close();
            _generation = generation;
            try
            {
                using (Hitches.Measure("checking the ground"))
                {
                    GroundReader made = Make(out string wrong);
                    wrong ??= Differences(made, HoleContext.BoundsWorld, TerrainSampler.Sample);
                    if (wrong == null)
                        _reader = made;
                    else
                        Say(wrong);
                }
            }
            catch (Exception e)
            {
                Ready = false; // most likely a game update changed what it reads
                Say($"{e.GetType().Name}: {e.Message}");
            }
            return _reader;
        }

        /// <summary>Nothing reads the game's arrays once this returns.</summary>
        internal static void Close()
        {
            _reader?.Close();
            _reader = null;
            _generation = -1;
        }

        private static void Say(string why)
        {
            if (_said)
                return;
            _said = true;
            Plugin.Log?.LogInfo($"The ground of {HoleContext.SceneName} is read on the main thread, which takes longer ({why}).");
        }

        /// <summary>Compares points all over the hole; null when they are the same.</summary>
        internal static string Differences(GroundReader reader, Rect world, Func<float, float, (byte layer, float height)> game)
        {
            int wrong = 0;
            string first = null;
            for (int k = 0; k < PointsAcross * PointsUp; k++)
            {
                float x = world.xMin + (k % PointsAcross + 0.37f) / PointsAcross * world.width, z = world.yMin + (k / PointsAcross + 0.61f) / PointsUp * world.height;
                (byte layer, float height) mine = reader.At(x, z), theirs = game(x, z);
                if (mine.layer == theirs.layer && Mathf.Abs(mine.height - theirs.height) <= Near)
                    continue;
                wrong++;
                first ??= string.Format(System.Globalization.CultureInfo.InvariantCulture, "at {0:0.0}, {1:0.0} the game has ground {2} at {3:0.00} m, not {4} at {5:0.00} m", x, z, theirs.layer, theirs.height, mine.layer, mine.height);
            }
            return wrong > MostWrong ? $"{first}; {wrong} of {PointsAcross * PointsUp} points" : null;
        }

        // Kept in its own method so that a missing game type fails here, inside the caller's try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static unsafe GroundReader Make(out string wrong)
        {
            wrong = null;
            Terrain[] terrains = TerrainManager.Terrains;
            NativeArray<float> heights = TerrainManager.AllTerrainHeights, layers = TerrainManager.AllTerrainLayerWeights, raised = TerrainManager.AllTerrainHeightOverrides;
            NativeHashMap<int2, TerrainManager.JobsTerrain> byPlace = TerrainManager.SpatiallyHashedJobsTerrains;
            NativeHashMap<int, int> kinds = TerrainManager.GlobalTerrainLayerIndicesPerLevelTerrainLayer;
            Vector2 size = TerrainManager.TerrainSize;
            if (terrains == null || terrains.Length == 0 || !heights.IsCreated || !layers.IsCreated || !byPlace.IsCreated || !kinds.IsCreated || size.x <= 0f || size.y <= 0f)
            {
                wrong = "it isn't there yet";
                return null;
            }
            var pieces = new List<GroundPiece>(terrains.Length);
            int most = 0;
            foreach (Terrain terrain in terrains)
            {
                TerrainData data = terrain != null ? terrain.terrainData : null;
                if (data == null)
                    continue; // as the game does
                Vector3 at = terrain.transform.position;
                var bounds = new Bounds(terrain.transform.TransformPoint(data.bounds.center), data.bounds.size);
                var place = new int2(Mathf.RoundToInt(at.x / size.x), Mathf.RoundToInt(at.z / size.y));
                if (!byPlace.TryGetValue(place, out TerrainManager.JobsTerrain t))
                {
                    wrong = $"a terrain at {at.x:0.#}, {at.z:0.#} of {size.x:0.#} x {size.y:0.#} m is not among the game's";
                    return null;
                }
                var piece = new GroundPiece
                {
                    MinX = bounds.min.x, MinZ = bounds.min.z, MaxX = bounds.max.x, MaxZ = bounds.max.z,
                    Column = place.x, Row = place.y,
                    Corner = new Vector2(t.worldMinCorner2d.x, t.worldMinCorner2d.y), Size = new Vector2(t.size2d.x, t.size2d.y),
                    BaseHeight = t.baseHeight, HeightScale = t.heightScale,
                    HeightsAcross = t.heightDataPointCount.x, HeightStart = t.heightStartIndex,
                    LayersAcross = t.layerDataPointCount.x, LayersUp = t.layerDataPointCount.y, Kinds = t.layerCount, LayerStart = t.layerWeightStartIndex,
                    RaisedColumn = t.overridesOrigin.x, RaisedRow = t.overridesOrigin.y, RaisedColumns = t.overridesSize.x, RaisedRows = t.overridesSize.y, RaisedStart = t.overridesStartIndex,
                };
                if (t.heightDataPointCount.x != t.heightDataPointCount.y || !piece.Fits(heights.Length, layers.Length))
                {
                    wrong = $"{t.heightDataPointCount.x} x {t.heightDataPointCount.y} heights from {t.heightStartIndex} of {heights.Length}, {piece.LayersAcross} x {piece.LayersUp} x {piece.Kinds} ground types from {piece.LayerStart} of {layers.Length}";
                    return null;
                }
                most = Mathf.Max(most, piece.Kinds);
                pieces.Add(piece);
            }
            var kindOfLayer = new byte[most];
            for (int k = 0; k < most; k++)
                kindOfLayer[k] = kinds.TryGetValue(k, out int kind) ? (byte)kind : (byte)0;
            return new GroundReader(pieces, size, kindOfLayer, TerrainSampler.HazardSkipReady,
                                    (float*)heights.GetUnsafeReadOnlyPtr(), (float*)layers.GetUnsafeReadOnlyPtr(), raised.IsCreated ? (float*)raised.GetUnsafeReadOnlyPtr() : null, raised.IsCreated ? raised.Length : 0);
        }
    }
}
