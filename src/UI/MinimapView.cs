using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace HenlosMinimap
{
    /// <summary>
    /// The minimap on screen: its own overlay canvas, a dark rounded frame, the hole map turned and scaled to
    /// the view, and the markers. Reads the game in <see cref="Tick"/> (called from LateUpdate).
    /// </summary>
    internal sealed class MinimapView
    {
        private const float Padding = 4f;
        private const float OffsetFraction = 0.2f;

        private readonly GameObject _root;
        private readonly Canvas _canvas;
        private readonly CanvasGroup _group;
        private readonly RectTransform _canvasRect;
        private readonly RectTransform _frame;
        private readonly RectTransform _content;
        private readonly RectTransform _mapPivot;
        /// <summary>Sharp detail tiles drawn over the whole-hole map (see <see cref="DetailTiles"/>).</summary>
        private readonly List<RawImage> _tileImages = new List<RawImage>();
        private const float TileFadeSeconds = 0.25f;
        private readonly RawImage _map;
        private readonly RectTransform _mapRect;
        private readonly RectTransform _north;
        private readonly MarkerLayer _markers;
        private readonly RibbonGraphic _ribbon;
        private float _zoom;
        private readonly ViewState _state = new ViewState();

        private float _yaw;
        private bool _yawInitialised;
        private Texture2D _shownTexture;

        internal bool Hidden { get; set; }
        internal ReachFan Fan { get; set; }
        internal RectTransform Frame => _frame;
        internal RectTransform Content => _content;
        internal ViewState State => _state;
        internal Canvas Canvas => _canvas;
        /// <summary>Metres top to bottom this frame (auto-zoom may raise it above the setting).</summary>
        internal float MetresAcross { get; set; }

        internal MinimapView()
        {
            Sprites.Create();
            _root = new GameObject("HenlosMinimap", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            Object.DontDestroyOnLoad(_root);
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
            Image frameImage = _frame.gameObject.AddComponent<Image>();
            frameImage.sprite = Sprites.Rounded;
            frameImage.type = Image.Type.Sliced;
            frameImage.color = new Color32(14, 16, 18, 215);
            frameImage.raycastTarget = true;

            _content = NewRect("Content", _frame);
            _content.anchorMin = Vector2.zero;
            _content.anchorMax = Vector2.one;
            _content.offsetMin = new Vector2(Padding, Padding);
            _content.offsetMax = new Vector2(-Padding, -Padding);
            _content.gameObject.AddComponent<RectMask2D>();

            // Out-of-bounds ground behind the map, so the content area is never see-through where the map
            // texture doesn't reach (the frame's edit-mode highlight used to show in those corners).
            RectTransform ground = NewRect("Ground", _content);
            ground.anchorMin = Vector2.zero;
            ground.anchorMax = Vector2.one;
            ground.offsetMin = ground.offsetMax = Vector2.zero;
            Image groundImage = ground.gameObject.AddComponent<Image>();
            groundImage.color = Palette.OutOfBounds;
            groundImage.raycastTarget = false;

            _mapPivot = NewRect("MapPivot", _content);
            _mapPivot.anchorMin = _mapPivot.anchorMax = new Vector2(0.5f, 0.5f);
            _mapPivot.sizeDelta = Vector2.zero;
            _mapRect = NewRect("Map", _mapPivot);
            _mapRect.anchorMin = _mapRect.anchorMax = new Vector2(0.5f, 0.5f);
            _mapRect.pivot = Vector2.zero;
            _map = _mapRect.gameObject.AddComponent<RawImage>();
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

            _north = NewRect("North", _content);
            _north.anchorMin = _north.anchorMax = new Vector2(0.5f, 0.5f);
            _north.sizeDelta = new Vector2(16f, 16f);
            Image northDot = _north.gameObject.AddComponent<Image>();
            northDot.sprite = Sprites.Dot;
            northDot.color = new Color32(20, 20, 24, 255);
            northDot.raycastTarget = false;
            RectTransform northText = NewRect("N", _north);
            northText.anchorMin = Vector2.zero;
            northText.anchorMax = Vector2.one;
            northText.offsetMin = northText.offsetMax = Vector2.zero;
            Text n = northText.gameObject.AddComponent<Text>();
            n.font = Sprites.Font;
            n.text = "N";
            n.fontSize = 11;
            n.fontStyle = FontStyle.Bold;
            n.alignment = TextAnchor.MiddleCenter;
            n.color = Color.white;
            n.raycastTarget = false;
        }

        internal static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        internal void Destroy()
        {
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
            UpdateZoom(dt);
            ViewInputs inputs = ReadGame(dt);
            ViewModel.Build(inputs, _state, addOthers);
            bool show = Settings.Enabled.Value && !Hidden && _state.Visible;
            _group.alpha = show ? Settings.Opacity.Value * GameAccess.HudAlpha() : 0f;
            if (!show)
            {
                DetailTiles.Request(default, 0f, 0f, false);
                return;
            }
            UpdateMap();
            UpdateNorth();
            _ribbon.Refresh(EstimateReader.Model, Fan?.Model, Fan != null && Fan.Visible, _state.Frame, Time.unscaledTime, Settings.ShowFlagTick.Value);
            _markers.Apply(_state, Time.unscaledTime);
        }

        /// <summary>Zooms out while lined up so the whole shot line fits, then back to the set zoom.</summary>
        private void UpdateZoom(float dt)
        {
            float baseMetres = Settings.ZoomMeters.Value;
            float target = baseMetres;
            RibbonModel ribbon = EstimateReader.Model;
            if (Settings.AutoZoomWhileAiming.Value && Settings.ShowRibbon.Value && ribbon.State(Time.unscaledTime) == RibbonState.Live)
                target = MapFrame.FitMetres(baseMetres, ribbon.MaxDistance, OffsetFraction);
            _zoom = _zoom <= 0f ? target : ViewModel.EaseZoom(_zoom, target, dt);
            MetresAcross = _zoom;
        }

        private ViewInputs ReadGame(float dt)
        {
            var inputs = new ViewInputs
            {
                RotateWithCamera = Settings.RotateWithCamera.Value,
                SizePx = _content.rect.size,
                MetresAcross = MetresAcross > 0f ? MetresAcross : Settings.ZoomMeters.Value,
                OffsetFraction = OffsetFraction,
                EdgePointers = Settings.EdgePointers.Value,
                ShowOwnBall = Settings.ShowOwnBall.Value,
            };

            PlayerInfo local = GameManager.LocalPlayerInfo;
            if (local == null)
                return inputs;
            inputs.HasLocal = true;
            PlayerSpectator spectator = GameManager.LocalPlayerAsSpectator;
            inputs.IsSpectating = spectator != null && spectator.IsSpectating;
            Camera cam = Camera.main;
            inputs.LocalPos = inputs.IsSpectating && cam != null ? cam.transform.position : local.transform.position;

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

        private void UpdateMap()
        {
            Texture2D tex = MapBuilder.Current;
            if (tex != _shownTexture)
            {
                _map.texture = tex;
                _map.enabled = tex != null;
                _shownTexture = tex;
            }
            if (tex == null)
            {
                DetailTiles.Request(default, 0f, 0f, false);
                DrawTiles(false, default, 0f);
                return;
            }
            MapFrame f = _state.Frame;
            float ppm = f.PixelsPerMetre;
            Rect world = MapBuilder.CurrentWorldRect;
            _mapPivot.anchoredPosition = f.WorldToMap(f.CentreWorld);
            _mapPivot.localEulerAngles = new Vector3(0f, 0f, f.YawDeg);
            _mapRect.anchoredPosition = new Vector2((world.xMin - f.CentreWorld.x) * ppm, (world.yMin - f.CentreWorld.y) * ppm);
            _mapRect.sizeDelta = new Vector2(world.width * ppm, world.height * ppm);

            // Sharp tiles where the whole-hole map would be visibly stretched (big minimap, close zoom).
            float viewPx = _content.rect.height * _canvas.scaleFactor;
            float level = TileGrid.Level(Settings.ZoomMeters.Value, viewPx);
            bool showTiles = TileGrid.ShouldShow(world.width / tex.width, level, f.MetresAcross, viewPx);
            DetailTiles.Request(f.MapToWorld(Vector2.zero), 0.5f * f.SizePx.magnitude / ppm, level, showTiles);
            DrawTiles(showTiles, f.CentreWorld, ppm);
        }

        private void DrawTiles(bool show, Vector2 centreWorld, float ppm)
        {
            int count = show ? DetailTiles.Shown.Count : 0;
            float now = Time.unscaledTime;
            for (int i = 0; i < count; i++)
            {
                DetailTiles.Tile tile = DetailTiles.Shown[i];
                if (tile.Texture == null)
                {
                    count = i;
                    break;
                }
                RawImage image = TileImage(i);
                image.texture = tile.Texture;
                image.color = new Color(1f, 1f, 1f, Mathf.Clamp01((now - tile.Since) / TileFadeSeconds));
                image.rectTransform.anchoredPosition = (tile.World.min - centreWorld) * ppm;
                image.rectTransform.sizeDelta = tile.World.size * ppm;
                image.enabled = true;
            }
            for (int i = count; i < _tileImages.Count; i++)
                if (_tileImages[i].enabled)
                {
                    _tileImages[i].enabled = false;
                    _tileImages[i].texture = null;
                }
        }

        private RawImage TileImage(int index)
        {
            while (_tileImages.Count <= index)
            {
                RectTransform rect = NewRect("Tile", _mapPivot);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = Vector2.zero;
                RawImage image = rect.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                image.enabled = false;
                _tileImages.Add(image);
            }
            return _tileImages[index];
        }

        private void UpdateNorth()
        {
            bool show = _state.Frame.YawDeg != 0f || Settings.RotateWithCamera.Value;
            if (_north.gameObject.activeSelf != show)
                _north.gameObject.SetActive(show);
            if (!show)
                return;
            MapFrame f = _state.Frame;
            Vector2 farNorth = f.WorldToMap(f.CentreWorld + new Vector2(0f, 100000f)) - f.WorldToMap(f.CentreWorld);
            EdgeClamp.Clamp(farNorth * 1000f, _content.rect.size * 0.5f, 10f, out Vector2 rim, out _);
            _north.anchoredPosition = rim;
        }
    }
}
