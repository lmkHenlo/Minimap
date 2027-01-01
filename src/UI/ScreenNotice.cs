using UnityEngine;
using UnityEngine.UI;

namespace Minimap
{
    /// <summary>
    /// What the minimap tells the player. The map style just chosen and the help for editing the layout go to the chat box
    /// (<see cref="ChatBox"/>). How far saving every hole is (<see cref="HoleCaching.Notice"/>) has a line at the top of the
    /// screen, and so do the others where there is no chat. That line is on a canvas of its own, over the loading screens
    /// too, and made only when there is something to say.
    /// </summary>
    internal sealed class ScreenNotice
    {
        /// <summary>A chat line is gone after about this long; until then the help isn't posted again.</summary>
        private const float ChatSeconds = 6f;

        private readonly NoticeLine _line = new NoticeLine();
        private readonly LastWord _style = new LastWord();
        private bool _wasEditing, _helpOnTop;
        private float _helpAgainAt;
        private GameObject _root;
        private Text _text;
        private string _shown, _help;

        internal void Tick()
        {
            float now = Time.unscaledTime;
            string style = _style.Take(now);
            if (style != null && !ChatBox.TryPost(style))
                _line.Flash(style, now);

            bool editing = LayoutEditor.Active;
            if (editing && !_wasEditing && now >= _helpAgainAt)
            {
                _help = NoticeText.Editing(Settings.EditLayoutKey.Value);
                _helpOnTop = !ChatBox.TryPost(_help);
                _helpAgainAt = _helpOnTop ? 0f : now + ChatSeconds;
            }
            _wasEditing = editing;

            string notice = _line.Text(editing && _helpOnTop ? _help : null, HoleCaching.Notice, now);
            if (notice == _shown)
                return;
            _shown = notice;
            if (notice != null && _root == null)
                Create();
            if (_root == null)
                return;
            _root.SetActive(notice != null);
            _text.text = notice ?? "";
        }

        /// <summary>Names the map style just chosen, once the key has been left alone for a moment.</summary>
        internal void StyleChosen(string text) => _style.Say(text, Time.unscaledTime);

        private void Create()
        {
            Sprites.Create();
            _root = new GameObject("Minimap notice", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            Object.DontDestroyOnLoad(_root);
            var canvas = _root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = _root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            RectTransform back = MinimapView.NewRect("Back", _root.transform);
            back.anchorMin = back.anchorMax = back.pivot = new Vector2(0.5f, 1f);
            back.anchoredPosition = new Vector2(0f, -24f);
            var image = back.gameObject.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.75f);
            image.raycastTarget = false;
            var fit = back.gameObject.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var pad = back.gameObject.AddComponent<HorizontalLayoutGroup>();
            pad.padding = new RectOffset(18, 18, 10, 10);

            _text = MinimapView.NewRect("Text", back).gameObject.AddComponent<Text>();
            _text.font = Sprites.Font;
            _text.fontSize = 22;
            _text.fontStyle = FontStyle.Bold;
            _text.alignment = TextAnchor.MiddleCenter;
            _text.color = new Color32(240, 240, 240, 255);
            _text.raycastTarget = false;
            _text.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        internal void Destroy()
        {
            if (_root != null)
                Object.Destroy(_root);
            _root = null;
            _shown = null;
        }
    }
}
