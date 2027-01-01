namespace Minimap
{
    /// <summary>Keeps only the latest of several messages in quick succession, such as the styles a key is stepped through.</summary>
    internal sealed class LastWord
    {
        internal const float WaitSeconds = 0.5f;

        private string _text;
        private float _due;

        internal void Say(string text, float now)
        {
            _text = text;
            _due = now + WaitSeconds;
        }

        /// <summary>The message, once, when nothing newer has come for <see cref="WaitSeconds"/>; else null.</summary>
        internal string Take(float now)
        {
            if (_text == null || now < _due)
                return null;
            string text = _text;
            _text = null;
            return text;
        }
    }

    /// <summary>What the line at the top of the screen says now (<see cref="ScreenNotice"/> draws it).</summary>
    internal sealed class NoticeLine
    {
        internal const float FlashSeconds = 2f;

        private string _flash;
        private float _until;

        /// <summary>Shows a short message for <see cref="FlashSeconds"/>.</summary>
        internal void Flash(string text, float now)
        {
            _flash = text;
            _until = now + FlashSeconds;
        }

        /// <param name="editing">The help for layout editing while that is on, or null.</param>
        /// <param name="saving">How far saving every hole is, or null.</param>
        internal string Text(string editing, string saving, float now) => editing ?? (now < _until ? _flash : null) ?? saving;
    }

    /// <summary>The words of its messages.</summary>
    internal static class NoticeText
    {
        /// <summary>The map style just chosen with the key.</summary>
        /// <param name="overheadWorks">The styles drawn from above can be shown.</param>
        internal static string Style(MapView style, bool overheadWorks) =>
            $"Map style: {style}" + (style == MapView.Plain || overheadWorks ? "" : " (not available here, so the map shows Plain)");

        /// <param name="key">The key that ends it.</param>
        internal static string Editing(string key) =>
            "Drag the map to move it. Drag the yellow dot to resize it. Scroll over the map to zoom. " +
            $"Right-click the map to reset its position and size. Press {key} when you're done.";
    }
}
