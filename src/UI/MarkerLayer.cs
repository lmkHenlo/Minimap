using UnityEngine;
using UnityEngine.UI;

namespace HenlosMinimap
{
    /// <summary>A fixed pool of marker images, positioned from a <see cref="ViewState"/> each frame.</summary>
    internal sealed class MarkerLayer
    {
        private static readonly Color32 White = new Color32(255, 255, 255, 255);
        private static readonly Color32 TeeGrey = new Color32(190, 190, 196, 255);
        private static readonly Color32 Neutral = new Color32(205, 205, 210, 255);
        private static readonly Color32 TeamRed = new Color32(232, 72, 62, 255);
        private static readonly Color32 TeamBlue = new Color32(62, 142, 236, 255);
        private static readonly Color32 NoTeamGreen = new Color32(96, 204, 124, 255);
        // Item boxes by type, matched to the game: regular (the bluer side of its purple), mobility, jump.
        private static readonly Color32[] BoxColours =
        {
            new Color32(166, 130, 250, 255),
            new Color32(242, 146, 108, 255),
            new Color32(255, 198, 70, 255),
        };
        private static readonly Color32 CheckpointGrey = new Color32(196, 198, 204, 255);
        private static readonly Color32 CheckpointGreen = new Color32(96, 224, 124, 255);
        private static readonly Color32 JumpPadAmber = new Color32(255, 188, 28, 255); // the pad's plate in game

        private readonly Image[] _images = new Image[ViewState.Capacity];
        private readonly RectTransform[] _rects = new RectTransform[ViewState.Capacity];
        private readonly int[] _lastSprite = new int[ViewState.Capacity];

        internal MarkerLayer(RectTransform parent)
        {
            for (int i = 0; i < _images.Length; i++)
            {
                var go = new GameObject("Marker" + i, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(parent, false);
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                Image img = go.GetComponent<Image>();
                img.raycastTarget = false;
                img.enabled = false;
                _images[i] = img;
                _rects[i] = rt;
                _lastSprite[i] = -1;
            }
        }

        internal void Apply(ViewState state, float time)
        {
            int count = state.Visible ? state.MarkerCount : 0;
            for (int i = 0; i < _images.Length; i++)
            {
                Image img = _images[i];
                if (i >= count)
                {
                    if (img.enabled) img.enabled = false;
                    continue;
                }
                ref readonly MarkerState m = ref state.Markers[i];
                int spriteId = m.OnRim ? 0 : SpriteId(m.Kind);
                if (_lastSprite[i] != spriteId)
                {
                    img.sprite = SpriteFor(spriteId);
                    _lastSprite[i] = spriteId;
                }
                float size = m.OnRim ? 13f : SizeOf(m.Kind);
                float pulse = m.Moving ? 1f + 0.18f * Mathf.Sin(time * 9f) : 1f;
                RectTransform rt = _rects[i];
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = m.MapPos;
                rt.localEulerAngles = new Vector3(0f, 0f, m.RotationDeg);
                float s = (m.Scale <= 0f ? 1f : m.Scale) * pulse;
                rt.localScale = new Vector3(s, s, 1f);
                Color32 c = ColourOf(m);
                c.a = (byte)(255f * Mathf.Clamp01(m.Alpha <= 0f ? 1f : m.Alpha));
                img.color = c;
                if (!img.enabled) img.enabled = true;
            }
        }

        internal static int SpriteId(MarkerKind kind)
        {
            switch (kind)
            {
                case MarkerKind.LocalArrow:
                    return 0;
                case MarkerKind.Teammate:
                case MarkerKind.Opponent:
                    return 8;
                case MarkerKind.Tee:
                    return 9;
                case MarkerKind.Flag:
                    return 1;
                case MarkerKind.OwnBall:
                    return 3;
                case MarkerKind.ItemBox:
                    return 4;
                case MarkerKind.Checkpoint:
                case MarkerKind.CheckpointActive:
                    return 5;
                case MarkerKind.JumpPad:
                    return 6;
                case MarkerKind.JumpPadUp:
                    return 7;
                default:
                    return 2;
            }
        }

        private static Sprite SpriteFor(int id)
        {
            switch (id)
            {
                case 0: return Sprites.Arrow;
                case 1: return Sprites.Flag;
                case 3: return Sprites.Ring;
                case 4: return Sprites.ItemBox;
                case 5: return Sprites.Diamond;
                case 6: return Sprites.JumpPad;
                case 7: return Sprites.JumpPadUp;
                case 8: return Sprites.Player;
                case 9: return Sprites.Tee;
                default: return Sprites.Dot;
            }
        }

        private static float SizeOf(MarkerKind kind)
        {
            switch (kind)
            {
                case MarkerKind.LocalArrow: return 22f;
                case MarkerKind.Flag: return 20f;
                case MarkerKind.Teammate: return 16f;
                case MarkerKind.Opponent: return 14f;
                case MarkerKind.OwnBall: return 13f;
                case MarkerKind.Tee: return 15f;
                case MarkerKind.ItemBox: return 16f;
                case MarkerKind.Checkpoint: return 11f;
                case MarkerKind.CheckpointActive: return 14f;
                case MarkerKind.JumpPad:
                case MarkerKind.JumpPadUp:
                    return 17f;
                default: return 7f;
            }
        }

        internal static Color32 ColourOf(in MarkerState m)
        {
            switch (m.Kind)
            {
                case MarkerKind.Tee: return TeeGrey;
                case MarkerKind.Opponent: return Neutral;
                case MarkerKind.ItemBox: return BoxColours[Mathf.Min(m.Variant, (byte)(BoxColours.Length - 1))];
                case MarkerKind.Checkpoint: return CheckpointGrey;
                case MarkerKind.CheckpointActive: return CheckpointGreen;
                case MarkerKind.JumpPad:
                case MarkerKind.JumpPadUp:
                    return JumpPadAmber;
                case MarkerKind.Teammate:
                case MarkerKind.OtherBall:
                    return m.TeamColour == 1 ? TeamRed : m.TeamColour == 2 ? TeamBlue : m.Kind == MarkerKind.Teammate ? NoTeamGreen : Neutral;
                default: return White;
            }
        }
    }
}
