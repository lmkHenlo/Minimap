using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Minimap
{
    /// <summary>
    /// The line under the minimap: distance to the pin, the wind, and the carry of the shot being charged. Drawn in the
    /// game's own HUD font and with a copy of its wind badge when they can be borrowed (<see cref="HudStyle"/>).
    /// </summary>
    internal sealed class InfoStrip
    {
        private const float Height = 22f;
        private const float BadgeSize = 18f;

        private readonly RectTransform _root;
        private readonly StripLabel _pin;
        private readonly StripLabel _wind;
        private readonly StripLabel _carry;
        private readonly WindBadge _badge;
        private readonly HudStyle _style = new HudStyle();
        private readonly StagedApply _styleParts = new StagedApply(4);

        private int _pinKey = int.MinValue, _windKey = int.MinValue, _carryKey = int.MinValue;

        internal InfoStrip(RectTransform frame)
        {
            _root = MinimapView.NewRect("InfoStrip", frame);
            _root.anchorMin = new Vector2(0f, 0f);
            _root.anchorMax = new Vector2(1f, 0f);
            _root.pivot = new Vector2(0.5f, 1f);
            _root.anchoredPosition = new Vector2(0f, -3f);
            _root.sizeDelta = new Vector2(0f, Height);

            _pin = new StripLabel("Pin", _root, 0f, 0.33f, 4f, false);
            _wind = new StripLabel("Wind", _root, 0.33f, 0.64f, 4f + BadgeSize + 5f, false); // room for the badge and "29 km/h"
            _carry = new StripLabel("Carry", _root, 0.64f, 1f, 4f, true);
            _badge = new WindBadge(_wind.Rect, BadgeSize);
            _badge.Apply(_style);
        }

        /// <summary>The wind cell's text: CALM, or the speed in the chosen units.</summary>
        internal static string WindText(int speed, bool mph) => speed <= 0 ? "CALM" : Units.FormatWind(speed, mph);

        /// <summary>Hides the whole strip (while the full map is up).</summary>
        internal void SetShown(bool shown)
        {
            if (_root.gameObject.activeSelf != shown)
                _root.gameObject.SetActive(shown);
        }

        /// <summary>The strip hangs under the frame, or sits on top of it when the frame is at the bottom of the screen.</summary>
        internal void Place(Rect frame)
        {
            bool above = frame.yMin < Height + 4f;
            _root.anchorMin = new Vector2(0f, above ? 1f : 0f);
            _root.anchorMax = new Vector2(1f, above ? 1f : 0f);
            _root.pivot = new Vector2(0.5f, above ? 0f : 1f);
            _root.anchoredPosition = new Vector2(0f, above ? 3f : -3f);
        }

        internal void Tick(ViewState state, bool hasCup, Vector3 cup, RibbonModel ribbon, float now)
        {
            if (hasCup)
                _style.Tick(now); // no hole: no game HUD to borrow the font and wind badge from, so don't look for it
            // One part a frame: switching a text to the game's font rebuilds it, which adds up if done all at once.
            switch (_styleParts.Next(_style.Version))
            {
                case 0: _pin.Apply(_style); break;
                case 1: _wind.Apply(_style); break;
                case 2: _carry.Apply(_style); break;
                case 3: _badge.Apply(_style); break;
            }

            (DistanceUnit unit, bool mph) = GameUnits.Current();
            int u = unit == DistanceUnit.Yards ? 1 : 0;

            bool showPin = Settings.ShowDistanceToPin.Value && hasCup;
            SetActive(_pin, showPin);
            if (showPin)
            {
                float metres = ViewModel.PinMetres(state, cup);
                int key = Quantise(metres, unit) * 2 + u;
                if (key != _pinKey)
                {
                    _pinKey = key;
                    _pin.SetText("PIN " + Units.Format(metres, unit));
                }
            }

            bool showWind = Settings.ShowWind.Value;
            SetActive(_wind, showWind);
            if (showWind)
            {
                Vector3 dir = WindManager.CurrentWindDirection;
                int speed = WindManager.CurrentWindSpeed;
                bool calm = speed <= 0 || dir.sqrMagnitude < 1e-6f;
                float turn = calm ? 0f : ViewModel.HeadingRotation(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, state.Frame.YawDeg);
                _badge.Tick(_style, !calm, turn);
                int windKey = (calm ? 0 : speed) * 2 + (mph ? 1 : 0);
                if (windKey != _windKey)
                {
                    _windKey = windKey;
                    _wind.SetText(WindText(calm ? 0 : speed, mph));
                }
            }

            bool showCarry = Settings.ShowCarry.Value && ribbon.State(now) == RibbonState.Live;
            SetActive(_carry, showCarry);
            if (showCarry)
            {
                float metres = ribbon.Sample(ribbon.ChargeVisible(now) ? ribbon.ChargeIndex : RibbonModel.SampleCount - 1).Distance;
                int key = (Quantise(metres, unit) * 2 + u) * 2 + (ribbon.IsPutt ? 1 : 0);
                if (key != _carryKey)
                {
                    _carryKey = key;
                    _carry.SetText((ribbon.IsPutt ? "ROLL " : "CARRY ") + Units.Format(metres, unit));
                }
            }
        }

        /// <summary>The number <see cref="Units.Format"/> would show, as an integer, so text is only rebuilt when it changes.</summary>
        private static int Quantise(float metres, DistanceUnit unit)
        {
            float v = unit == DistanceUnit.Yards ? metres / Units.MetresPerYard : metres;
            return v < 9.95f ? Mathf.RoundToInt(v * 10f) : 100000 + Mathf.RoundToInt(v);
        }

        private static void SetActive(StripLabel label, bool on)
        {
            if (label.Rect.gameObject.activeSelf != on)
                label.Rect.gameObject.SetActive(on);
        }

        /// <summary>
        /// One cell of text: Unity's font with a heavy outline and a shadow, replaced by the game's HUD font (with
        /// its own material) once that is borrowed.
        /// </summary>
        private sealed class StripLabel
        {
            internal readonly RectTransform Rect;
            private readonly Text _legacy;
            private readonly bool _right;
            private readonly float _left;
            private TextMeshProUGUI _tmp;
            private string _text = "";

            internal StripLabel(string name, RectTransform parent, float from, float to, float left, bool right)
            {
                _right = right;
                _left = left;
                Rect = MinimapView.NewRect(name, parent);
                Rect.anchorMin = new Vector2(from, 0f);
                Rect.anchorMax = new Vector2(to, 1f);
                Rect.offsetMin = Rect.offsetMax = Vector2.zero;

                RectTransform r = Inset(MinimapView.NewRect("Text", Rect));
                _legacy = r.gameObject.AddComponent<Text>();
                _legacy.font = Sprites.Font;
                _legacy.fontSize = 15;
                _legacy.fontStyle = FontStyle.Bold;
                _legacy.alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
                _legacy.color = new Color32(240, 240, 240, 255);
                _legacy.raycastTarget = false;
                _legacy.horizontalOverflow = HorizontalWrapMode.Overflow;
                // Readable over bright ground: a full outline plus a soft drop shadow.
                Shadow shadow = r.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
                shadow.effectDistance = new Vector2(2f, -2f);
                Outline outline = r.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);
            }

            private RectTransform Inset(RectTransform r)
            {
                r.anchorMin = Vector2.zero;
                r.anchorMax = Vector2.one;
                r.offsetMin = new Vector2(_left, 0f);
                r.offsetMax = new Vector2(-4f, 0f);
                return r;
            }

            internal void SetText(string text)
            {
                _text = text;
                if (_tmp != null) _tmp.text = text;
                else _legacy.text = text;
            }

            internal void Apply(HudStyle style)
            {
                if (style.Font == null)
                    return;
                if (_tmp == null)
                {
                    RectTransform r = Inset(MinimapView.NewRect("GameText", Rect));
                    _tmp = r.gameObject.AddComponent<TextMeshProUGUI>();
                    _tmp.raycastTarget = false;
                    _tmp.textWrappingMode = TextWrappingModes.NoWrap;
                    _tmp.overflowMode = TextOverflowModes.Overflow;
                    _tmp.alignment = _right ? TextAlignmentOptions.MidlineRight : TextAlignmentOptions.MidlineLeft;
                    _tmp.fontSize = 17f;
                }
                _tmp.font = style.Font;
                if (style.FontMaterial != null)
                    _tmp.fontSharedMaterial = style.FontMaterial;
                _tmp.color = style.TextColour;
                _tmp.text = _text;
                _legacy.gameObject.SetActive(false);
            }
        }

        /// <summary>
        /// A small copy of the game's wind badge: its round background stays still, the arrow and its outline turn
        /// together (the sprite points up at no turn, as the game's does). Drawn in code until the game's is borrowed.
        /// </summary>
        private sealed class WindBadge
        {
            private readonly float _size;
            private readonly Image _background, _outline, _arrow;

            internal WindBadge(RectTransform cell, float size)
            {
                _size = size;
                RectTransform root = MinimapView.NewRect("WindBadge", cell);
                root.anchorMin = root.anchorMax = new Vector2(0f, 0.5f);
                root.pivot = new Vector2(0.5f, 0.5f);
                root.sizeDelta = new Vector2(size, size);
                root.anchoredPosition = new Vector2(4f + size * 0.5f, 0f);
                _background = Part("Background", root);
                _outline = Part("ArrowOutline", root);
                _arrow = Part("Arrow", root);
            }

            private static Image Part(string name, RectTransform root)
            {
                RectTransform r = MinimapView.NewRect(name, root);
                r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
                Image img = r.gameObject.AddComponent<Image>();
                img.raycastTarget = false;
                return img;
            }

            internal void Apply(HudStyle style)
            {
                if (style.FromGame)
                {
                    Place(_background, style.BackgroundSprite, style.BackgroundType, style.BackgroundRect, style.BackgroundRect);
                    Place(_outline, style.OutlineSprite, style.OutlineType, style.OutlineRect, style.BackgroundRect);
                    Place(_arrow, style.ArrowSprite, style.ArrowType, style.ArrowRect, style.BackgroundRect);
                    return;
                }
                Own(_background, Sprites.WindDisc, 1f);
                Own(_outline, Sprites.WindArrowOutline, 0.78f);
                Own(_arrow, Sprites.WindArrow, 0.78f);
            }

            private void Place(Image img, Sprite sprite, Image.Type type, Rect part, Rect background)
            {
                img.sprite = sprite;
                img.type = type;
                BadgeLayout.Fit(part, background, _size, out Vector2 size, out Vector2 offset);
                img.rectTransform.sizeDelta = size;
                img.rectTransform.anchoredPosition = offset;
            }

            private void Own(Image img, Sprite sprite, float scale)
            {
                img.sprite = sprite;
                img.type = Image.Type.Simple;
                img.rectTransform.sizeDelta = new Vector2(_size * scale, _size * scale);
                img.rectTransform.anchoredPosition = Vector2.zero;
            }

            internal void Tick(HudStyle style, bool showArrow, float turnDeg)
            {
                _background.color = style.BackgroundColour;
                _outline.color = style.OutlineColour;
                _arrow.color = style.ArrowColour;
                if (_arrow.gameObject.activeSelf != showArrow)
                {
                    _arrow.gameObject.SetActive(showArrow);
                    _outline.gameObject.SetActive(showArrow);
                }
                var rot = new Vector3(0f, 0f, turnDeg);
                _arrow.rectTransform.localEulerAngles = rot;
                _outline.rectTransform.localEulerAngles = rot;
            }
        }
    }
}
