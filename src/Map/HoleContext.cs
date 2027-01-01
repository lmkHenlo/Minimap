using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Splines;

namespace Minimap
{
    /// <summary>The hole being played: cup, tee, playable outline, water level. Watches for hole changes.</summary>
    internal static class HoleContext
    {
        private const int PointsPerCurve = 16;
        private const float BoundsMargin = 30f;
        private const float FallbackHalfSize = 400f;
        internal const float WaterCheckSeconds = 0.1f;
        private const float BoundsWaitSeconds = 3f;

        internal static GolfHole Hole { get; private set; }
        /// <summary>Goes up by one on every change of hole, including to no hole.</summary>
        internal static int Generation { get; private set; }
        internal static Vector3 Cup { get; private set; }
        internal static Vector3? Tee { get; private set; }
        internal static Rect BoundsWorld { get; private set; }
        /// <summary>The playable outline as the map shows it: without the long thin tails a few holes have.</summary>
        internal static IReadOnlyList<IReadOnlyList<Vector2>> Polygons => _shown;
        /// <summary>The playable outline exactly as the game has it, for telling what is in bounds.</summary>
        internal static IReadOnlyList<IReadOnlyList<Vector2>> InBounds => _polygons;
        internal static float WaterHeight { get; private set; }
        internal static OutOfBoundsHazard WaterType { get; private set; }
        /// <summary>Separate pools of water or lava with their own levels (the game's secondary hazards).</summary>
        internal static IReadOnlyList<WaterPool> Pools => _pools;
        /// <summary>Sums up the pools (count, levels to 0.25 m, types), the same every visit, for saved-tile keys.</summary>
        internal static int PoolsKey { get; private set; }
        internal static bool IsNight { get; private set; }
        internal static string SceneName { get; private set; }
        /// <summary>True once the outline is known, or once it has been waited for long enough.</summary>
        internal static bool BoundsReady { get; private set; }

        /// <summary>A new hole (or none).</summary>
        internal static event Action Changed;
        /// <summary>The water or lava level moved by more than 0.25 m.</summary>
        internal static event Action WaterChanged;

        private static readonly List<IReadOnlyList<Vector2>> _polygons = new List<IReadOnlyList<Vector2>>();
        private static readonly List<IReadOnlyList<Vector2>> _shown = new List<IReadOnlyList<Vector2>>();
        private static readonly List<WaterPool> _pools = new List<WaterPool>();
        private static float _nextWaterCheck;
        private static float _holeSince;

        internal static void Tick()
        {
            // A hole destroyed by a scene unload counts as no hole (Unity's == treats destroyed objects as null).
            GolfHole live = GolfHoleManager.MainHole;
            GolfHole hole = live != null ? live : null;
            if (!ReferenceEquals(hole, Hole) || (!ReferenceEquals(Hole, null) && Hole == null))
            {
                Hole = hole;
                Generation++;
                try
                {
                    Refresh();
                }
                catch (Exception e)
                {
                    // Still announce the new hole, so the map moves on from the last one with what could be read.
                    Plugin.Log.LogError($"Reading the new hole failed; its map may be incomplete ({e.GetType().Name}: {e.Message}).");
                }
                Changed?.Invoke();
                return;
            }
            if (Hole == null)
                return;

            if (Tee == null)
                Tee = ReadTee();

            if (!BoundsReady)
            {
                if (ReadPolygons() || Time.unscaledTime - _holeSince > BoundsWaitSeconds)
                {
                    BoundsReady = true;
                    BoundsWorld = ComputeBounds();
                }
            }

            if (Time.unscaledTime >= _nextWaterCheck)
            {
                _nextWaterCheck = Time.unscaledTime + WaterCheckSeconds;
                float h = MainOutOfBoundsHazard.Height;
                float step = Settings.WaterStepMetres.Value;
                bool poolsChanged = PoolCount() != _pools.Count || PoolLevelsMoved(step);
                if (poolsChanged)
                    ReadPools();
                if (LevelMoved(WaterHeight, h, step) || poolsChanged)
                {
                    WaterHeight = h;
                    WaterType = MainOutOfBoundsHazard.Type;
                    WaterChanged?.Invoke();
                }
            }
        }

        private static void Refresh()
        {
            _polygons.Clear();
            _shown.Clear();
            _pools.Clear();
            BoundsReady = false;
            Tee = null;
            IsNight = false;
            SceneName = "";
            _holeSince = Time.unscaledTime;
            if (Hole == null)
                return;

            Cup = Hole.transform.position;
            SceneName = Hole.gameObject.scene.name;
            Tee = ReadTee();
            IsNight = ReadIsNight();
            WaterHeight = MainOutOfBoundsHazard.Height;
            WaterType = MainOutOfBoundsHazard.Type;
            ReadPools();
            _nextWaterCheck = Time.unscaledTime + WaterCheckSeconds;
            if (ReadPolygons())
            {
                BoundsReady = true;
                BoundsWorld = ComputeBounds();
            }
        }

        /// <summary>Whether a level has moved a whole step from the one the map shows (up or down).</summary>
        internal static bool LevelMoved(float shown, float now, float step) => Mathf.Abs(now - shown) > step;

        /// <summary>Whether any pool's level has moved a step from the one the map shows (pools can rise too).</summary>
        private static bool PoolLevelsMoved(float step)
        {
            if (!GameAccess.FeatureWorks(GameAccess.PoolsFeature) || _pools.Count == 0)
                return false;
            NativeList<BoundsManager.SecondaryOutOfBoundsHazardInstance> list = BoundsManager.SecondaryOutOfBoundsHazardInstances;
            if (!list.IsCreated || list.Length != _pools.Count)
                return false;
            for (int i = 0; i < list.Length; i++)
                if (LevelMoved(_pools[i].Height, list[i].worldHeight, step))
                    return true;
            return false;
        }

        /// <summary>The main level right now.</summary>
        internal static float LiveWaterHeight => MainOutOfBoundsHazard.Height;

        /// <summary>The levels right now, not as last checked (cheap enough for every frame).</summary>
        internal static void ReadLevels(LavaLevels into)
        {
            into.Main = MainOutOfBoundsHazard.Height;
            for (int i = 0; i < into.Pools.Length && i < _pools.Count; i++)
                into.Pools[i] = _pools[i].Height;
            if (into.Pools.Length > 0 && GameAccess.FeatureWorks(GameAccess.PoolsFeature))
                ReadPoolHeights(into.Pools);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void ReadPoolHeights(float[] into)
        {
            NativeList<BoundsManager.SecondaryOutOfBoundsHazardInstance> list = BoundsManager.SecondaryOutOfBoundsHazardInstances;
            if (!list.IsCreated || list.Length != into.Length)
                return;
            for (int i = 0; i < into.Length; i++)
                into[i] = list[i].worldHeight;
        }

        private static int PoolCount()
        {
            if (!GameAccess.FeatureWorks(GameAccess.PoolsFeature))
                return 0;
            NativeList<BoundsManager.SecondaryOutOfBoundsHazardInstance> list = BoundsManager.SecondaryOutOfBoundsHazardInstances;
            return list.IsCreated ? list.Length : 0;
        }

        /// <summary>Reads the pools the game has registered (they register as their scene objects enable).</summary>
        private static void ReadPools()
        {
            _pools.Clear();
            PoolsKey = 0;
            if (!GameAccess.FeatureWorks(GameAccess.PoolsFeature))
                return;
            NativeList<BoundsManager.SecondaryOutOfBoundsHazardInstance> list = BoundsManager.SecondaryOutOfBoundsHazardInstances;
            if (!list.IsCreated)
                return;
            for (int i = 0; i < list.Length; i++)
            {
                BoundsManager.SecondaryOutOfBoundsHazardInstance h = list[i];
                _pools.Add(new WaterPool(h.worldToLocal, new Vector2(h.localHorizontalMin.x, h.localHorizontalMin.y),
                                         new Vector2(h.localHorizontalMax.x, h.localHorizontalMax.y), h.worldHeight, h.type));
                PoolsKey = PoolsKey * 31 + Mathf.RoundToInt(h.worldHeight * 4f) * 4 + (int)h.type;
            }
            PoolsKey = PoolsKey * 31 + _pools.Count;
        }

        /// <summary>The first active tee platform, if any (platforms can register after the hole does).</summary>
        private static Vector3? ReadTee()
        {
            HashSet<GolfTeeingPlatform> platforms = GolfTeeManager.ActiveTeeingPlaforms;
            if (platforms == null)
                return null;
            foreach (GolfTeeingPlatform platform in platforms)
                if (platform != null)
                    return platform.transform.position;
            return null;
        }

        private static bool ReadIsNight()
        {
            try
            {
                int index = CourseManager.CurrentHoleGlobalIndex;
                List<HoleData> all = GameManager.AllCourses?.allHoles;
                return all != null && index >= 0 && index < all.Count && all[index] != null && all[index].IsNight;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Samples the level's boundary curves into one closed polygon per curve group.</summary>
        private static bool ReadPolygons()
        {
            NativeArray<BezierCurve> curves = BoundsManager.LevelBoundsWorldCurves;
            NativeArray<int> starts = BoundsManager.LevelBoundsCurveStartIndices;
            if (!curves.IsCreated || !starts.IsCreated || curves.Length == 0 || starts.Length == 0)
                return false;
            _polygons.Clear();
            _shown.Clear();
            var keep = new List<Vector2> { new Vector2(Cup.x, Cup.z) };
            if (Tee.HasValue)
                keep.Add(new Vector2(Tee.Value.x, Tee.Value.z));
            for (int g = 0; g < starts.Length; g++)
            {
                int from = starts[g];
                int to = g + 1 < starts.Length ? starts[g + 1] : curves.Length;
                if (from < 0 || to > curves.Length || to - from < 1)
                    continue;
                var points = new List<Vector2>((to - from) * PointsPerCurve + 1);
                for (int c = from; c < to; c++)
                for (int k = 0; k < PointsPerCurve; k++)
                {
                    Vector3 p = CurveUtility.EvaluatePosition(curves[c], k / (float)PointsPerCurve);
                    points.Add(new Vector2(p.x, p.z));
                }
                if (points.Count >= 3)
                {
                    points.Add(points[0]);
                    _polygons.Add(points);
                    _shown.Add(HoleOutline.WithoutTails(points, keep));
                }
            }
            return _polygons.Count > 0;
        }

        private static Rect ComputeBounds()
        {
            if (_polygons.Count == 0)
                return new Rect(Cup.x - FallbackHalfSize, Cup.z - FallbackHalfSize, 2f * FallbackHalfSize, 2f * FallbackHalfSize);
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            foreach (IReadOnlyList<Vector2> polygon in _shown)
            foreach (Vector2 p in polygon)
            {
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minZ = Mathf.Min(minZ, p.y); maxZ = Mathf.Max(maxZ, p.y);
            }
            return Rect.MinMaxRect(minX - BoundsMargin, minZ - BoundsMargin, maxX + BoundsMargin, maxZ + BoundsMargin);
        }
    }
}
