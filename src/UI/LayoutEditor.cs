using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Minimap
{
    /// <summary>
    /// Layout editing (F7 by default): frees the cursor, pauses the game's player input, and lets the mouse
    /// move the minimap, resize it from its top-right handle, zoom with the wheel, and reset it from a
    /// right-click menu. Reads the mouse directly, so it needs no UI event system.
    /// </summary>
    internal sealed class LayoutEditor
    {
        private const float HandleSize = 18f;
        private static readonly Color32 Highlight = new Color32(255, 196, 46, 255);

        internal static bool Active { get; private set; }
        private static FrameGate _live;

        /// <summary>Editing and still updated every frame; what the input patches read (see FrameGate).</summary>
        internal static bool Live => _live.On(Time.frameCount);

        private readonly MinimapView _view;
        /// <summary>The highlight drawn round the frame's rim while editing (not a tint of the whole frame, which
        /// would show through the map when the minimap is translucent).</summary>
        private readonly RectTransform _outline;
        private readonly RectTransform _handle;
        private readonly RectTransform _menu;

        private enum Mode { None, Move, Resize }
        private Mode _mode;
        private Vector2 _pressAt;
        private Vector2 _startAnchor;
        private float _startHeight;

        internal LayoutEditor(MinimapView view)
        {
            _view = view;
            _outline = MinimapView.NewRect("EditOutline", view.Frame);
            _outline.anchorMin = Vector2.zero;
            _outline.anchorMax = Vector2.one;
            _outline.offsetMin = _outline.offsetMax = Vector2.zero;
            Image o = _outline.gameObject.AddComponent<Image>();
            o.sprite = Sprites.RoundedOutline;
            o.type = Image.Type.Sliced;
            o.color = Highlight;
            o.raycastTarget = false;
            _outline.gameObject.SetActive(false);

            _handle = MinimapView.NewRect("ResizeHandle", view.Frame);
            _handle.anchorMin = _handle.anchorMax = new Vector2(1f, 1f);
            _handle.pivot = new Vector2(0.5f, 0.5f);
            _handle.sizeDelta = new Vector2(HandleSize, HandleSize);
            Image h = _handle.gameObject.AddComponent<Image>();
            h.sprite = Sprites.Dot;
            h.color = Highlight;
            h.raycastTarget = false;
            _handle.gameObject.SetActive(false);

            _menu = MinimapView.NewRect("ResetMenu", view.Frame);
            _menu.anchorMin = _menu.anchorMax = Vector2.zero;
            _menu.pivot = new Vector2(0f, 1f);
            _menu.sizeDelta = new Vector2(132f, 26f);
            Image bg = _menu.gameObject.AddComponent<Image>();
            bg.sprite = Sprites.Rounded;
            bg.type = Image.Type.Sliced;
            bg.color = new Color32(30, 32, 36, 240);
            bg.raycastTarget = false;
            RectTransform label = MinimapView.NewRect("Label", _menu);
            label.anchorMin = Vector2.zero;
            label.anchorMax = Vector2.one;
            label.offsetMin = label.offsetMax = Vector2.zero;
            Text t = label.gameObject.AddComponent<Text>();
            t.font = Sprites.Font;
            t.text = "Reset position";
            t.fontSize = 14;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = Color.white;
            t.raycastTarget = false;
            _menu.gameObject.SetActive(false);
        }

        internal void Toggle()
        {
            if (Active) Exit();
            else Enter();
        }

        internal void Enter()
        {
            if (Active)
                return;
            Active = true;
            Settings.HoldSaves(true); // saved once, in Exit
            _live.Set(true, Time.frameCount);
            EditInput.Tick(true);
            if (GameAccess.FeatureWorks(GameAccess.LayoutFeature))
                CursorManager.SetCursorForceUnlocked(true);
            _outline.gameObject.SetActive(true);
            _handle.gameObject.SetActive(true);
            _mode = Mode.None;
        }

        internal void Exit()
        {
            if (!Active)
                return;
            Active = false;
            Settings.HoldSaves(false); // first, so it is undone whatever fails below
            _live.Set(false, Time.frameCount);
            EditInput.Tick(false);
            if (GameAccess.FeatureWorks(GameAccess.LayoutFeature))
                CursorManager.SetCursorForceUnlocked(false);
            _outline.gameObject.SetActive(false);
            _handle.gameObject.SetActive(false);
            _menu.gameObject.SetActive(false);
            _mode = Mode.None;
            Settings.File?.Save();
        }

        internal static void ResetLayout()
        {
            Vector2 a = LayoutMath.Reset();
            Settings.AnchorX.Value = a.x;
            Settings.AnchorY.Value = a.y;
            Settings.HeightPercent.Value = LayoutMath.DefaultHeightPercent;
        }

        internal void Tick()
        {
            if (!Active)
                return;
            _live.Set(true, Time.frameCount);
            EditInput.Tick(true); // a game menu closing during editing turns the mode off; turn it back on
            Mouse mouse = Mouse.current;
            if (mouse == null)
                return;
            float scale = _view.Canvas.scaleFactor > 0f ? _view.Canvas.scaleFactor : 1f;
            Vector2 p = mouse.position.ReadValue() / scale;
            Vector2 screen = _view.CanvasSize;
            Rect frame = new Rect(_view.Frame.anchoredPosition, _view.Frame.sizeDelta);
            Rect handle = new Rect(frame.xMax - HandleSize, frame.yMax - HandleSize, HandleSize * 2f, HandleSize * 2f);

            if (_menu.gameObject.activeSelf && mouse.leftButton.wasPressedThisFrame)
            {
                Rect menu = new Rect(frame.position + _menu.anchoredPosition - new Vector2(0f, _menu.sizeDelta.y), _menu.sizeDelta);
                _menu.gameObject.SetActive(false);
                if (menu.Contains(p))
                {
                    ResetLayout();
                    return;
                }
            }

            if (mouse.rightButton.wasPressedThisFrame && frame.Contains(p))
            {
                _menu.anchoredPosition = p - frame.position;
                _menu.gameObject.SetActive(true);
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                _pressAt = p;
                _startAnchor = new Vector2(Settings.AnchorX.Value, Settings.AnchorY.Value);
                _startHeight = Settings.HeightPercent.Value;
                _mode = handle.Contains(p) ? Mode.Resize : frame.Contains(p) ? Mode.Move : Mode.None;
            }

            if (_mode != Mode.None && mouse.leftButton.isPressed)
            {
                Vector2 delta = p - _pressAt;
                if (_mode == Mode.Move)
                {
                    Vector2 a = LayoutMath.Drag(_startAnchor, delta, Settings.HeightPercent.Value, Settings.Aspect.Value, screen);
                    Settings.AnchorX.Value = a.x;
                    Settings.AnchorY.Value = a.y;
                }
                else
                {
                    // Dragging the corner up or right grows the map; the larger of the two moves wins.
                    float grow = Mathf.Abs(delta.y) >= Mathf.Abs(delta.x / Settings.Aspect.Value) ? delta.y : delta.x / Settings.Aspect.Value;
                    Settings.HeightPercent.Value = LayoutMath.Resize(_startHeight, grow, screen);
                }
            }

            if (_mode != Mode.None && mouse.leftButton.wasReleasedThisFrame)
            {
                Vector2 anchor = new Vector2(Settings.AnchorX.Value, Settings.AnchorY.Value);
                Rect now = LayoutMath.ToScreen(anchor, Settings.HeightPercent.Value, Settings.Aspect.Value, screen);
                Vector2 snapped = LayoutMath.Snap(anchor, now, screen);
                Settings.AnchorX.Value = snapped.x;
                Settings.AnchorY.Value = snapped.y;
                _mode = Mode.None;
            }

            float wheel = TypingGate.Zoom(mouse.scroll.ReadValue().y, TypingCheck.Typing);
            if (wheel != 0f && frame.Contains(p))
                Settings.ZoomMetres.Value = Settings.ZoomMetres.Value * (wheel > 0f ? 1f / 1.25f : 1.25f);
        }
    }
}
