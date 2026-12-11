using UnityEngine;
using UnityEngine.UI;

namespace HenlosMinimap
{
    /// <summary>The line under the minimap: distance to the pin, the wind, and the carry of the shot being charged.</summary>
    internal sealed class InfoStrip
    {
        private const float Height = 22f;

        private readonly RectTransform _root;
        private readonly Text _pin;
        private readonly Text _wind;
        private readonly RectTransform _windArrow;
        private readonly Text _carry;

        private int _pinKey = int.MinValue, _windKey = int.MinValue, _carryKey = int.MinValue;

        internal InfoStrip(RectTransform frame)
        {
            _root = MinimapView.NewRect("InfoStrip", frame);
            _root.anchorMin = new Vector2(0f, 0f);
            _root.anchorMax = new Vector2(1f, 0f);
            _root.pivot = new Vector2(0.5f, 1f);
            _root.anchoredPosition = new Vector2(0f, -3f);
            _root.sizeDelta = new Vector2(0f, Height);

            _pin = Cell("Pin", 0f, 0.33f, TextAnchor.MiddleLeft);
            _wind = Cell("Wind", 0.33f, 0.64f, TextAnchor.MiddleLeft); // room for "29 km/h"
            _carry = Cell("Carry", 0.64f, 1f, TextAnchor.MiddleRight);

            _windArrow = MinimapView.NewRect("WindArrow", _wind.rectTransform);
            _windArrow.anchorMin = _windArrow.anchorMax = new Vector2(0f, 0.5f);
            _windArrow.sizeDelta = new Vector2(14f, 14f);
            _windArrow.anchoredPosition = new Vector2(7f, 0f);
            Image arrow = _windArrow.gameObject.AddComponent<Image>();
            arrow.sprite = Sprites.Arrow;
            arrow.raycastTarget = false;
        }

        private Text Cell(string name, float from, float to, TextAnchor align)
        {
            RectTransform r = MinimapView.NewRect(name, _root);
            r.anchorMin = new Vector2(from, 0f);
            r.anchorMax = new Vector2(to, 1f);
            r.offsetMin = new Vector2(4f, 0f);
            r.offsetMax = new Vector2(-4f, 0f);
            Text t = r.gameObject.AddComponent<Text>();
            t.font = Sprites.Font;
            t.fontSize = 15;
            t.fontStyle = FontStyle.Bold;
            t.alignment = align;
            t.color = new Color32(235, 235, 235, 255);
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            Outline o = r.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.8f);
            o.effectDistance = new Vector2(1f, -1f);
            return t;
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
            DistanceUnit unit = Settings.Units.Value;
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
                    _pin.text = "PIN " + Units.Format(metres, unit);
                }
            }

            bool showWind = Settings.ShowWind.Value;
            SetActive(_wind, showWind);
            if (showWind)
            {
                Vector3 dir = WindManager.CurrentWindDirection;
                int speed = WindManager.CurrentWindSpeed;
                bool calm = speed <= 0 || dir.sqrMagnitude < 1e-6f;
                _windArrow.gameObject.SetActive(!calm);
                if (!calm)
                {
                    float windYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    _windArrow.localEulerAngles = new Vector3(0f, 0f, ViewModel.HeadingRotation(windYaw, state.Frame.YawDeg));
                }
                int windKey = speed * 2 + u;
                if (windKey != _windKey)
                {
                    _windKey = windKey;
                    _wind.text = calm ? "CALM" : "      " + Units.FormatWind(speed, unit);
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
                    _carry.text = (ribbon.IsPutt ? "ROLL " : "CARRY ") + Units.Format(metres, unit);
                }
            }
        }

        /// <summary>The number <see cref="Units.Format"/> would show, as an integer, so text is only rebuilt when it changes.</summary>
        private static int Quantise(float metres, DistanceUnit unit)
        {
            float v = unit == DistanceUnit.Yards ? metres / Units.MetresPerYard : metres;
            return v < 9.95f ? Mathf.RoundToInt(v * 10f) : 100000 + Mathf.RoundToInt(v);
        }

        private static void SetActive(Text t, bool on)
        {
            if (t.gameObject.activeSelf != on)
                t.gameObject.SetActive(on);
        }
    }
}
