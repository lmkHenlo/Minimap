using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Every game member the mod depends on, checked once at startup. A missing member turns off only the
    /// feature that needs it. tools/Dev runs the same checks on the game's DLL (dotnet run -- check).
    /// </summary>
    internal static class GameAccess
    {
        internal enum Kind { Type, Method, Property, StaticField, Field, MethodPrefix }

        internal readonly struct Need
        {
            internal readonly string Type;
            internal readonly string Member;
            internal readonly Kind Kind;
            internal readonly string Feature;
            /// <summary>For fields: the field type's full name as Mono.Cecil writes it, or null for any.</summary>
            internal readonly string FieldType;

            internal Need(string type, string member, Kind kind, string feature, string fieldType = null)
            {
                Type = type;
                Member = member;
                Kind = kind;
                Feature = feature;
                FieldType = fieldType;
            }

            public override string ToString() => Member == null ? Type : Type + "." + Member;
        }

        internal const string ShotFeature = "shot line";
        internal const string FanFeature = "reach area";
        internal const string MapFeature = "hole map";
        internal const string HazardSkipFeature = "skipping the game's level hazard check while reading terrain heights (used when building maps on holes with level hazards)";
        internal const string GroundReaderFeature = "reading the ground of a new hole off the main thread";
        internal const string ViewFeature = "minimap view";
        internal const string LayoutFeature = "layout editing";
        internal const string HudFadeFeature = "fading with the game HUD";
        internal const string QuickChatFeature = "making room for the quick chat";
        internal const string ScoreboardFeature = "hiding while the scoreboard or the loading screen is up";
        internal const string MenuInputFeature = "pausing game input with the game's menu input mode while editing the layout";
        internal const string InputBlockFeature = "skipping the game's player input while editing the layout (used when the menu input mode can't be)";
        internal const string PoolsFeature = "pools of water and lava on the map";
        internal const string PlacesFeature = "item boxes and checkpoints on the map";
        internal const string JumpPadsFeature = "jump pads on the map";
        internal const string HudStyleFeature = "matching the game's HUD font and wind badge";
        internal const string PlaceHooksFeature = "finding item boxes, checkpoints and jump pads without searching the scene";
        internal const string HudHookFeature = "finding the game's wind readout without searching the scene";
        internal const string AimLineFeature = "the watched player's aim line";
        internal const string TypingFeature = "check that ignores the minimap's keys while the chat or dev console is open";
        internal const string CoverFeature = "trees and structures on the map";
        internal const string FullMapZoomFeature = "pausing swing pitch and gamepad look while the full map is up";
        internal const string SceneRenderFeature = "real trees and structures, and the satellite style";
        internal const string MovingLavaFeature = "smooth rising and falling lava in the Drawn and Satellite styles";

        internal const string CacheRunFeature = "saving every hole's map ahead of time";

        /// <summary>The game's pitch check, a compiler-named local function of PlayerInput.Update (its number changes between builds).</summary>
        internal const string CanChangePitchPrefix = "<Update>g__CanChangePitch|";

        /// <summary>The members looked up by name or used across a game update boundary.</summary>
        internal static readonly Need[] Needs =
        {
            new Need("PlayerGolfer", "estimatedDistances", Kind.StaticField, ShotFeature,
                     "Unity.Collections.NativeArray`1<PlayerGolfer/SwingDistanceEstimation>"),
            new Need("PlayerGolfer", "distanceEstimationNormalizedInitialSpeeds", Kind.StaticField, FanFeature,
                     "Unity.Collections.NativeArray`1<System.Single>"),
            new Need("PlayerGolfer", "desiredDistanceRequiredNormalizedSpeed", Kind.StaticField, ShotFeature,
                     "Unity.Collections.NativeReference`1<System.Single>"),
            new Need("SwingPowerBarUi", "SetTerrainLayers", Kind.Method, ShotFeature),
            new Need("SwingPowerBarUi", "HideTerrainLayers", Kind.Method, ShotFeature),
            new Need("SwingPowerBarUi", "SetNormalizedPower", Kind.Method, ShotFeature),
            new Need("Brimstone.BallDistanceJobs.CalculateFirstGroundHitDistancesJob", null, Kind.Type, FanFeature),
            new Need("Brimstone.BallDistanceJobs.CalculateGroundRollStopDistancesJob", null, Kind.Type, FanFeature),
            new Need("TerrainManager", "GetDominantGlobalLayerAtPoint", Kind.Method, MapFeature),
            new Need("TerrainManager", "GetWorldHeightAtPoint", Kind.Method, MapFeature),
            new Need("BoundsManager", "TryGetLevelHazardHeightAt", Kind.Method, HazardSkipFeature),
            new Need("TerrainManager", "OnDestroy", Kind.Method, GroundReaderFeature),
            new Need("TerrainManager", "Terrains", Kind.Property, GroundReaderFeature),
            new Need("TerrainManager", "AllTerrainHeights", Kind.Property, GroundReaderFeature),
            new Need("TerrainManager", "AllTerrainLayerWeights", Kind.Property, GroundReaderFeature),
            new Need("TerrainManager", "AllTerrainHeightOverrides", Kind.Property, GroundReaderFeature),
            new Need("TerrainManager", "SpatiallyHashedJobsTerrains", Kind.Property, GroundReaderFeature),
            new Need("TerrainManager", "GlobalTerrainLayerIndicesPerLevelTerrainLayer", Kind.Property, GroundReaderFeature),
            new Need("BoundsManager", "LevelBoundsWorldCurves", Kind.Property, MapFeature),
            new Need("BoundsManager", "LevelBoundsCurveStartIndices", Kind.Property, MapFeature),
            new Need("MainOutOfBoundsHazard", "Height", Kind.Property, MapFeature),
            new Need("CursorManager", "SetCursorForceUnlocked", Kind.Method, LayoutFeature),
            new Need("CameraModuleController", "CurrentModuleType", Kind.Property, ViewFeature),
            new Need("CameraModuleController", "TryGetOrbitModule", Kind.Method, ViewFeature),
            new Need("CameraModuleController", "TryGetFirstPersonModule", Kind.Method, ViewFeature),
            new Need("HudManager", "canvasGroup", Kind.Field, HudFadeFeature, "UnityEngine.CanvasGroup"),
            new Need("BoundsManager", "SecondaryOutOfBoundsHazardInstances", Kind.Property, PoolsFeature),
            new Need("ItemSpawner", "NetworkhasItemBox", Kind.Property, PlacesFeature),
            new Need("ItemSpawner", "NetworkvisualsFill", Kind.Property, PlacesFeature),
            new Need("ItemSpawner", "visuals", Kind.Field, PlacesFeature, "ItemSpawnerVisuals"),
            new Need("ItemSpawnerVisuals", "type", Kind.Field, PlacesFeature, "ItemSpawnerVisualType"),
            new Need("Checkpoint", "isVisuallyActive", Kind.Field, PlacesFeature, "System.Boolean"),
            new Need("JumpPad", "playerJump", Kind.Field, JumpPadsFeature, "Brimstone.Level.JumpPadSpawner/JumpSettings"),
            new Need("PauseMenu", "IsPaused", Kind.Property, HudFadeFeature),
            new Need("Scoreboard", "IsVisible", Kind.Property, ScoreboardFeature),
            new Need("QuickChat", "IsVisible", Kind.Property, QuickChatFeature),
            new Need("QuickChat", "quickChat", Kind.Field, QuickChatFeature, "QuickChatUi"),
            new Need("LoadingScreen", "IsVisible", Kind.Property, ScoreboardFeature),
            new Need("LoadingScreen", "IsFadingScreenOut", Kind.Property, ScoreboardFeature),
            new Need("WindInfoUi", "windSpeedLabel", Kind.Field, HudStyleFeature, "TMPro.TextMeshProUGUI"),
            new Need("WindInfoUi", "background", Kind.Field, HudStyleFeature, "UnityEngine.UI.Image"),
            new Need("WindInfoUi", "arrow", Kind.Field, HudStyleFeature, "UnityEngine.UI.Image"),
            new Need("WindInfoUi", "arrowOutline", Kind.Field, HudStyleFeature, "UnityEngine.UI.Image"),
            new Need("InputManager", "EnableMode", Kind.Method, MenuInputFeature),
            new Need("InputManager", "DisableMode", Kind.Method, MenuInputFeature),
            new Need("InputManager", "CurrentModeMask", Kind.Property, MenuInputFeature),
            new Need("InputModeExtensions", "HasMode", Kind.Method, MenuInputFeature),
            new Need("InputMode", "Paused", Kind.StaticField, MenuInputFeature),
            new Need("InputManager", "CurrentModeMask", Kind.Property, TypingFeature),
            new Need("InputModeExtensions", "HasMode", Kind.Method, TypingFeature),
            new Need("InputMode", "TextChat", Kind.StaticField, TypingFeature),
            new Need("InputMode", "DevConsole", Kind.StaticField, TypingFeature),
            new Need("PlayerInput", "Update", Kind.Method, InputBlockFeature),
            new Need("PlayerInfo", "Movement", Kind.Property, InputBlockFeature),
            new Need("PlayerMovement", "moveVector2d", Kind.Field, InputBlockFeature, "UnityEngine.Vector2"),
            new Need("PlayerMovement", "rawMoveVector2d", Kind.Field, InputBlockFeature, "UnityEngine.Vector2"),
            new Need("PlayerInput", CanChangePitchPrefix, Kind.MethodPrefix, FullMapZoomFeature),
            new Need("PlayerInput", "UsingGamepad", Kind.Property, FullMapZoomFeature),
            new Need("OrbitCameraModule", "Rotate", Kind.Method, FullMapZoomFeature),
            new Need("FirstPersonCameraModule", "Rotate", Kind.Method, FullMapZoomFeature),
            new Need("PlayerGolfer", "IsAimingSwingNetworked", Kind.Method, AimLineFeature),
            new Need("WindInfoUi", "Start", Kind.Method, HudHookFeature),
            new Need("ItemSpawner", "Awake", Kind.Method, PlaceHooksFeature),
            new Need("ItemSpawner", "OnDestroy", Kind.Method, PlaceHooksFeature),
            new Need("Checkpoint", "Awake", Kind.Method, PlaceHooksFeature),
            new Need("Checkpoint", "OnDestroy", Kind.Method, PlaceHooksFeature),
            new Need("JumpPad", "Awake", Kind.Method, PlaceHooksFeature),
            new Need("JumpPad", "OnDestroy", Kind.Method, PlaceHooksFeature),
            new Need("GameManager", "LayerSettings", Kind.Property, CoverFeature),
            new Need("LayerSettings", "FoliageMask", Kind.Property, CoverFeature),
            new Need("LayerSettings", "ExplosionOccludersMask", Kind.Property, CoverFeature),
            new Need("LayerSettings", "TerrainMask", Kind.Property, CoverFeature),
            new Need("LayerSettings", "TerrainAdditionLayer", Kind.Property, CoverFeature),
            new Need("Foliage", null, Kind.Type, CoverFeature),
            new Need("GameManager", "LayerSettings", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "StationaryBallLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "DynamicBallLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "HittablesLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "GolfCartPassengersLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "ElectromagnetShieldLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "PlayerLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "GolfCartLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "VfxLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "ItemsLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "IceBlockLayer", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "TrafficVehiclesMask", Kind.Property, SceneRenderFeature),
            new Need("LayerSettings", "TerrainMask", Kind.Property, SceneRenderFeature),
            new Need("LevelHazardHeightController", null, Kind.Type, MovingLavaFeature),
            new Need("LevelHazardHeightController", "HazardType", Kind.Property, MovingLavaFeature),
            new Need("LevelHazardHeightController", "TargetHeight", Kind.Property, MovingLavaFeature),
            new Need("LevelHazardHeightController", "TryGetMaxHeight", Kind.Method, MovingLavaFeature),
            new Need("CourseManager", "ServerSetCourse", Kind.Method, CacheRunFeature),
            new Need("CourseManager", "StartCourse", Kind.Method, CacheRunFeature),
            new Need("CourseManager", "SkipHole", Kind.Method, CacheRunFeature),
            new Need("CourseManager", "EndCourse", Kind.Method, CacheRunFeature),
            new Need("CourseManager", "CurrentHoleCourseIndex", Kind.Property, CacheRunFeature),
            new Need("CourseManager", "CurrentHoleGlobalIndex", Kind.Property, CacheRunFeature),
            new Need("MatchSetupMenu", "RandomCourseData", Kind.Property, CacheRunFeature),
            new Need("CourseData", "OverrideHoles", Kind.Method, CacheRunFeature),
            new Need("HoleData", "Difficulty", Kind.Property, CacheRunFeature),
            new Need("HoleData", "GlobalIndex", Kind.Property, CacheRunFeature),
            new Need("BNetworkManager", "IsChangingSceneOrShuttingDown", Kind.Property, CacheRunFeature),
            new Need("PauseMenu", "IsPaused", Kind.Property, CacheRunFeature),
        };

        private static readonly List<string> _missing = new List<string>();
        private static readonly HashSet<string> _brokenFeatures = new HashSet<string>();

        internal static IReadOnlyList<string> Missing => _missing;
        internal static bool ShotEstimateReady { get; private set; }
        internal static bool ReachFanReady { get; private set; }

        private static AccessTools.FieldRef<NativeArray<PlayerGolfer.SwingDistanceEstimation>> _estimated;
        private static AccessTools.FieldRef<NativeArray<float>> _speeds;
        private static AccessTools.FieldRef<NativeReference<float>> _flagSpeed;
        private static AccessTools.FieldRef<HudManager, CanvasGroup> _hudGroup;
        private static Func<bool> _isPaused;
        /// <summary>What can be up over the whole HUD, or null when that can't be read.</summary>
        private static Func<bool>[] _covers;
        private static AccessTools.FieldRef<ItemSpawner, ItemSpawnerVisuals> _spawnerVisuals;
        private static AccessTools.FieldRef<ItemSpawnerVisuals, ItemSpawnerVisualType> _visualType;
        private static AccessTools.FieldRef<Checkpoint, bool> _checkpointLit;
        private static AccessTools.FieldRef<JumpPad, Brimstone.Level.JumpPadSpawner.JumpSettings> _playerJump;
        private static AccessTools.FieldRef<WindInfoUi, TMPro.TextMeshProUGUI> _windLabel;
        private static AccessTools.FieldRef<WindInfoUi, UnityEngine.UI.Image> _windBackground, _windArrow, _windArrowOutline;

        internal static bool FeatureWorks(string feature) => !_brokenFeatures.Contains(feature);

        internal static void Init()
        {
            _missing.Clear();
            _brokenFeatures.Clear();
            foreach (Need need in Needs)
            {
                if (!Exists(need))
                {
                    _missing.Add($"{need} (turns off the {need.Feature})");
                    _brokenFeatures.Add(need.Feature);
                }
            }

            if (FeatureWorks(ShotFeature))
            {
                _estimated = StaticRef<NativeArray<PlayerGolfer.SwingDistanceEstimation>>("estimatedDistances");
                _flagSpeed = StaticRef<NativeReference<float>>("desiredDistanceRequiredNormalizedSpeed");
            }
            if (FeatureWorks(FanFeature))
                _speeds = StaticRef<NativeArray<float>>("distanceEstimationNormalizedInitialSpeeds");

            if (FeatureWorks(HudFadeFeature))
            {
                try { _hudGroup = AccessTools.FieldRefAccess<HudManager, CanvasGroup>("canvasGroup"); }
                catch (Exception e) { _missing.Add($"HudManager.canvasGroup could not be read ({e.GetType().Name})"); }
                try { _isPaused = StaticGetter("PauseMenu", "IsPaused"); }
                catch (Exception e) { _missing.Add($"PauseMenu.IsPaused could not be read ({e.GetType().Name})"); }
            }

            _covers = null;
            if (FeatureWorks(ScoreboardFeature))
            {
                try { _covers = new[] { StaticGetter("Scoreboard", "IsVisible"), StaticGetter("LoadingScreen", "IsVisible"), StaticGetter("LoadingScreen", "IsFadingScreenOut") }; }
                catch (Exception e) { _missing.Add($"whether the scoreboard is up could not be read ({e.GetType().Name})"); }
            }

            if (FeatureWorks(PlacesFeature))
            {
                try
                {
                    _spawnerVisuals = AccessTools.FieldRefAccess<ItemSpawner, ItemSpawnerVisuals>("visuals");
                    _visualType = AccessTools.FieldRefAccess<ItemSpawnerVisuals, ItemSpawnerVisualType>("type");
                    _checkpointLit = AccessTools.FieldRefAccess<Checkpoint, bool>("isVisuallyActive");
                }
                catch (Exception e) { _missing.Add($"item box or checkpoint fields could not be read ({e.GetType().Name})"); }
            }

            if (FeatureWorks(JumpPadsFeature))
            {
                try { _playerJump = AccessTools.FieldRefAccess<JumpPad, Brimstone.Level.JumpPadSpawner.JumpSettings>("playerJump"); }
                catch (Exception e) { _missing.Add($"JumpPad.playerJump could not be read ({e.GetType().Name})"); }
            }

            if (FeatureWorks(HudStyleFeature))
            {
                try
                {
                    _windLabel = AccessTools.FieldRefAccess<WindInfoUi, TMPro.TextMeshProUGUI>("windSpeedLabel");
                    _windBackground = AccessTools.FieldRefAccess<WindInfoUi, UnityEngine.UI.Image>("background");
                    _windArrow = AccessTools.FieldRefAccess<WindInfoUi, UnityEngine.UI.Image>("arrow");
                    _windArrowOutline = AccessTools.FieldRefAccess<WindInfoUi, UnityEngine.UI.Image>("arrowOutline");
                }
                catch (Exception e)
                {
                    _missing.Add($"the game's wind badge could not be read ({e.GetType().Name})");
                    _brokenFeatures.Add(HudStyleFeature);
                }
            }

            ShotEstimateReady = FeatureWorks(ShotFeature) && _estimated != null && _flagSpeed != null;
            ReachFanReady = ShotEstimateReady && FeatureWorks(FanFeature) && _speeds != null;
        }

        private static bool Exists(Need need)
        {
            Type type = AccessTools.TypeByName(need.Type);
            if (type == null)
                return false;
            switch (need.Kind)
            {
                case Kind.Type:
                    return true;
                case Kind.Method:
                    return AccessTools.Method(type, need.Member) != null;
                case Kind.Property:
                    return AccessTools.Property(type, need.Member) != null;
                case Kind.MethodPrefix:
                    return MethodByPrefix(type, need.Member) != null;
                default:
                    FieldInfo field = AccessTools.Field(type, need.Member);
                    return field != null && field.IsStatic == (need.Kind == Kind.StaticField);
            }
        }

        /// <summary>The first method of <paramref name="type"/> whose name starts with <paramref name="prefix"/>, or null.</summary>
        internal static MethodInfo MethodByPrefix(Type type, string prefix)
        {
            foreach (MethodInfo m in AccessTools.GetDeclaredMethods(type))
                if (m.Name.StartsWith(prefix, StringComparison.Ordinal))
                    return m;
            return null;
        }

        private static Func<bool> StaticGetter(string type, string property) =>
            (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), AccessTools.PropertyGetter(AccessTools.TypeByName(type), property));

        private static AccessTools.FieldRef<T> StaticRef<T>(string field)
        {
            try
            {
                return AccessTools.StaticFieldRefAccess<T>(AccessTools.Field(typeof(PlayerGolfer), field));
            }
            catch (Exception e)
            {
                _missing.Add($"PlayerGolfer.{field} could not be read ({e.GetType().Name})");
                return null;
            }
        }

        /// <summary>The game's 301 predicted landings. Only valid right after the game completes its job.</summary>
        internal static NativeArray<PlayerGolfer.SwingDistanceEstimation> EstimatedDistances() => _estimated();

        /// <summary>The 301 normalised launch speeds the game estimates at (i / 300).</summary>
        internal static NativeArray<float> NormalizedInitialSpeeds() => _speeds();

        /// <summary>The normalised speed that reaches the flag, or a negative value when there is none.</summary>
        internal static float FlagRequiredSpeed()
        {
            NativeReference<float> r = _flagSpeed();
            return r.IsCreated ? r.Value : -1f;
        }

        /// <summary>An item spawner's type: 0 regular, 1 mobility, 2 jump (0 when it can't be read).</summary>
        internal static byte SpawnerType(ItemSpawner spawner)
        {
            if (_spawnerVisuals == null || _visualType == null)
                return 0;
            ItemSpawnerVisuals visuals = _spawnerVisuals(spawner);
            return visuals == null ? (byte)0 : (byte)_visualType(visuals);
        }

        /// <summary>Whether a checkpoint is lit as yours (or the spectated player's); falls back to the game's local lookup.</summary>
        internal static bool CheckpointLit(Checkpoint checkpoint)
        {
            if (_checkpointLit != null)
                return _checkpointLit(checkpoint);
            return CheckpointManager.TryGetLocalPlayerActiveCheckpoint(out Checkpoint active) && active == checkpoint;
        }

        /// <summary>Which way a jump pad launches a player (pitch 45 degrees assumed when it can't be read).</summary>
        internal static JumpPadInfo JumpPadLaunch(JumpPad pad)
        {
            float pitch = _playerJump != null ? _playerJump(pad).pitch : 45f;
            return JumpPadInfo.From(pad.transform.forward, pitch);
        }

        /// <summary>The game's wind readout parts, or false when any is missing (the strip then uses its own style).</summary>
        internal static bool TryWindParts(WindInfoUi ui, out TMPro.TextMeshProUGUI label, out UnityEngine.UI.Image background,
                                          out UnityEngine.UI.Image arrow, out UnityEngine.UI.Image outline)
        {
            label = null; background = arrow = outline = null;
            if (ui == null || _windLabel == null || !FeatureWorks(HudStyleFeature))
                return false;
            label = _windLabel(ui);
            background = _windBackground(ui);
            arrow = _windArrow(ui);
            outline = _windArrowOutline(ui);
            return label != null && background != null && arrow != null && outline != null;
        }

        /// <summary>Whether the game's pause menu is open; false when it can't be read.</summary>
        internal static bool GamePaused()
        {
            try
            {
                return _isPaused != null && _isPaused();
            }
            catch (Exception)
            {
                _isPaused = null; // stop asking a member that throws
                return false;
            }
        }

        /// <summary>Whether the game's scoreboard or its loading screen is up; false when it can't be read.</summary>
        internal static bool ScreenCovered()
        {
            if (_covers == null)
                return false;
            try
            {
                foreach (Func<bool> up in _covers)
                    if (up())
                        return true;
            }
            catch (Exception)
            {
                _covers = null; // stop asking members that throw
            }
            return false;
        }

        /// <summary>How visible the game's HUD is (0 to 1); 1 when it can't be read.</summary>
        internal static float HudAlpha()
        {
            if (_hudGroup == null || !SingletonBehaviour<HudManager>.HasInstance)
                return 1f;
            CanvasGroup group = _hudGroup(SingletonBehaviour<HudManager>.Instance);
            return group != null ? group.alpha : 1f;
        }

        /// <summary>The gameplay camera's yaw in degrees (Unity convention: 0 = +Z, 90 = +X).</summary>
        internal static bool TryGetCameraYaw(out float yawDeg)
        {
            switch (CameraModuleController.CurrentModuleType)
            {
                case CameraModuleType.Orbit:
                    if (CameraModuleController.TryGetOrbitModule(out OrbitCameraModule orbit))
                    {
                        yawDeg = orbit.Yaw;
                        return true;
                    }
                    break;
                case CameraModuleType.FirstPerson:
                    if (CameraModuleController.TryGetFirstPersonModule(out FirstPersonCameraModule firstPerson))
                    {
                        yawDeg = firstPerson.Yaw;
                        return true;
                    }
                    break;
            }
            yawDeg = 0f;
            return false;
        }
    }
}
