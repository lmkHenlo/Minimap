using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Finds the roofs, ceilings and overhangs of a hole, once, before its first overhead render: on a coarse grid it
    /// looks straight down through everything solid, a surface at a time, and up from each one for what is over it
    /// (batches of rays on the game's job threads, within the frame budget), and across for walls between them, then works
    /// out where the view is cut open on a worker (<see cref="RoofPlan"/>). Only reads the scene. A failure just leaves the
    /// view uncut (<see cref="Error"/>).
    /// </summary>
    internal sealed class RoofScan
    {
        private const int BatchSize = 16384, MinCommandsPerJob = 256, CheckEvery = 256;
        /// <summary>Most cells in the grid; bigger holes get bigger cells.</summary>
        private const float MaxCells = 400000f;
        /// <summary>Most surfaces looked through at one cell (touching ones are passed over, not kept).</summary>
        private const int MaxDepth = 20;
        private const float Reach = 1000f, Below = 0.05f, Above = 0.2f;

        private readonly RoofColumns _columns;
        private readonly QueryParameters _query, _floorOnly, _terrainOnly;
        private readonly float _top;
        private readonly int _terrain;
        private readonly List<Vector3> _seeds;
        private readonly float _water;
        private readonly List<WaterPool> _pools;
        private readonly Vector2[][] _boundary;
        private readonly IEnumerator<bool> _steps;
        private readonly Stopwatch _budget = new Stopwatch();
        private readonly Stopwatch _total = Stopwatch.StartNew();
        private float _budgetMs;

        private NativeArray<RaycastCommand> _rays;
        private NativeArray<RaycastHit> _hits;
        private JobHandle _job;
        private bool _scheduled;
        private volatile bool _worked;
        private volatile Exception _workError;

        internal readonly int Generation;
        internal bool Done { get; private set; }
        internal Exception Error { get; private set; }
        /// <summary>Where to cut the view; null when nothing is covered (or it failed).</summary>
        internal RoofMap Roofs { get; private set; }
        /// <summary>The hole's ground on the scan's grid, once done; null if it failed.</summary>
        internal GroundGrid Ground
        {
            get
            {
                if (_ground == null && Done && Error == null && _columns.Floor != null)
                    _ground = new GroundGrid(_columns.Origin, _columns.Cell, _columns.Columns, _columns.Rows, _columns.Floor);
                return _ground;
            }
        }
        private GroundGrid _ground;
        internal double Seconds => _total.Elapsed.TotalSeconds;

        /// <param name="solid">The layers of solid scenery.</param>
        /// <param name="raised">The layers of the pieces of ground laid over the terrain (platforms, bridges, some rocks).</param>
        /// <param name="terrain">The terrain's layers.</param>
        /// <param name="top">The height to look down from (the overhead camera's).</param>
        /// <param name="water">The main level of the water or lava at its highest; <paramref name="pools"/> have their own.</param>
        internal RoofScan(int generation, Rect world, int solid, int raised, int terrain, float top, List<Vector3> seeds, float water,
                          IReadOnlyList<WaterPool> pools, IReadOnlyList<IReadOnlyList<Vector2>> boundary)
        {
            Generation = generation;
            float cell = CellFor(world.width, world.height);
            _columns = new RoofColumns(world.min, cell, Mathf.Max(1, Mathf.CeilToInt(world.width / cell)), Mathf.Max(1, Mathf.CeilToInt(world.height / cell)), later: true);
            _query = new QueryParameters(solid | raised | terrain, false, QueryTriggerInteraction.Ignore, false);
            _floorOnly = new QueryParameters(terrain | raised, false, QueryTriggerInteraction.Ignore, false);
            _terrainOnly = new QueryParameters(terrain, false, QueryTriggerInteraction.Ignore, false);
            _top = top;
            _terrain = terrain;
            _seeds = seeds;
            _water = water;
            _pools = new List<WaterPool>(pools);
            // Copied: the hole's own lists are refilled on the main thread.
            _boundary = new Vector2[boundary?.Count ?? 0][];
            for (int k = 0; k < _boundary.Length; k++)
                _boundary[k] = new List<Vector2>(boundary[k]).ToArray();
            _steps = Steps().GetEnumerator();
        }

        /// <summary>1 m cells, larger on holes that would need too many.</summary>
        internal static float CellFor(float width, float height) => Mathf.Max(1f, Mathf.Sqrt(width * height / MaxCells));

        /// <summary>One frame's share of the work. Never throws.</summary>
        internal void Step(float budgetMs)
        {
            if (Done)
                return;
            _budgetMs = budgetMs;
            _budget.Restart();
            try
            {
                if (_steps.MoveNext())
                    return;
            }
            catch (Exception e)
            {
                Error = e;
                Roofs = null;
            }
            Release();
            Done = true;
        }

        /// <summary>Stops it and frees what it holds (hole change, shutdown).</summary>
        internal void Cancel()
        {
            Release();
            Done = true;
        }

        private bool OutOfTime => _budget.Elapsed.TotalMilliseconds >= _budgetMs;

        private IEnumerable<bool> Steps()
        {
            int columns = _columns.Columns, n = columns * _columns.Rows;
            _rays = new NativeArray<RaycastCommand>(BatchSize, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _hits = new NativeArray<RaycastHit>(BatchSize, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            BigList<int> active = null, found = null, next = null; // active: cells still being looked through
            BigArray<float> from = null, terrainAt = null; // from: where the next look down starts
            BigArray<byte> kept = null; // surfaces kept so far
            BigArray<bool> last = null; // the surface just found is the terrain: nothing is under it
            foreach (bool _ in OnWorker(() =>
            {
                _columns.Make();
                active = new BigList<int>(n);
                for (int i = 0; i < n; i++)
                    active.Add(i);
                found = new BigList<int>(n);
                next = new BigList<int>(n);
                from = BigArray<float>.Unset(n);
                from.Fill(_top);
                terrainAt = BigArray<float>.Unset(n);
                terrainAt.Fill(float.NegativeInfinity);
                kept = new BigArray<byte>(n);
                last = new BigArray<bool>(n);
            }))
                yield return true;

            // The ground first, on its own: whatever is tangled above it (roots, rubble), it is known. The terrain, and the
            // highest piece of ground laid over it.
            foreach (bool _ in Cast(active, from, null, (cell, hit) =>
            {
                if (hit.colliderEntityId.IsValid())
                    terrainAt[cell] = _columns.Ground[cell] = hit.point.y;
            }, _terrainOnly))
                yield return true;
            foreach (bool _ in Cast(active, from, null, (cell, hit) =>
            {
                if (hit.colliderEntityId.IsValid())
                    _columns.Ground[cell] = hit.point.y;
            }, _floorOnly))
                yield return true;

            for (int depth = 0; depth < MaxDepth && active.Count > 0; depth++)
            {
                found.Clear();
                next.Clear();
                foreach (bool _ in Cast(active, from, null, (cell, hit) =>
                {
                    if (!hit.colliderEntityId.IsValid())
                        return;
                    float y = hit.point.y;
                    bool terrain = (_terrain & (1 << hit.collider.gameObject.layer)) != 0;
                    last[cell] = terrain;
                    from[cell] = y;
                    found.Add(cell);
                }))
                    yield return true;

                {
                    foreach (bool _ in Cast(found, from, _top, (cell, hit) =>
                    {
                        float y = from[cell], under = hit.colliderEntityId.IsValid() ? hit.point.y : float.NaN;
                        bool open = under - y >= RoofPlan.MinClearance;
                        if (depth == 0)
                        {
                            // Something over the first surface seen from above: a ceiling that is solid only from below.
                            // Its own top is unknown, so the highest place stays empty.
                            if (!open)
                            {
                                _columns.Surface[cell * RoofColumns.Layers] = y;
                                _columns.OpenTerrain[cell] = last[cell];
                            }
                            kept[cell] = 1;
                        }
                        if (open)
                        {
                            int m = cell * RoofColumns.Layers + kept[cell]++;
                            _columns.Surface[m] = y;
                            _columns.Under[m] = under;
                        }
                        from[cell] = y - Below;
                        if (!last[cell] && kept[cell] < RoofColumns.Layers - 2)
                            next.Add(cell);
                    }))
                        yield return true;
                }
                (active, next) = (next, active);
            }

            // Where the look down ended before them, the ground and the terrain take the last places, kept free for them.
            foreach (BigArray<float> ground in new[] { _columns.Ground, terrainAt })
            {
                foreach (bool _ in OnWorker(() =>
                {
                    found.Clear();
                    for (int i = 0; i < n; i++)
                        if (kept[i] > 0 && !last[i] && !float.IsNegativeInfinity(ground[i]) && !_columns.Has(i, ground[i]))
                        {
                            from[i] = ground[i];
                            found.Add(i);
                        }
                }))
                    yield return true;
                foreach (bool _ in Cast(found, from, _top, (cell, hit) =>
                {
                    float under = hit.colliderEntityId.IsValid() ? hit.point.y : float.NaN;
                    if (under - from[cell] >= RoofPlan.MinClearance)
                        _columns.Insert(cell, from[cell], under);
                }))
                    yield return true;
            }

            // What a wall closes off (domes, towers, hollow rocks) is no roof over the ground.
            BigList<Crossing> doubtful = null;
            foreach (bool _ in OnWorker(() =>
            {
                doubtful = new BigList<Crossing>();
                foreach ((int a, int b, float at) in _columns.DoubtfulSteps())
                    doubtful.Add(new Crossing { From = a, To = b, At = at });
            }))
                yield return true;
            foreach (bool _ in LookAcross(doubtful))
                yield return true;

            foreach (bool _ in OnWorker(() =>
            {
                Roofs = RoofPlan.Make(_columns, _seeds, _water, _boundary, _pools);
                // Nothing else has these, so they needn't wait for a garbage collection.
                _columns.FreeSurfaces();
                foreach (IDisposable list in new IDisposable[] { active, found, next, from, terrainAt, kept, last, doubtful })
                    list.Dispose();
            }))
                yield return true;
        }

        private struct Crossing
        {
            internal int From, To;
            internal float At;
        }

        /// <summary>Runs work on a worker, yielding once a frame until it is done; its error is thrown here.</summary>
        private IEnumerable<bool> OnWorker(Action work)
        {
            _worked = false;
            Workers.Run(() =>
            {
                try { work(); }
                catch (Exception e) { _workError = e; }
                finally { _worked = true; }
            });
            while (!_worked)
                yield return true;
            if (_workError != null)
                throw _workError;
        }

        /// <summary>Looks across between neighbouring surfaces, from both sides (a shell may be solid from one only), and notes the walls.</summary>
        private IEnumerable<bool> LookAcross(BigList<Crossing> steps)
        {
            const int L = RoofColumns.Layers;
            for (int start = 0; start < steps.Count; start += BatchSize / 2)
            {
                int count = Math.Min(BatchSize / 2, steps.Count - start);
                for (int k = 0; k < count; k++)
                {
                    Crossing s = steps[start + k];
                    Vector3 a = Centre(s.From / L, s.At), b = Centre(s.To / L, s.At);
                    if (float.IsNaN(s.At))
                        a = b = Vector3.zero; // nothing leads across: no need to look
                    Vector3 way = (Centre(s.To / L, 0f) - Centre(s.From / L, 0f)) / _columns.Cell;
                    _rays[k * 2] = new RaycastCommand(a, way, _query, _columns.Cell);
                    _rays[k * 2 + 1] = new RaycastCommand(b, -way, _query, _columns.Cell);
                    if (k % CheckEvery == CheckEvery - 1 && OutOfTime)
                        yield return true;
                }
                foreach (bool _ in RunRays(count * 2))
                    yield return true;
                for (int k = 0; k < count; k++)
                {
                    Crossing s = steps[start + k];
                    if (float.IsNaN(s.At) || _hits[k * 2].colliderEntityId.IsValid() || _hits[k * 2 + 1].colliderEntityId.IsValid())
                        _columns.SetWall(s.From, s.To);
                    if (k % CheckEvery == CheckEvery - 1 && OutOfTime)
                        yield return true;
                }
            }
        }

        private Vector3 Centre(int cell, float y) =>
            new Vector3(_columns.Origin.x + (cell % _columns.Columns + 0.5f) * _columns.Cell, y, _columns.Origin.y + (cell / _columns.Columns + 0.5f) * _columns.Cell);

        /// <summary>Casts the first rays of the batch on the job threads and waits for them, a frame at a time.</summary>
        private IEnumerable<bool> RunRays(int count)
        {
            _job = RaycastCommand.ScheduleBatch(_rays.GetSubArray(0, count), _hits.GetSubArray(0, count), MinCommandsPerJob, 1, default);
            _scheduled = true;
            JobHandle.ScheduleBatchedJobs();
            do
                yield return true;
            while (!_job.IsCompleted);
            _job.Complete();
            _scheduled = false;
        }

        /// <summary>One ray per cell, down from its start height (or up from it, as far as <paramref name="upTo"/>), read back in order.</summary>
        private IEnumerable<bool> Cast(BigList<int> cells, BigArray<float> from, float? upTo, Action<int, RaycastHit> read, QueryParameters? only = null)
        {
            QueryParameters query = only ?? _query;
            for (int start = 0; start < cells.Count; start += BatchSize)
            {
                int count = Math.Min(BatchSize, cells.Count - start);
                for (int k = 0; k < count; k++)
                {
                    int cell = cells[start + k];
                    _rays[k] = upTo.HasValue
                        ? new RaycastCommand(Centre(cell, from[cell] + Above), Vector3.up, query, Mathf.Max(0.01f, upTo.Value - from[cell]))
                        : new RaycastCommand(Centre(cell, from[cell]), Vector3.down, query, Reach);
                    if (k % CheckEvery == CheckEvery - 1 && OutOfTime)
                        yield return true;
                }
                foreach (bool _ in RunRays(count))
                    yield return true;
                for (int k = 0; k < count; k++)
                {
                    read(cells[start + k], _hits[k]);
                    if (k % CheckEvery == CheckEvery - 1 && OutOfTime)
                        yield return true;
                }
            }
        }

        private void Release()
        {
            if (_scheduled)
            {
                _scheduled = false;
                _job.Complete();
            }
            if (_rays.IsCreated) _rays.Dispose();
            if (_hits.IsCreated) _hits.Dispose();
        }
    }
}
