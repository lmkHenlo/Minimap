using UnityEngine;
using UnityEngine.UI;

namespace Minimap
{
    /// <summary>
    /// The line at the top of the screen: help while the layout is edited, the map style just chosen, and how far saving every
    /// hole is (<see cref="HoleCaching.Notice"/>). On a canvas of its own, over the loading screens too, and made only when
    /// there is something to say.
    /// </summary>
    internal sealed class ScreenNotice
    {
        private readonly NoticeLine _line = new NoticeLine();
        private string _editing, _editingKey;
        private GameObject _root;
        private Text _text;
        private string _shown;

        internal void Tick()
        {
            string notice = _line.Text(LayoutEditor.Active ? Editing() : null, HoleCaching.Notice, Time.unscaledTime);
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

        /// <summary>Says this for a moment.</summary>
        internal void Flash(string text) => _line.Flash(text, Time.unscaledTime);

        /// <summary>Put together once, not every frame.</summary>
        private string Editing()
        {
            string key = Settings.EditLayoutKey.Value;
            if (_editingKey != key)
            {
                _editingKey = key;
                _editing = NoticeText.Editing(key);
            }
            return _editing;
        }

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
