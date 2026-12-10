using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace HenlosMinimap
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.henlosminimap";
        public const string Name = "Henlo's Minimap";
        /// <summary>The only place the version is written; AssemblyInfo.cs uses it.</summary>
        public const string Version = "0.1.0";

        internal static ManualLogSource Log;
        internal static Harmony Harmony;

        private MinimapView _view;
        private readonly PlayerTracker _players = new PlayerTracker();
        private readonly ReachFan _fan = new ReachFan();
        private System.Action<ViewState> _addOthers;
        private Vector2 _lastAnchor = new Vector2(-1f, -1f);
        private Vector2 _lastSize;

        private void Awake()
        {
            Log = Logger;
            Settings.Bind(Config);

            GameAccess.Init();
            foreach (string missing in GameAccess.Missing)
                Log.LogWarning($"Not found in this version of the game: {missing}");

            Harmony = new Harmony(Guid);
            if (GameAccess.ShotEstimateReady)
                PatchPowerBar();
            if (GameAccess.FeatureWorks(GameAccess.MapFeature))
                MapBuilder.Init();
            Log.LogInfo($"{Name} {Version} loaded.");
        }

        private static void PatchPowerBar()
        {
            try
            {
                System.Type bar = typeof(SwingPowerBarUi);
                System.Type patches = typeof(Patches.PowerBarPatches);
                Harmony.Patch(AccessTools.Method(bar, "SetTerrainLayers"), postfix: new HarmonyMethod(patches, nameof(Patches.PowerBarPatches.SetTerrainLayersPostfix)));
                Harmony.Patch(AccessTools.Method(bar, "HideTerrainLayers"), postfix: new HarmonyMethod(patches, nameof(Patches.PowerBarPatches.HideTerrainLayersPostfix)));
                Harmony.Patch(AccessTools.Method(bar, "SetNormalizedPower"), postfix: new HarmonyMethod(patches, nameof(Patches.PowerBarPatches.SetNormalizedPowerPostfix)));
            }
            catch (System.Exception e)
            {
                Log.LogError($"The shot line is off: the power bar hooks could not be added ({e.Message}).");
                Harmony.UnpatchSelf();
            }
        }

        private void Update()
        {
            if (GameAccess.FeatureWorks(GameAccess.MapFeature))
            {
                HoleContext.Tick();
                MapBuilder.Tick();
                if (Keys.Pressed(Settings.DebugDumpKey.Value))
                {
                    MapBuilder.Dump();
                    _fan.ParityCheck();
                }
            }
            if (GameAccess.ReachFanReady)
                _fan.Update();
            if (_view != null && Keys.Pressed(Settings.ToggleKey.Value))
                _view.Hidden = !_view.Hidden;
        }

        private void LateUpdate()
        {
            // Always complete anything scheduled this frame, even if the view is not up.
            _fan.LateUpdate();
            if (!GameAccess.FeatureWorks(GameAccess.ViewFeature))
                return;
            if (_view == null)
            {
                if (GameManager.LocalPlayerInfo == null)
                    return;
                _view = new MinimapView { Fan = _fan };
            }
            ApplyLayout();
            float dt = Time.unscaledDeltaTime;
            _players.Tick(dt);
            if (_addOthers == null)
                _addOthers = AddOthers;
            _view.Tick(dt, _addOthers);
        }

        private void AddOthers(ViewState state)
        {
            var options = new OthersOptions
            {
                LocalTeam = _players.LocalTeam,
                ShowOthers = Settings.ShowOtherPlayers.Value,
                TeammatesOnly = Settings.TeammatesOnly.Value,
                ShowOtherBalls = Settings.ShowOtherBalls.Value,
                EdgePointers = Settings.EdgePointers.Value,
            };
            Vector3 local = GameManager.LocalPlayerInfo != null ? GameManager.LocalPlayerInfo.transform.position : Vector3.zero;
            ViewModel.AddOthers(state, _players.Table, options, local);
        }

        private void ApplyLayout()
        {
            Vector2 canvas = _view.CanvasSize;
            float h = canvas.y * Settings.HeightPercent.Value / 100f;
            var size = new Vector2(h * Settings.Aspect.Value, h);
            var anchor = new Vector2(Settings.AnchorX.Value, Settings.AnchorY.Value);
            if (anchor == _lastAnchor && size == _lastSize)
                return;
            _lastAnchor = anchor;
            _lastSize = size;
            _view.SetLayout(anchor, size);
        }

        private void OnDestroy()
        {
            _fan.Dispose();
            MapBuilder.Shutdown();
            _view?.Destroy();
            Harmony?.UnpatchSelf();
        }
    }
}
