namespace Minimap
{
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
            $"Layout: drag the map to move it, or its yellow dot to resize it. Mouse wheel: zoom, right-click: reset. {key}: done";
    }
}
