using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Minimap
{
    /// <summary>
    /// The minimap on screen: its own overlay canvas, a dark rounded frame, the hole map turned and scaled to
    /// the view, and the markers. Reads the game in <see cref="Tick"/> (called from LateUpdate).
    /// </summary>
    internal sealed class MinimapView
    {
        /// <summary>No frame panel: the map fills the whole minimap area.</summary>
        private const float Padding = 0f;
        private const float OffsetFraction = 0.2f;

        private readonly GameObject _root;
        private readonly Canvas _canvas;
        private readonly CanvasGroup _group;
        private readonly RectTransform _canvasRect;
        private readonly RectTransform _frame;
        private readonly RectTransform _content;
        /// <summary>Shows the one composed picture of the map and its detail tiles (see <see cref="MapCompositor"/>).</summary>
        private readonly RawImage _map;
        private MapCompositor _compositor;
        private bool _tilesShown;
        private readonly MarkerLayer _markers;
        private readonly RibbonGraphic _ribbon;
        private float _zoom;
        private readonly ViewState _state = new ViewState();

        private float _yaw;
        private bool _yawInitialised;
        /// <summary>How much is left of it while something goes before it (1: all, 0: gone), see <see cref="Covered"/>.</summary>
        private float _share = 1f;
        /// <summary>Something of the game's goes before it right now: the scoreboard, the loading screen, or the quick chat where the map is.</summary>
        internal bool Covered { get; private set; }

        internal bool Hidden { get; set; }
        internal ReachFan Fan { get; set; }
        internal RectTransform Frame => _frame;
        internal RectTransform Content => _content;
        internal ViewState State => _state;
        internal Canvas Canvas => _canvas;
        /// <summary>Metres top to bottom this frame (auto-zoom may raise it above the setting).</summary>
        internal float MetresAcross { get; set; }
        /// <summary>Set while the full map is open: a fixed frame over the whole hole (see <see cref="FullMap"/>).</summary>
        internal FullMapView? FullMap { get; set; }

        internal MinimapView()
        {
            Sprites.Create();
            _root = new GameObject("Minimap", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            Object.DontDestroyOnLoad(_root);
            try
            {
                _canvas = _root.GetComponent<Canvas>();
                _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _canvas.sortingOrder = 50;
                var scaler = _root.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
                _root.GetComponent<GraphicRaycaster>().enabled = false;
                _group = _root.GetComponent<CanvasGroup>();
                _group.interactable = false;
                _group.blocksRaycasts = false;
                _canvasRect = _root.GetComponent<RectTransform>();

                _frame = NewRect("Frame", _canvasRect);
                _frame.anchorMin = _frame.anchorMax = Vector2.zero;
                _frame.pivot = Vector2.zero;
                // No visible frame panel: the frame is only the area the map, edit outline and handle sit in
                // (edit mode hit-tests this rect, not an image).

                _content = NewRect("Content", _frame);
                _content.anchorMin = Vector2.zero;
                _content.anchorMax = Vector2.one;
                _content.offsetMin = new Vector2(Padding, Padding);
                _content.offsetMax = new Vector2(-Padding, -Padding);
                _content.gameObject.AddComponent<RectMask2D>();

                // The map: one picture filling the content area, redrawn each frame for the current view.
                RectTransform mapRect = NewRect("Map", _content);
                mapRect.anchorMin = Vector2.zero;
                mapRect.anchorMax = Vector2.one;
                mapRect.offsetMin = mapRect.offsetMax = Vector2.zero;
                _map = mapRect.gameObject.AddComponent<RawImage>();
                _map.raycastTarget = false;
                _map.enabled = false;

                RectTransform ribbonRect = NewRect("ShotLine", _content);
                ribbonRect.anchorMin = ribbonRect.anchorMax = new Vector2(0.5f, 0.5f);
                ribbonRect.sizeDelta = Vector2.zero;
                _ribbon = ribbonRect.gameObject.AddComponent<RibbonGraphic>();
                _ribbon.raycastTarget = false;

                RectTransform markerRoot = NewRect("Markers", _content);
                markerRoot.anchorMin = markerRoot.anchorMax = new Vector2(0.5f, 0.5f);
                markerRoot.sizeDelta = Vector2.zero;
                _markers = new MarkerLayer(markerRoot);
            }
            catch
            {
                // Don't leave a half-built canvas behind (the plugin turns the minimap off on this failure).
                Object.Destroy(_root);
                throw;
            }
        }

        internal static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        /// <summary>
        /// Sets up the map picture's drawing (including its one-off GPU check) now, at start-up, rather than on the
        /// first frame the minimap shows, which is when you first spawn.
        /// </summary>
        internal void PrepareMapPicture()
        {
            if (_compositor == null)
                _compositor = new MapCompositor();
            _ = LavaPainter.Works; // tried out now for the same reason
        }

        internal void Destroy()
        {
            _compositor?.Destroy();
            _compositor = null;
            if (_root != null)
                Object.Destroy(_root);
        }

        /// <summary>Places the frame at <paramref name="rect"/>, in canvas units from the bottom-left.</summary>
        internal void SetLayout(Rect rect)
        {
            _frame.anchoredPosition = rect.position;
            _frame.sizeDelta = rect.size;
        }

        internal Vector2 CanvasSize => _canvasRect.rect.size;

        internal void Tick(float dt, System.Action<ViewState> addOthers)
        {
            Sprites.Tick();
            if (FullMap.HasValue)
                MetresAcross = FullMap.Value.MetresAcross;
            else
                UpdateZoom(dt);
            ViewInputs inputs = ReadGame(dt);
            ViewModel.Build(inputs, _state, addOthers);
            // Holding the full map key shows it even when the minimap is hidden with the toggle key.
            Covered = GameAccess.ScreenCovered() || QuickChatMenu.IsUnder(_frame, _canvas.scaleFactor);
            _share = ViewModel.EaseCover(_share, Covered, dt);
            bool show = ViewModel.Shows(Settings.Enabled.Value, Hidden && !FullMap.HasValue, _state.Visible, GameAccess.GamePaused(), _share);
            _group.alpha = show ? Settings.Opacity.Value * GameAccess.HudAlpha() * _share : 0f;
            if (!show)
            {
                DetailTiles.Request(default, 0f, 0f, false);
                return;
            }
            UpdateMap();
            _ribbon.SetAimLine(_aimShow, _aimBall, _aimYaw);
            _ribbon.Refresh(EstimateReader.Model, Fan?.Model, Fan != null && Fan.Visible, _state.Frame, Time.unscaledTime, Settings.ShowFlagTick.Value,
                            Settings.ShowShotLine.Value, HostCheck.Hosting);
            _markers.Apply(_state, Time.unscaledTime);
        }

        /// <summary>Zooms out while lined up so the whole shot line fits, then back to the set zoom.</summary>
        private void UpdateZoom(float dt)
        {
            float baseMetres = Settings.ZoomMetres.Value;
            float target = baseMetres;
            RibbonModel ribbon = EstimateReader.Model;
            if (Settings.AutoZoomWhileAiming.Value && Settings.ShowShotLine.Value && ribbon.State(Time.unscaledTime) == RibbonState.Live)
                target = MapFrame.FitMetres(baseMetres, ribbon.MaxDistance, OffsetFraction);
            _zoom = _zoom <= 0f ? target : ViewModel.EaseZoom(_zoom, target, dt);
            MetresAcross = _zoom;
        }

        private bool _aimShow;
        private Vector2 _aimBall;
        private float _aimYaw;

        /// <summary>Kept apart so a game without this member turns off only the aim line.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static bool IsAimingSwing(PlayerGolfer golfer) => golfer.IsAimingSwingNetworked();

        private ViewInputs ReadGame(float dt)
        {
            _aimShow = false;
            var inputs = new ViewInputs
            {
                RotateWithCamera = Settings.RotateWithCamera.Value,
                SizePx = _content.rect.size,
                MetresAcross = MetresAcross > 0f ? MetresAcross : Settings.ZoomMetres.Value,
                OffsetFraction = OffsetFraction,
                EdgePointers = Settings.EdgePointers.Value,
                ShowOwnBall = Settings.ShowOwnBall.Value,
            };
            if (FullMap.HasValue)
            {
                inputs.FixedView = true;
                inputs.FixedCentre = FullMap.Value.CentreWorld;
                inputs.FixedYawDeg = FullMap.Value.YawDeg;
                inputs.MetresAcross = FullMap.Value.MetresAcross;
                inputs.OffsetFraction = 0f;
            }

            PlayerInfo local = GameManager.LocalPlayerInfo;
            if (local == null)
                return inputs;
            inputs.HasLocal = true;
            PlayerSpectator spectator = GameManager.LocalPlayerAsSpectator;
            inputs.IsSpectating = spectator != null && spectator.IsSpectating;
            Camera cam = Camera.main;
            inputs.LocalPos = inputs.IsSpectating && cam != null ? cam.transform.position : local.transform.position;
            PlayerInfo watched = Spectated();
            if (watched != null)
            {
                inputs.HasSpectated = true;
                inputs.SpectatedPos = watched.transform.position;
                inputs.SpectatedYawDeg = watched.transform.eulerAngles.y;
                GolfBall theirs = watched.AsGolfer != null ? watched.AsGolfer.OwnBall : null;
                if (theirs != null)
                {
                    inputs.SpectatedBall = theirs.transform.position;
                    inputs.SpectatedBallMoving = !theirs.IsStationary;
                    // Their aim, direction only: the shot line's setting turns it on and off.
                    if (Settings.ShowShotLine.Value && GameAccess.FeatureWorks(GameAccess.AimLineFeature) && IsAimingSwing(watched.AsGolfer))
                    {
                        _aimShow = true;
                        _aimBall = new Vector2(theirs.transform.position.x, theirs.transform.position.z);
                        _aimYaw = inputs.SpectatedYawDeg;
                    }
                }
            }

            float targetYaw = GameAccess.TryGetCameraYaw(out float yaw) ? yaw : cam != null ? cam.transform.eulerAngles.y : 0f;
            if (!_yawInitialised)
            {
                _yaw = targetYaw;
                _yawInitialised = true;
            }
            _yaw = ViewModel.SmoothYaw(_yaw, targetYaw, dt);
            inputs.CameraYawDeg = _yaw;

            if (HoleContext.Hole != null)
            {
                inputs.HasCup = true;
                inputs.Cup = HoleContext.Cup;
                inputs.Tee = HoleContext.Tee;
            }

            PlayerGolfer golfer = GameManager.LocalPlayerAsGolfer;
            GolfBall ball = golfer != null ? golfer.OwnBall : null;
            if (ball != null)
            {
                inputs.OwnBall = ball.transform.position;
                inputs.BallMoving = !ball.IsStationary;
            }
            return inputs;
        }

        /// <summary>The player you are spectating, or null (not spectating, or watching the hole rather than a player).</summary>
        internal static PlayerInfo Spectated()
        {
            PlayerSpectator spectator = GameManager.LocalPlayerAsSpectator;
            if (spectator == null || !spectator.IsSpectating)
                return null;
            PlayerInfo target = spectator.TargetPlayer;
            return target != null && target != GameManager.LocalPlayerInfo ? target : null;
        }

        private void UpdateMap()
        {
            Texture tex = MapBuilder.Current;
            if (tex == null)
            {
                _map.enabled = false;
                _tilesShown = false;
                DetailTiles.Request(default, 0f, 0f, false);
                return;
            }
            MapFrame f = _state.Frame;
            Rect world = MapBuilder.CurrentWorldRect;
            float scale = _canvas.scaleFactor;
            Vector2 size = _content.rect.size;

            // Sharp tiles where the whole-hole map would be visibly stretched (big minimap, close zoom).
            float viewPx = size.y * scale;
            // The tiles' detail suits the closest zoom: the minimap's setting, or the full map's closest zoom. At the
            // whole-hole view the hole map alone is sharp enough, so tiles only come in as the full map zooms in.
            float closest = FullMap.HasValue ? FullMapZoom.MinMetres : Settings.ZoomMetres.Value;
            float level = TileGrid.Level(closest, viewPx);
            _tilesShown = TileGrid.ShouldShow(world.width / tex.width, level, f.MetresAcross, viewPx, _tilesShown);
            DetailTiles.Request(f.MapToWorld(Vector2.zero), 0.5f * f.SizePx.magnitude / f.PixelsPerMetre, level, _tilesShown,
                                FullMap.HasValue);

            if (_compositor == null)
                _compositor = new MapCompositor();
            _compositor.Render(f, size, scale, tex, world, MapBuilder.Lava, HoleContext.LiveWaterHeight, _tilesShown ? DetailTiles.Shown : null, Time.unscaledTime);
            _map.texture = _compositor.Texture;
            _map.uvRect = _compositor.UvRect;
            _map.enabled = true;
        }
    }
}
