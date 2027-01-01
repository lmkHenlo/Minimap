using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Finds what stands on a hole's ground: for every sampled pixel, three rays straight down (tree leaves, solid
    /// scenery, raised pieces) cast in batches on the game's job threads, then one box query over the whole area that
    /// marks tree trunks and thin poles and removes anything networked or moving. Runs on the main thread within the
    /// frame budget; everything it holds is released when it finishes, fails, is cancelled or is dropped early.
    /// </summary>
    internal sealed class CoverSampler : ICoverPass
    {
        /// <summary>Most pixels cast in one batch (three rays each).</summary>
        internal const int BatchSize = 16384;

        /// <summary>Rays start this far (metres) above the highest ground.</summary>
        private const float RayLift = 200f;
        private const float RayDistance = 600f;
        /// <summary>Half the height (metres) of the box that looks for trunks, poles and moving things.</summary>
        private const float OverlapHalfHeight = 1000f;
        private const int MinCommandsPerJob = 256;
        /// <summary>The budget is checked after this many pixels.</summary>
        private const int CheckEvery = 256;
        /// <summary>The budget is checked after this many pixels while looking for the highest ground (a cheap loop).</summary>
        private const int ScanCheckEvery = 4096;
        /// <summary>The budget is checked after this many colliders (each walks its parents and may clear an area).</summary>
        private const int ColliderCheckEvery = 16;
        /// <summary>How far (pixels) to look for sampled ground under a trunk or pole whose own pixel has none.</summary>
        private const int GroundSearchPixels = 3;

        /// <summary>Cover whose top is within this many metres of a moving thing's height range is cleared under it.</summary>
        private const float ClearMarginMetres = 0.5f;

        private const byte Ignore = 0, Cleared = 1, Trunk = 2, Pole = 3;

        private readonly MapRaster _raster;
        private readonly CoverMasks _masks;

        private NativeArray<RaycastCommand> _foliageRays, _solidRays, _raisedRays;
        private NativeArray<RaycastHit> _foliageHits, _solidHits, _raisedHits;
        private JobHandle _job;
        private bool _scheduled;
        private bool _cancelled;

        // Which pixel each slot of the current batch is.
        private int[] _slotPixel;
        private int _next, _count, _read;
        private float _rayStart;
        // Looking for the highest ground, a span at a time.
        private int _scanNext;
        private float _maxGround = float.MinValue;
        private bool _anyGround;

        private Collider[] _colliders;
        private byte[] _action;
        private int _collider;

        public Exception Error { get; private set; }

        internal CoverSampler(MapRaster raster, CoverMasks masks)
        {
            _raster = raster;
            _masks = masks;
        }

        /// <summary>
        /// Whether a collider this size (world bounds) is a thin pole: under two pixels across both ways, and at least
        /// 2 m tall (short posts are left off the map).
        /// </summary>
        internal static bool IsPole(Vector3 boundsSize, float metresPerPixel) =>
            boundsSize.x < 2f * metresPerPixel && boundsSize.z < 2f * metresPerPixel && boundsSize.y >= 2f;

        /// <summary>
        /// Whether a trunk of this footprint radius is drawn: only from one pixel, since a stamp is never smaller, so
        /// trunks are never enlarged and show only on fine maps (poles, by contrast, always mark at least one pixel).
        /// </summary>
        internal static bool StampsTrunk(float radiusMetres, float metresPerPixel) => radiusMetres >= metresPerPixel;

        public void Cancel()
        {
            _cancelled = true;
            Release();
        }

        public IEnumerable<bool> Steps(Stopwatch budget, float budgetMs)
        {
            try
            {
                // Making the cover arrays is one step of its own; then the highest ground is found a span at a time.
                if (_cancelled || !Guard(MakeCover))
                    yield break;
                yield return true;
                if (_cancelled) yield break;
                int pixels = _raster.Width * _raster.Rows;
                while (true)
                {
                    if (!Scan(budget, budgetMs))
                        yield break;
                    if (_scanNext >= pixels)
                        break;
                    yield return true;
                    if (_cancelled) yield break;
                }
                if (!_anyGround)
                    yield break; // no ground to look above
                if (!Guard(Allocate) || _cancelled)
                    yield break;

                // Rays, one batch at a time: fill the commands, let the job threads cast them, read the hits.
                while (_next < pixels)
                {
                    _count = 0;
                    while (true)
                    {
                        if (!Fill(budget, budgetMs))
                            yield break;
                        if (_count == _slotPixel.Length || _next >= pixels)
                            break;
                        yield return true;
                        if (_cancelled) yield break;
                    }
                    if (_count == 0)
                        break;
                    if (!Guard(Schedule))
                        yield break;
                    while (!_job.IsCompleted)
                    {
                        yield return true;
                        if (_cancelled) yield break;
                    }
                    if (!Guard(Finish))
                        yield break;
                    _read = 0;
                    while (true)
                    {
                        if (!Read(budget, budgetMs))
                            yield break;
                        if (_read >= _count)
                            break;
                        yield return true;
                        if (_cancelled) yield break;
                    }
                }
                DisposeArrays();
                if (budget.Elapsed.TotalMilliseconds >= budgetMs)
                {
                    yield return true; // the box query is one step of its own; start it on a fresh frame
                    if (_cancelled) yield break;
                }

                // Trunks, poles and moving things: clear the moving ones first, so a trunk beside one still shows.
                if (_cancelled || !Guard(Overlap))
                    yield break;
                for (int pass = 0; pass < 2; pass++)
                {
                    _collider = 0;
                    while (true)
                    {
                        if (!Colliders(pass == 0, budget, budgetMs))
                            yield break;
                        if (_collider >= _colliders.Length)
                            break;
                        yield return true;
                        if (_cancelled) yield break;
                    }
                }
            }
            finally
            {
                Release();
            }
        }

        /// <summary>Runs <paramref name="step"/>; on an exception records it as <see cref="Error"/> and returns false.</summary>
        private bool Guard(Func<bool> step)
        {
            try
            {
                return step();
            }
            catch (Exception e)
            {
                Error = e;
                return false;
            }
        }

        private bool MakeCover()
        {
            _raster.EnsureCover();
            return true;
        }

        /// <summary>Looks for the highest sampled ground until every pixel is seen or the budget is spent.</summary>
        private bool Scan(Stopwatch budget, float budgetMs)
        {
            try
            {
                BigArray<float> heights = _raster.Height;
                BigArray<bool> sampled = _raster.Sampled;
                int pixels = heights.Length, seen = 0;
                while (_scanNext < pixels)
                {
                    int i = _scanNext++;
                    if (sampled[i] && IsFinite(heights[i]))
                    {
                        _anyGround = true;
                        if (heights[i] > _maxGround) _maxGround = heights[i];
                    }
                    if (++seen % ScanCheckEvery == 0 && budget.Elapsed.TotalMilliseconds >= budgetMs)
                        break;
                }
                return true;
            }
            catch (Exception e)
            {
                Error = e;
                return false;
            }
        }

        /// <summary>Makes the batch arrays, reused by every batch.</summary>
        private bool Allocate()
        {
            _rayStart = _maxGround + RayLift;
            int size = Math.Min(BatchSize, _raster.Width * _raster.Rows);
            _slotPixel = new int[size];
            _foliageRays = new NativeArray<RaycastCommand>(size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _solidRays = new NativeArray<RaycastCommand>(size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _raisedRays = new NativeArray<RaycastCommand>(size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _foliageHits = new NativeArray<RaycastHit>(size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _solidHits = new NativeArray<RaycastHit>(size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _raisedHits = new NativeArray<RaycastHit>(size, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            return true;
        }

        /// <summary>Adds sampled pixels to the batch until it is full, the pixels run out or the budget is spent.</summary>
        private bool Fill(Stopwatch budget, float budgetMs)
        {
            try
            {
                BigArray<float> heights = _raster.Height;
                BigArray<bool> sampled = _raster.Sampled;
                int w = _raster.Width, pixels = w * _raster.Rows, size = _slotPixel.Length, seen = 0;
                var foliage = new QueryParameters(_masks.Foliage, false, QueryTriggerInteraction.Collide, false);
                var solid = new QueryParameters(_masks.Solid, false, QueryTriggerInteraction.Ignore, false);
                var raised = new QueryParameters(_masks.Raised, false, QueryTriggerInteraction.Ignore, false);
                while (_next < pixels && _count < size)
                {
                    int i = _next++;
                    if (sampled[i] && IsFinite(heights[i]))
                    {
                        Vector2 c = _raster.PixelCentreWorld(i % w, i / w);
                        var from = new Vector3(c.x, _rayStart, c.y);
                        _foliageRays[_count] = new RaycastCommand(from, Vector3.down, foliage, RayDistance);
                        _solidRays[_count] = new RaycastCommand(from, Vector3.down, solid, RayDistance);
                        _raisedRays[_count] = new RaycastCommand(from, Vector3.down, raised, RayDistance);
                        _slotPixel[_count++] = i;
                    }
                    if (++seen % CheckEvery == 0 && budget.Elapsed.TotalMilliseconds >= budgetMs)
                        break;
                }
                return true;
            }
            catch (Exception e)
            {
                Error = e;
                return false;
            }
        }

        private bool Schedule()
        {
            // Each batch is recorded as soon as it is scheduled, so if a later one fails, Release still waits for it.
            int n = _count;
            _job = RaycastCommand.ScheduleBatch(_foliageRays.GetSubArray(0, n), _foliageHits.GetSubArray(0, n), MinCommandsPerJob, 1, default);
            _scheduled = true;
            JobHandle solid = RaycastCommand.ScheduleBatch(_solidRays.GetSubArray(0, n), _solidHits.GetSubArray(0, n), MinCommandsPerJob, 1, default);
            _job = JobHandle.CombineDependencies(_job, solid);
            JobHandle raised = RaycastCommand.ScheduleBatch(_raisedRays.GetSubArray(0, n), _raisedHits.GetSubArray(0, n), MinCommandsPerJob, 1, default);
            _job = JobHandle.CombineDependencies(_job, raised);
            JobHandle.ScheduleBatchedJobs();
            return true;
        }

        private bool Finish()
        {
            _job.Complete();
            _scheduled = false;
            return true;
        }

        /// <summary>Classifies the batch's pixels from their hits until all are done or the budget is spent.</summary>
        private bool Read(Stopwatch budget, float budgetMs)
        {
            try
            {
                BigArray<float> heights = _raster.Height;
                int done = 0;
                while (_read < _count)
                {
                    int slot = _read++, i = _slotPixel[slot];
                    float ground = heights[i];
                    float foliageTop = TopOf(_foliageHits[slot]);
                    float structureTop = TopOf(_solidHits[slot]);
                    float raisedTop = TopOf(_raisedHits[slot]);
                    // The map's ground already includes raised pieces, so they are measured from the terrain alone.
                    float terrainGround = float.IsNaN(raisedTop) ? ground : TerrainGroundAt(i, ground);
                    CoverKind kind = CoverRules.Classify(ground, terrainGround, foliageTop, structureTop, raisedTop);
                    byte top = kind == CoverKind.None ? (byte)0
                        : CoverRules.EncodeTop(CoverRules.TopOf(kind, foliageTop, structureTop, raisedTop) - ground);
                    _raster.SetCover(i, kind, top);
                    if (++done % CheckEvery == 0 && budget.Elapsed.TotalMilliseconds >= budgetMs)
                        break;
                }
                return true;
            }
            catch (Exception e)
            {
                Error = e;
                return false;
            }
        }

        /// <summary>The terrain's own height (without raised pieces) at pixel <paramref name="i"/>; the map's ground if the game gives none.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private float TerrainGroundAt(int i, float ground)
        {
            int w = _raster.Width;
            Vector2 c = _raster.PixelCentreWorld(i % w, i / w);
            float h = TerrainSampler.TerrainOnly(new Vector3(c.x, 1000f, c.y));
            return h == TerrainSampler.NoHeight ? ground : h;
        }

        private static float TopOf(RaycastHit hit) => hit.colliderEntityId.IsValid() ? hit.point.y : float.NaN;

        /// <summary>One box over the whole map, collecting the solid scenery in it.</summary>
        private bool Overlap()
        {
            float mpp = _raster.MetresPerPixel;
            float halfX = _raster.Width * mpp / 2f, halfZ = _raster.Rows * mpp / 2f;
            var centre = new Vector3(_raster.OriginWorld.x + halfX, _rayStart - RayLift, _raster.OriginWorld.y + halfZ);
            _colliders = Physics.OverlapBox(centre, new Vector3(halfX, OverlapHalfHeight, halfZ), Quaternion.identity,
                _masks.Solid, QueryTriggerInteraction.Ignore) ?? new Collider[0];
            _action = new byte[_colliders.Length];
            return true;
        }

        /// <summary>
        /// First pass: decides what each collider is and clears the cover under networked or moving ones. Second pass:
        /// stamps trunks and poles. Stops when the budget is spent.
        /// </summary>
        private bool Colliders(bool first, Stopwatch budget, float budgetMs)
        {
            try
            {
                float mpp = _raster.MetresPerPixel;
                int done = 0;
                while (_collider < _colliders.Length)
                {
                    int k = _collider++;
                    Collider c = _colliders[k];
                    if (c != null)
                    {
                        if (first)
                        {
                            _action[k] = Judge(c, mpp);
                            if (_action[k] == Cleared)
                            {
                                Bounds b = c.bounds;
                                _raster.ClearCover(Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z), b.min.y - ClearMarginMetres, b.max.y + ClearMarginMetres);
                            }
                        }
                        else if (_action[k] == Trunk || _action[k] == Pole)
                        {
                            Stamp(c.bounds, _action[k] == Trunk ? CoverKind.Trunk : CoverKind.Pole, mpp);
                        }
                    }
                    if (++done % ColliderCheckEvery == 0 && budget.Elapsed.TotalMilliseconds >= budgetMs)
                        break;
                }
                return true;
            }
            catch (Exception e)
            {
                Error = e;
                return false;
            }
        }

        // Kept in its own method so a missing game type fails here, inside the caller's try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static byte Judge(Collider c, float mpp)
        {
            Rigidbody body = c.attachedRigidbody;
            if (c.GetComponentInParent<Mirror.NetworkIdentity>() != null || (body != null && !body.isKinematic))
                return Cleared;
            if (c.GetComponentInParent<Foliage>() != null)
                return Trunk;
            return IsPole(c.bounds.size, mpp) ? Pole : Ignore;
        }

        private void Stamp(Bounds b, CoverKind kind, float mpp)
        {
            var centre = new Vector2(b.center.x, b.center.z);
            if (!GroundAt(centre, out float ground))
                return;
            float above = b.max.y - ground;
            if (!(above > 0f))
                return; // buried: nothing shows from above
            float radius = kind == CoverKind.Trunk ? Mathf.Max(b.extents.x, b.extents.z) : mpp;
            if (kind == CoverKind.Trunk && !StampsTrunk(radius, mpp))
                return; // under a pixel in radius: drawing it would enlarge it
            _raster.StampCover(centre, radius, kind, CoverRules.EncodeTop(above));
        }

        /// <summary>
        /// The ground height at the nearest sampled pixel to <paramref name="world"/>, if one is close by. A point
        /// outside the raster looks from the nearest pixel inside it (a trunk wider than a tile's apron still has its
        /// slice in the tile).
        /// </summary>
        internal bool GroundAt(Vector2 world, out float ground)
        {
            ground = 0f;
            float mpp = _raster.MetresPerPixel;
            float fx = (world.x - _raster.OriginWorld.x) / mpp, fy = (world.y - _raster.OriginWorld.y) / mpp;
            int w = _raster.Width, h = _raster.Rows;
            if (w <= 0 || h <= 0 || float.IsNaN(fx) || float.IsNaN(fy))
                return false;
            int cx = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp(fx, -1f, w)), 0, w - 1);
            int cy = Mathf.Clamp(Mathf.FloorToInt(Mathf.Clamp(fy, -1f, h)), 0, h - 1);
            BigArray<float> heights = _raster.Height;
            BigArray<bool> sampled = _raster.Sampled;
            for (int r = 0; r <= GroundSearchPixels; r++)
            {
                float best = float.MaxValue;
                for (int y = cy - r; y <= cy + r; y++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (Math.Max(Math.Abs(x - cx), Math.Abs(y - cy)) != r || x < 0 || y < 0 || x >= w || y >= h)
                        continue;
                    int i = y * w + x;
                    if (!sampled[i] || !IsFinite(heights[i]))
                        continue;
                    float dx = x + 0.5f - fx, dy = y + 0.5f - fy, d = dx * dx + dy * dy;
                    if (d < best)
                    {
                        best = d;
                        ground = heights[i];
                    }
                }
                if (best < float.MaxValue)
                    return true;
            }
            return false;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>Waits for any batch still being cast and frees every native array. Safe to call more than once.</summary>
        private void Release()
        {
            try
            {
                if (_scheduled)
                {
                    _scheduled = false;
                    _job.Complete();
                }
            }
            catch (Exception e)
            {
                if (Error == null) Error = e;
            }
            DisposeArrays();
            _colliders = null;
            _action = null;
        }

        private void DisposeArrays()
        {
            Dispose(ref _foliageRays);
            Dispose(ref _solidRays);
            Dispose(ref _raisedRays);
            Dispose(ref _foliageHits);
            Dispose(ref _solidHits);
            Dispose(ref _raisedHits);
        }

        private void Dispose<T>(ref NativeArray<T> array) where T : struct
        {
            try
            {
                if (array.IsCreated)
                    array.Dispose();
            }
            catch (Exception e)
            {
                if (Error == null) Error = e;
            }
            array = default;
        }
    }
}
