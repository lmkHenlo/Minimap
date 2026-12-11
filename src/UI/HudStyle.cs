using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HenlosMinimap
{
    /// <summary>
    /// The game's HUD look, borrowed from its wind readout (<c>WindInfoUi</c>): the font, text material and colour of
    /// its label, and the sprites, layout and live colours of its badge. Until found (or if it never is), the
    /// fallback values below are used and <see cref="FromGame"/> is false.
    /// </summary>
    internal sealed class HudStyle
    {
        internal static readonly Color FallbackBackground = new Color32(52, 168, 92, 255);
        internal static readonly Color FallbackArrow = new Color32(120, 226, 255, 255);
        internal static readonly Color FallbackOutline = new Color32(18, 52, 72, 255);

        internal bool FromGame { get; private set; }
        /// <summary>Goes up each time the borrowed parts change, so users re-apply them once.</summary>
        internal int Version { get; private set; }

        internal TMP_FontAsset Font { get; private set; }
        internal Material FontMaterial { get; private set; }
        internal Color TextColour { get; private set; } = new Color32(235, 235, 235, 255);

        internal Sprite BackgroundSprite { get; private set; }
        internal Sprite ArrowSprite { get; private set; }
        internal Sprite OutlineSprite { get; private set; }
        internal Image.Type BackgroundType { get; private set; }
        internal Image.Type ArrowType { get; private set; }
        internal Image.Type OutlineType { get; private set; }
        /// <summary>Each part's place, in the game background's local units.</summary>
        internal Rect BackgroundRect { get; private set; }
        internal Rect ArrowRect { get; private set; }
        internal Rect OutlineRect { get; private set; }

        internal Color BackgroundColour { get; private set; } = FallbackBackground;
        internal Color ArrowColour { get; private set; } = FallbackArrow;
        internal Color OutlineColour { get; private set; } = FallbackOutline;

        /// <summary>The game's wind readout, set as it starts (see <see cref="Patches.HudStylePatches"/>).</summary>
        internal static WindInfoUi Announced;
        /// <summary>Whether that hook is in; without it the scene is searched every 2 s while there is a hole.</summary>
        internal static bool Hooked;
        private static bool _logged;

        private WindInfoUi _ui;
        private Image _background, _arrow, _outline;
        private float _nextLook;

        internal void Tick(float now)
        {
            if (!GameAccess.FeatureWorks(GameAccess.HudStyleFeature))
                return;
            if (_ui == null)
            {
                if (Announced != null)
                    _ui = Announced; // handed over by the game's own Start: no scene search
                else
                {
                    if (Hooked || now < _nextLook)
                        return;
                    _nextLook = now + 2f;
                    _ui = Object.FindAnyObjectByType<WindInfoUi>(FindObjectsInactive.Include);
                }
                if (_ui == null || !Borrow())
                {
                    _ui = null;
                    return;
                }
            }
            if (_background == null || _arrow == null || _outline == null)
            {
                _ui = null; // the game's HUD was rebuilt: keep what was borrowed, look again later
                return;
            }
            // The game recolours its badge by wind strength and hole; follow it.
            BackgroundColour = _background.color;
            ArrowColour = _arrow.color;
            OutlineColour = _outline.color;
        }

        private bool Borrow()
        {
            if (!GameAccess.TryWindParts(_ui, out TextMeshProUGUI label, out _background, out _arrow, out _outline))
                return false;
            if (label.font == null || _background.sprite == null || _arrow.sprite == null || _outline.sprite == null)
                return false;
            Font = label.font;
            FontMaterial = label.fontSharedMaterial;
            TextColour = label.color;
            BackgroundSprite = _background.sprite;
            ArrowSprite = _arrow.sprite;
            OutlineSprite = _outline.sprite;
            BackgroundType = _background.type;
            ArrowType = _arrow.type;
            OutlineType = _outline.type;
            RectTransform bg = _background.rectTransform;
            BackgroundRect = bg.rect;
            ArrowRect = Measure(_arrow.rectTransform, bg);
            OutlineRect = Measure(_outline.rectTransform, bg);
            FromGame = true;
            Version++;
            if (!_logged)
                Plugin.Log.LogInfo("Info strip: using the game's HUD font and wind badge.");
            _logged = true; // once a session: it is borrowed again on every hole
            return true;
        }

        /// <summary>A part's rectangle in <paramref name="bg"/>'s local units (its turn is ignored).</summary>
        private static Rect Measure(RectTransform part, RectTransform bg)
        {
            Vector2 centre = bg.InverseTransformPoint(part.TransformPoint(part.rect.center));
            Vector3 ps = part.lossyScale, bs = bg.lossyScale;
            var size = new Vector2(part.rect.width * SafeRatio(ps.x, bs.x), part.rect.height * SafeRatio(ps.y, bs.y));
            return new Rect(centre - size * 0.5f, size);
        }

        private static float SafeRatio(float a, float b) => Mathf.Abs(b) < 1e-6f ? 1f : Mathf.Abs(a / b);
    }
}
