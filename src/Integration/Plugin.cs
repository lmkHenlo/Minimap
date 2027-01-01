using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Minimap
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.lmkhenlo.minimap";
        public const string Name = "Minimap";
        /// <summary>The only place the version is written; AssemblyInfo.cs uses it.</summary>
        public const string Version = "0.2.0";

        internal static ManualLogSource Log;
        internal static Harmony Harmony;

        private MinimapView _view;
        private LayoutEditor _editor;
        private InfoStrip _strip;
        private readonly PlayerTracker _players = new PlayerTracker();
        private readonly PlaceTracker _places = new PlaceTracker();
        private readonly ReachFan _fan = new ReachFan();
        private System.Action<ViewState> _addOthers;
        private Vector2 _lastAnchor = new Vector2(-1f, -1f);
        private Vector2 _lastSize;
        private FullMapView _fullMap;
        private readonly FullMapInput _fullMapInput = new FullMapInput();
        private readonly ScreenNotice _notice = new ScreenNotice();
        private readonly FullMapZoom _fullMapZoom = new FullMapZoom();
        private static bool _gamepadLookGate;
        private (int, bool, Vector2, Vector2?, Vector2, Rect) _fullMapKey;

        private void Awake()
        {
            Log = Logger;
            Settings.Bind(Config);
            ApplyTeamColours();
            Hitches.Enabled = Settings.LogTimings.Value;
            Settings.LogTimings.SettingChanged += (_, __) => Hitches.Enabled = Settings.LogTimings.Value;
            Settings.RedTeamColour.SettingChanged += (_, __) => ApplyTeamColours();
            Settings.BlueTeamColour.SettingChanged += (_, __) => ApplyTeamColours();

            GameAccess.Init();
            foreach (string missing in GameAccess.Missing)
                Log.LogWarning($"Not found in this version of the game: {missing}");

            Harmony = new Harmony(Guid);
            if (GameAccess.ShotEstimateReady)
                PatchPowerBar();
            if (GameAccess.FeatureWorks(GameAccess.InputBlockFeature))
                PatchInputGate();
            if (!GameAccess.FeatureWorks(GameAccess.MenuInputFeature) && !GameAccess.FeatureWorks(GameAccess.InputBlockFeature))
                Log.LogWarning("Game input is not paused while editing the layout in this version of the game; clicks and movement there may also reach the game.");
            if (GameAccess.FeatureWorks(GameAccess.PlaceHooksFeature))
                PatchPlaces();
            if (GameAccess.FeatureWorks(GameAccess.HudStyleFeature) && GameAccess.FeatureWorks(GameAccess.HudHookFeature))
                PatchHudStyle();
            if (GameAccess.FeatureWorks(GameAccess.FullMapZoomFeature))
                PatchFullMapGate();
            else
                Log.LogWarning("While the full map is up, the mouse wheel may also change swing pitch and the right stick may also turn the camera in this version of the game.");
            if (GameAccess.FeatureWorks(GameAccess.MapFeature))
            {
                PatchHazardSkip();
                PatchTerrainGone();
                MapBuilder.Init();
            }
            Log.LogInfo($"{Name} {Version} loaded.");
        }

        private static void ApplyTeamColours() => TeamColours.Apply(Settings.RedTeamColour.Value, Settings.BlueTeamColour.Value);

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

        /// <summary>Kept apart so a game without this member turns off only the gamepad look pause.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static bool UsingGamepad() => global::PlayerInput.UsingGamepad;

        private static void PatchPlaces()
        {
            try
            {
                System.Type p = typeof(Patches.PlacePatches);
                void Hook(System.Type type, string method, string postfix) =>
                    Harmony.Patch(AccessTools.Method(type, method), postfix: new HarmonyMethod(p, postfix));
                Hook(typeof(ItemSpawner), "Awake", nameof(Patches.PlacePatches.SpawnerAwakePostfix));
                Hook(typeof(ItemSpawner), "OnDestroy", nameof(Patches.PlacePatches.SpawnerDestroyPostfix));
                Hook(typeof(Checkpoint), "Awake", nameof(Patches.PlacePatches.CheckpointAwakePostfix));
                Hook(typeof(Checkpoint), "OnDestroy", nameof(Patches.PlacePatches.CheckpointDestroyPostfix));
                Hook(typeof(JumpPad), "Awake", nameof(Patches.PlacePatches.JumpPadAwakePostfix));
                Hook(typeof(JumpPad), "OnDestroy", nameof(Patches.PlacePatches.JumpPadDestroyPostfix));
                PlaceHooks.Hooked = true;
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"Item boxes, checkpoints and jump pads will be searched for in the scene ({e.Message}).");
            }
        }

        private static void PatchHudStyle()
        {
            try
            {
                Harmony.Patch(AccessTools.Method(typeof(WindInfoUi), "Start"),
                              postfix: new HarmonyMethod(typeof(Patches.HudStylePatches), nameof(Patches.HudStylePatches.StartPostfix)));
                HudStyle.Hooked = true;
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"The info strip will search the scene for the game's wind readout ({e.Message}).");
            }
        }

        private static void PatchFullMapGate()
        {
            try
            {
                System.Type gate = typeof(Patches.FullMapGate);
                Harmony.Patch(GameAccess.MethodByPrefix(typeof(global::PlayerInput), GameAccess.CanChangePitchPrefix),
                              postfix: new HarmonyMethod(gate, nameof(Patches.FullMapGate.CanChangePitchPostfix)));
                var rotate = new HarmonyMethod(gate, nameof(Patches.FullMapGate.RotatePrefix));
                Harmony.Patch(AccessTools.Method(typeof(OrbitCameraModule), "Rotate"), prefix: rotate);
                Harmony.Patch(AccessTools.Method(typeof(FirstPersonCameraModule), "Rotate"), prefix: rotate);
                _gamepadLookGate = true;
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"Swing pitch and gamepad look will not be paused while the full map is up ({e.Message}).");
            }
        }

        private static void PatchHazardSkip()
        {
            if (!GameAccess.FeatureWorks(GameAccess.HazardSkipFeature))
            {
                Log.LogWarning("Map heights leave out raised terrain pieces in this version of the game (the hazard check could not be skipped).");
                return;
            }
            try
            {
                Harmony.Patch(AccessTools.Method(typeof(global::BoundsManager), "TryGetLevelHazardHeightAt"),
                              prefix: new HarmonyMethod(typeof(Patches.HazardSkip), nameof(Patches.HazardSkip.TryGetLevelHazardHeightAtPrefix)));
                TerrainSampler.HazardSkipReady = true;
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"Map heights leave out raised terrain pieces: the hazard check could not be skipped ({e.Message}).");
            }
        }

        private static void PatchTerrainGone()
        {
            if (!GameAccess.FeatureWorks(GameAccess.GroundReaderFeature))
                return; // the ground is read on the main thread
            try
            {
                Harmony.Patch(AccessTools.Method(typeof(global::TerrainManager), "OnDestroy"),
                              prefix: new HarmonyMethod(typeof(Patches.TerrainGone), nameof(Patches.TerrainGone.OnDestroyPrefix)));
                LiveTerrain.Ready = true;
            }
            catch (System.Exception e)
            {
                Log.LogInfo($"The ground of new holes is read on the main thread, which takes longer ({e.Message}).");
            }
        }

        private static void PatchInputGate()
        {
            try
            {
                Harmony.Patch(AccessTools.Method(typeof(global::PlayerInput), "Update"),
                              prefix: new HarmonyMethod(typeof(Patches.InputGate), nameof(Patches.InputGate.UpdatePrefix)));
            }
            catch (System.Exception e)
            {
                Log.LogWarning($"Game input will not be paused while editing the layout ({e.Message}).");
            }
        }

        private GuardedStep[] _updateSteps, _lateSteps;
        private GuardedStep _createStep;
        private bool _viewOff;
        private static readonly System.Action<string> Report = m => Log.LogError(m);

        /// <summary>The per-frame steps, each turned off on its own if it fails (GuardedStep). Made once.</summary>
        private void MakeSteps()
        {
            System.Func<bool> map = () => GameAccess.FeatureWorks(GameAccess.MapFeature);
            _updateSteps = new[]
            {
                // First, so editing can always be left (and the game get its input back) whatever fails later.
                new GuardedStep("layout editing keys", EditKeys, ReleaseEditing),
                new GuardedStep("following the hole", HoleContext.Tick).When(map),
                new GuardedStep("building or loading the hole map", MapBuilder.Tick).When(map),
                DetailTiles.MakeStep().When(map),
                new GuardedStep("map dump key", DumpKey).When(map),
                new GuardedStep("overhead renders", SceneRender.Tick, SceneRender.TurnOff).When(map),
                new GuardedStep("map style key", StyleKey).When(map),
                new GuardedStep("saving every hole", HoleCaching.Tick, HoleCaching.TurnOff).When(map),
                new GuardedStep("letting go of memory", MemoryCare.Tick).When(map),
                new GuardedStep("messages on screen", _notice.Tick, _notice.Destroy),
                new GuardedStep("reading the shot estimate", EstimateReader.Sync).When(() => GameAccess.ShotEstimateReady),
                new GuardedStep("reach area", _fan.Update).When(() => GameAccess.ReachFanReady),
                new GuardedStep("minimap toggle key", ToggleKey),
            };
            _createStep = new GuardedStep("creating the minimap", CreateView, TurnViewOff);
            _lateSteps = new[]
            {
                new GuardedStep("layout editing", TickEditor, ReleaseEditing),
                new GuardedStep("full map", UpdateFullMap, CloseFullMap),
                new GuardedStep("tracking players", TickPlayers),
                new GuardedStep("finding item boxes, checkpoints and jump pads", TickPlaces),
                new GuardedStep("drawing the minimap", DrawView, TurnViewOff),
                new GuardedStep("info strip", TickStrip, HideStrip),
            };
        }

        private void Update()
        {
            Hitches.FrameStart(Time.frameCount, Time.unscaledDeltaTime * 1000f);
            if (_updateSteps == null)
                MakeSteps();
            GuardedStep.RunAll(_updateSteps, Report);
        }

        private void EditKeys()
        {
            if (_editor == null)
                return;
            if (!_lateSteps[0].Off && Keys.Pressed(Settings.EditLayoutKey.Value))
                _editor.Toggle();
            // Editing whose per-frame update stopped running (an earlier step failed) gives the game its input back.
            if (LayoutEditor.Active && !LayoutEditor.Live)
            {
                Log.LogWarning("Layout editing stopped updating; leaving it so the game gets its input back.");
                _editor.Exit();
            }
        }

        private void ReleaseEditing()
        {
            try { _editor?.Exit(); }
            finally { EditInput.Tick(false); }
        }

        private void DumpKey()
        {
            if (!Keys.Pressed(Settings.DebugDumpKey.Value))
                return;
            MapBuilder.Dump();
            _fan.ParityCheck();
        }

        /// <summary>Steps the map style (its own step, so it works whether or not the layout editor does).</summary>
        private void StyleKey()
        {
            if (!Keys.Pressed(Settings.MapStyleKey.Value))
                return;
            Settings.MapStyleChoice.Value = MapViews.Next(Settings.MapStyleChoice.Value);
            if (HoleContext.Hole != null)
                _notice.StyleChosen(NoticeText.Style(Settings.MapStyleChoice.Value, MapBuilder.OverheadWorks));
        }

        private void ToggleKey()
        {
            if (_view != null && Keys.Pressed(Settings.ToggleKey.Value))
                _view.Hidden = !_view.Hidden;
        }

        private void LateUpdate()
        {
            // Always complete anything scheduled this frame, even if the view is not up.
            using (Hitches.Measure("reach area (finishing)")) _fan.LateUpdate();
            if (!GameAccess.FeatureWorks(GameAccess.ViewFeature) || _viewOff || _lateSteps == null)
                return;
            if (_view == null && !_createStep.Run(Report))
                return;
            if (Settings.ResetLayout.Value)
            {
                LayoutEditor.ResetLayout();
                Settings.ResetLayout.Value = false;
            }
            foreach (GuardedStep step in _lateSteps)
            {
                step.Run(Report);
                if (_viewOff)
                    return;
            }
        }

        /// <summary>
        /// Made as soon as the game runs (start-up frames are long anyway), not when you first spawn into a hole:
        /// there it cost a visible hitch. It stays hidden until there is a hole to show. All or nothing: the parts
        /// are kept only if every one is made.
        /// </summary>
        private void CreateView()
        {
            MinimapView view = null;
            try
            {
                using (Hitches.Measure("creating the minimap: icons")) Sprites.Create();
                using (Hitches.Measure("creating the minimap: canvas and markers")) view = new MinimapView { Fan = _fan };
                using (Hitches.Measure("creating the minimap: map picture")) view.PrepareMapPicture();
                LayoutEditor editor;
                InfoStrip strip;
                using (Hitches.Measure("creating the minimap: layout editor")) editor = new LayoutEditor(view);
                using (Hitches.Measure("creating the minimap: info strip")) strip = new InfoStrip(view.Frame);
                _view = view;
                _editor = editor;
                _strip = strip;
            }
            catch
            {
                view?.Destroy();
                throw;
            }
        }

        /// <summary>The minimap can't be made or drawn: remove it for the session and give the game its input back.</summary>
        private void TurnViewOff()
        {
            _viewOff = true;
            try { ReleaseEditing(); }
            finally
            {
                CloseFullMapGates();
                _view?.Destroy();
                _view = null;
                _editor = null;
                _strip = null;
            }
        }

        private void TickEditor()
        {
            // Leave layout editing if the minimap can't be seen (no local player, switched off, the scoreboard up at the end of a hole).
            if (LayoutEditor.Active && (GameManager.LocalPlayerInfo == null || !Settings.Enabled.Value || _view.Hidden || _view.Covered))
                _editor.Exit();
            _editor.Tick();
        }

        private void CloseFullMap()
        {
            CloseFullMapGates();
            if (_view != null && _view.FullMap.HasValue)
            {
                _view.FullMap = null;
                _lastSize = Vector2.zero; // DrawView puts the minimap back where it was
            }
        }

        private static void CloseFullMapGates()
        {
            Patches.FullMapGate.Open.Set(false, Time.frameCount);
            Patches.FullMapGate.BlockLook.Set(false, Time.frameCount);
        }

        private void TickPlayers() => _players.Tick(Time.unscaledDeltaTime);

        private void TickPlaces() => _places.Tick(Time.unscaledTime);

        private void DrawView()
        {
            // The minimap's place and size are applied here, every frame the full map isn't showing, so a failed
            // full-map step can't stop layout changes (moving, resizing, a new resolution) from applying.
            if (!_view.FullMap.HasValue)
                ApplyLayout();
            if (_addOthers == null)
                _addOthers = AddOthers;
            _view.Tick(Time.unscaledDeltaTime, _addOthers);
        }

        private void TickStrip()
        {
            _strip.SetShown(!_view.FullMap.HasValue);
            _strip.Tick(_view.State, HoleContext.Hole != null && _view.State.Visible, HoleContext.Cup,
                        EstimateReader.Model, Time.unscaledTime);
        }

        private void HideStrip() => _strip?.SetShown(false);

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
            PlayerInfo watched = MinimapView.Spectated();
            if (watched != null)
                options.SpectatedId = watched.GetInstanceID();
            // Opponents fade with distance from whoever the map follows (you, or the player you watch).
            var local = new Vector3(state.FollowedWorld.x, 0f, state.FollowedWorld.y);
            // Item boxes and checkpoints first, so players and balls draw over them.
            ViewModel.AddPlaces(state, _places.Places, new PlaceOptions
            {
                ShowItemBoxes = Settings.ShowItemBoxes.Value,
                ShowCheckpoints = Settings.ShowCheckpoints.Value,
                ShowJumpPads = Settings.ShowJumpPads.Value,
            });
            ViewModel.AddOthers(state, _players.Table, options, local);
        }

        /// <summary>
        /// While the full map is open (its key or gamepad button held, or tapped in toggle mode; on a hole, not
        /// editing the layout), the minimap becomes a large panel in the middle of the screen showing the whole hole,
        /// tee straight below the pin; closed, it goes back.
        /// </summary>
        private void UpdateFullMap()
        {
            bool allowed = !LayoutEditor.Active && HoleContext.Hole != null && Settings.Enabled.Value;
            string keyName = Settings.FullMapKey.Value, button = Settings.FullMapButton.Value;
            bool held = Keys.Held(keyName) || Keys.ButtonHeld(button);
            bool pressed = Keys.Pressed(keyName) || Keys.ButtonPressed(button);
            bool open = _fullMapInput.Update(allowed, held, pressed, Settings.FullMapMode.Value);
            // While the scoreboard or the quick chat hides it, the wheel and the stick are the game's again.
            bool seen = open && !_view.Covered;
            Patches.FullMapGate.Open.Set(seen, Time.frameCount);
            Patches.FullMapGate.BlockLook.Set(seen && _gamepadLookGate && UsingGamepad(), Time.frameCount);
            if (!open)
            {
                _fullMapZoom.Update(false, 0f, 0f, 0f, 0f);
                if (_view.FullMap.HasValue)
                {
                    _view.FullMap = null;
                    _lastSize = Vector2.zero; // DrawView puts the minimap back where it was
                }
                return;
            }
            Vector2 canvas = _view.CanvasSize;
            Vector2? tee = HoleContext.Tee.HasValue ? new Vector2(HoleContext.Tee.Value.x, HoleContext.Tee.Value.z) : (Vector2?)null;
            var cup = new Vector2(HoleContext.Cup.x, HoleContext.Cup.z);
            var key = (HoleContext.Generation, HoleContext.BoundsReady, canvas, tee, cup, MapBuilder.CurrentWorldRect);
            if (!_fullMapKey.Equals(key))
            {
                _fullMapKey = key;
                _fullMap = FullMap.Fit(tee, cup, HoleContext.Polygons, MapBuilder.CurrentWorldRect, canvas);
            }
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            bool typing = TypingCheck.Typing;
            float notches = mouse != null && seen ? FullMapZoom.Notches(TypingGate.Zoom(mouse.scroll.ReadValue().y, typing)) : 0f;
            float stick = pad != null && seen ? TypingGate.Zoom(pad.rightStick.ReadValue().y, typing) : 0f;
            _fullMapZoom.Update(true, notches, stick, Time.unscaledDeltaTime, _fullMap.MetresAcross);
            _view.FullMap = FullMap.Zoomed(_fullMap, _fullMapZoom.Zoom, _view.State.FollowedWorld);
            _view.SetLayout(FullMap.PanelRect(_fullMap.PanelSize, canvas, Settings.FullMapPosition.Value));
            _lastSize = Vector2.zero;
        }

        private void ApplyLayout()
        {
            Vector2 canvas = _view.CanvasSize;
            var anchor = new Vector2(Settings.AnchorX.Value, Settings.AnchorY.Value);
            Rect r = LayoutMath.ToScreen(anchor, Settings.HeightPercent.Value, Settings.Aspect.Value, canvas);
            if (r.position == _lastAnchor && r.size == _lastSize)
                return;
            _lastAnchor = r.position;
            _lastSize = r.size;
            _view.SetLayout(r);
            _strip?.Place(r);
        }

        private void OnDestroy()
        {
            _editor?.Exit();
            _fan.Dispose();
            DetailTiles.Shutdown();
            MapBuilder.Shutdown();
            SceneRender.Shutdown();
            LavaPainter.Shutdown();
            LiveTerrain.Ready = false;
            LiveTerrain.Close();
            _notice.Destroy();
            Settings.ClearListeners();
            _view?.Destroy();
            Harmony?.UnpatchSelf();
        }
    }
}
