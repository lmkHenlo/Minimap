using System;
using System.Diagnostics;
using Brimstone.BallDistanceJobs;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Works out the reach fan with the game's own distance jobs, one per direction, filled in exactly as
    /// PlayerGolfer.UpdateHoleDistanceEstimationForOwnBall fills them (1.5.0-850). Scheduled in Update and
    /// completed in LateUpdate of the same frame, only when an input changed.
    /// </summary>
    internal sealed class ReachFan
    {
        internal readonly FanModel Model = new FanModel();

        private NativeArray<PlayerGolfer.SwingDistanceEstimation>[] _results = new NativeArray<PlayerGolfer.SwingDistanceEstimation>[0];
        private JobHandle[] _handles = new JobHandle[0];
        private float[] _yaws = new float[0];
        private ShotSample[] _copy = new ShotSample[RibbonModel.SampleCount];
        private bool _scheduled;
        private int _scheduledDirections;
        private FanKey _scheduledKey;
        private Vector2 _scheduledBall;
        private bool _disabled;
        private readonly Stopwatch _timer = new Stopwatch();

        /// <summary>Shown when switched on, complete, for this hole, the shot line is not, and you are not lined up.</summary>
        internal bool Visible
        {
            get
            {
                if (_disabled || !Settings.ShowReachArea.Value || !Model.Complete || Model.Key.Generation != HoleContext.Generation)
                    return false;
                if (EstimateReader.Model.State(Time.unscaledTime) != RibbonState.None)
                    return false;
                PlayerGolfer golfer = GameManager.LocalPlayerAsGolfer;
                GolfBall ball = golfer != null ? golfer.OwnBall : null;
                if (ball == null)
                    return false;
                Vector3 p = ball.transform.position;
                return Model.ShowsFor(new Vector2(p.x, p.z), ball.IsStationary, golfer.IsAimingSwing);
            }
        }

        internal void Update()
        {
            if (_disabled || _scheduled || !Settings.ShowReachArea.Value || !GameAccess.ReachFanReady)
                return;
            if (EstimateReader.Model.State(Time.unscaledTime) != RibbonState.None)
                return;
            PlayerGolfer golfer = GameManager.LocalPlayerAsGolfer;
            GolfBall ball = golfer != null ? golfer.OwnBall : null;
            // Not while lined up: the area is hidden then, so changing the pitch while aiming does no work.
            if (ball == null || !ball.IsStationary || golfer.IsAimingSwing || HoleContext.Hole == null || TerrainManager.TerrainSize == Vector2.zero)
                return;

            try
            {
                int directions = Settings.ReachAreaDirections.Value;
                SwingType swingType = SwingTypeOf(golfer);
                bool isPutt = golfer.SwingPitch <= 0f;
                float powerRule = MatchSetupRules.GetValue(MatchSetupRules.Rule.SwingPower);
                Vector3 ballPos = ball.transform.position;
                FanKey key = FanKey.From(ballPos, golfer.SwingPitch, (int)swingType, isPutt, powerRule,
                                         HoleContext.WaterHeight, HoleContext.Generation, directions);
                if (Model.Complete && Model.Key.Equals(key))
                    return;

                EnsureBuffers(directions);
                _timer.Restart();
                for (int d = 0; d < directions; d++)
                {
                    _yaws[d] = d * 360f / directions;
                    _handles[d] = Schedule(golfer, ball, swingType, isPutt, powerRule, _yaws[d] * Mathf.Deg2Rad, _results[d]);
                }
                JobHandle.ScheduleBatchedJobs();
                _scheduled = true;
                _scheduledDirections = directions;
                _scheduledKey = key;
                _scheduledBall = new Vector2(ballPos.x, ballPos.z);
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        internal void LateUpdate()
        {
            if (!_scheduled)
                return;
            _scheduled = false;
            try
            {
                for (int d = 0; d < _scheduledDirections; d++)
                    _handles[d].Complete();
                Model.Begin(_scheduledKey, _scheduledDirections, _scheduledBall);
                for (int d = 0; d < _scheduledDirections; d++)
                {
                    Copy(_results[d], _copy);
                    Model.SetDirection(d, _yaws[d], _copy, HoleContext.InBounds);
                }
                if (Settings.DebugDumpKey.Value.Length > 0)
                    Plugin.Log.LogInfo($"Reach area: {_scheduledDirections} directions in {_timer.Elapsed.TotalMilliseconds:0.00} ms.");
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        /// <summary>
        /// Debug: one direction along the player's facing, compared with the game's own last estimate (the
        /// ribbon's copy). Logs the largest difference in distance.
        /// </summary>
        internal void ParityCheck()
        {
            RibbonModel ribbon = EstimateReader.Model;
            PlayerGolfer golfer = GameManager.LocalPlayerAsGolfer;
            GolfBall ball = golfer != null ? golfer.OwnBall : null;
            if (ball == null || ribbon.State(Time.unscaledTime) != RibbonState.Live || !GameAccess.ReachFanReady)
            {
                Plugin.Log.LogInfo("Shot check: line up at your ball first.");
                return;
            }
            var result = new NativeArray<PlayerGolfer.SwingDistanceEstimation>(RibbonModel.SampleCount, Allocator.TempJob);
            try
            {
                float yawRad = Mathf.Atan2(golfer.transform.forward.x, golfer.transform.forward.z);
                SwingType swingType = SwingTypeOf(golfer);
                Schedule(golfer, ball, swingType, golfer.SwingPitch <= 0f, MatchSetupRules.GetValue(MatchSetupRules.Rule.SwingPower), yawRad, result).Complete();
                float worst = 0f;
                for (int i = 0; i < RibbonModel.SampleCount; i++)
                    worst = Mathf.Max(worst, Mathf.Abs(result[i].distance - ribbon.Sample(i).Distance));
                Plugin.Log.LogInfo($"Shot check: largest difference from the game's estimate is {worst:0.000} m ({(golfer.SwingPitch <= 0f ? "putt" : "swing")}).");
            }
            finally
            {
                result.Dispose();
            }
        }

        internal void Dispose()
        {
            for (int d = 0; d < _handles.Length; d++)
                _handles[d].Complete();
            foreach (NativeArray<PlayerGolfer.SwingDistanceEstimation> a in _results)
                if (a.IsCreated) a.Dispose();
            _results = new NativeArray<PlayerGolfer.SwingDistanceEstimation>[0];
        }

        private void EnsureBuffers(int directions)
        {
            if (_results.Length == directions)
                return;
            Dispose();
            _results = new NativeArray<PlayerGolfer.SwingDistanceEstimation>[directions];
            for (int d = 0; d < directions; d++)
                _results[d] = new NativeArray<PlayerGolfer.SwingDistanceEstimation>(RibbonModel.SampleCount, Allocator.Persistent);
            _handles = new JobHandle[directions];
            _yaws = new float[directions];
        }

        private static void Copy(NativeArray<PlayerGolfer.SwingDistanceEstimation> from, ShotSample[] to)
        {
            for (int i = 0; i < to.Length; i++)
            {
                PlayerGolfer.SwingDistanceEstimation e = from[i];
                ShotSample s = ShotSample.FromGame((int)e.layer, (int)e.levelHazard, (int)e.outOfBoundsHazard, false, e.isPotentialHazard);
                s.PosWorld = new Vector2(e.worldPosition2d.x, e.worldPosition2d.y);
                s.Distance = e.distance;
                to[i] = s;
            }
        }

        /// <summary>The game's private PlayerGolfer.GetSwingType, rebuilt from public members.</summary>
        private static SwingType SwingTypeOf(PlayerGolfer golfer)
        {
            PlayerInfo info = golfer.PlayerInfo;
            if (info.IsInJumboBurgerGiantForm)
                return SwingType.JumboBurgerGiant;
            if (info.Inventory.GetEffectivelyEquippedItem(false) == ItemType.RocketDriver)
                return SwingType.RocketDriver;
            return SwingType.Regular;
        }

        private static JobHandle Schedule(PlayerGolfer golfer, GolfBall ball, SwingType swingType, bool isPutt, float powerRule,
                                          float yawRad, NativeArray<PlayerGolfer.SwingDistanceEstimation> output)
        {
            var settings = ball.AsEntity.AsHittable.SwingSettings;
            float minSpeed, maxSpeed, drag;
            switch (swingType)
            {
                case SwingType.RocketDriver:
                    minSpeed = isPutt ? settings.MinPowerRocketDriverPuttHitSpeed : settings.MinPowerRocketDriverSwingHitSpeed;
                    maxSpeed = isPutt ? settings.MaxPowerRocketDriverPuttHitSpeed : settings.MaxPowerRocketDriverSwingHitSpeed;
                    drag = GameManager.GolfBallSettings.RocketDriverSwingLinearAirDragFactor;
                    break;
                case SwingType.JumboBurgerGiant:
                    minSpeed = isPutt ? settings.MinPowerJumboBurgerGiantPuttHitSpeed : settings.MinPowerJumboBurgerGiantSwingHitSpeed;
                    maxSpeed = isPutt ? settings.MaxPowerJumboBurgerGiantPuttHitSpeed : settings.MaxPowerJumboBurgerGiantSwingHitSpeed;
                    drag = GameManager.GolfBallSettings.JumboBurgerGiantSwingLinearAirDragFactor;
                    break;
                default:
                    minSpeed = 0f;
                    maxSpeed = isPutt ? settings.MaxPowerPuttHitSpeed : settings.MaxPowerSwingHitSpeed;
                    drag = GameManager.GolfBallSettings.LinearAirDragFactor;
                    break;
            }
            minSpeed *= powerRule;
            maxSpeed *= powerRule;
            Vector3 p = ball.transform.position;
            var start = new float2(p.x, p.z);

            if (!isPutt)
            {
                return new CalculateFirstGroundHitDistancesJob
                {
                    normalizedInitialSpeeds = GameAccess.NormalizedInitialSpeeds(),
                    spatiallyHashedTerrains = TerrainManager.SpatiallyHashedJobsTerrains,
                    globalTerrainLayerIndicesPerLevelTerrainLayer = TerrainManager.GlobalTerrainLayerIndicesPerLevelTerrainLayer,
                    allTerrainLayerWeights = TerrainManager.AllTerrainLayerWeights,
                    allTerrainHeights = TerrainManager.AllTerrainHeights,
                    allTerrainOverrides = TerrainManager.AllTerrainOverrides,
                    allTerrainHeightOverrides = TerrainManager.AllTerrainHeightOverrides,
                    secondaryOutOfBoundsHazards = BoundsManager.SecondaryOutOfBoundsHazardInstances,
                    levelHazards = BoundsManager.LevelHazardInstances,
                    estimatedDistances = output,
                    mainOutOfBoundsHazardMaxHeight = LevelHazardHeightControllerManager.MaxControllerHeight,
                    mainOutOfBoundsHazardHeight = MainOutOfBoundsHazard.Height,
                    mainOutOfBoundsHazardType = MainOutOfBoundsHazard.Type,
                    terrainSize = TerrainManager.TerrainSize,
                    initialWorldPosition2d = start,
                    yawRad = yawRad,
                    baseInitialSpeed = minSpeed,
                    fullInitialSpeed = maxSpeed,
                    verticalGravity = Physics.gravity.y,
                    pitchRad = golfer.SwingPitch * 0.017453292f,
                    airDragCoefficient = drag,
                    deltaTime = Time.fixedDeltaTime,
                }.Schedule(RibbonModel.SampleCount, 1);
            }

            float spin;
            switch (swingType)
            {
                case SwingType.RocketDriver: spin = settings.RocketDriverSwingHitSpinSpeed; break;
                case SwingType.JumboBurgerGiant: spin = settings.JumboBurgerGiantSwingHitSpinSpeed; break;
                default: spin = settings.SwingHitSpinSpeed; break;
            }
            return new CalculateGroundRollStopDistancesJob
            {
                normalizedInitialSpeeds = GameAccess.NormalizedInitialSpeeds(),
                globalTerrainLayerIndicesPerLevelTerrainLayer = TerrainManager.GlobalTerrainLayerIndicesPerLevelTerrainLayer,
                globalTerrainLayerIndicesPerLevelHazard = GameManager.HazardSettings.globalTerrainLayerIndicesPerLevelHazard,
                ballTerrainPhysicsSettingsPerTerrainLayer = TerrainSettings.JobsBallTerrainCollisionMaterialPerTerrainLayer,
                spatiallyHashedTerrains = TerrainManager.SpatiallyHashedJobsTerrains,
                allTerrainLayerWeights = TerrainManager.AllTerrainLayerWeights,
                allTerrainHeights = TerrainManager.AllTerrainHeights,
                allTerrainOverrides = TerrainManager.AllTerrainOverrides,
                allTerrainHeightOverrides = TerrainManager.AllTerrainHeightOverrides,
                secondaryOutOfBoundsHazards = BoundsManager.SecondaryOutOfBoundsHazardInstances,
                levelHazards = BoundsManager.LevelHazardInstances,
                estimatedDistances = output,
                mainOutOfBoundsHazardMaxHeight = LevelHazardHeightControllerManager.MaxControllerHeight,
                mainOutOfBoundsHazardHeight = MainOutOfBoundsHazard.Height,
                mainOutOfBoundsHazardType = MainOutOfBoundsHazard.Type,
                baseInitialSpeed = minSpeed,
                fullInitialSpeed = maxSpeed,
                horizontalDirection = new float2(Mathf.Sin(yawRad), Mathf.Cos(yawRad)),
                movementDirectionRightInitialAngularSpeed = -spin,
                initialWorldPosition2d = start,
                terrainSize = TerrainManager.TerrainSize,
                absoluteVerticalGravity = -Physics.gravity.y,
                ballMass = ball.Rigidbody.mass,
                ballRadius = ball.Collider.radius,
                ballMaxAngularSpeed = ball.Rigidbody.maxAngularVelocity,
                ballFullStopMinDampingSpeed = GameManager.GolfBallSettings.FullStopMinDampingSpeed,
                ballFullStopMaxDampingSpeed = GameManager.GolfBallSettings.FullStopMaxDampingSpeed,
                ballFullStopLinearDamping = GameManager.GolfBallSettings.FullStopLinearDamping,
                deltaTime = Time.fixedDeltaTime,
            }.Schedule(RibbonModel.SampleCount, 1);
        }

        private void Disable(Exception e)
        {
            _disabled = true;
            Plugin.Log.LogError($"The reach area is turned off for this session ({e.GetType().Name}: {e.Message}).");
        }
    }
}
