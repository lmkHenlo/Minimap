namespace Minimap.Dev
{
    /// <summary>What the minimap says in the chat box, or on a line at the top of the screen where there is no chat.</summary>
    internal static partial class Tests
    {
        private static void NoticeTests()
        {
            Check(NoticeText.Style(MapView.Satellite, true) == "Map style: Satellite", "the style key names the style");
            Check(NoticeText.Style(MapView.Drawn, false) == "Map style: Drawn (not available here, so the map shows Plain)" && NoticeText.Style(MapView.Plain, false) == "Map style: Plain",
                  "and says so when that style can't be shown");
            string editing = NoticeText.Editing("F8");
            foreach (string part in new[] { "Drag", "yellow dot", "wheel", "right-click", "F8" })
                Check(editing.Contains(part), $"layout editing explains itself: {part} ({editing})");

            // Stepping through the styles says only the one it ends on.
            var last = new LastWord();
            Check(last.Take(0f) == null, "nothing said: nothing to post");
            last.Say("Satellite", 10f);
            Check(last.Take(10.2f) == null, "not yet: the key may be pressed again");
            last.Say("Plain", 10.3f);
            Check(last.Take(10.3f + LastWord.WaitSeconds - 0.01f) == null && last.Take(10.3f + LastWord.WaitSeconds) == "Plain", "only the last one, once the key has been left alone");
            Check(last.Take(20f) == null, "and only once");

            var line = new NoticeLine();
            Check(line.Text(null, null, 0f) == null, "nothing to say: no line");
            line.Flash("style", 10f);
            Check(line.Text(null, null, 10.1f) == "style" && line.Text(null, null, 10f + NoticeLine.FlashSeconds - 0.1f) == "style" && line.Text(null, null, 10f + NoticeLine.FlashSeconds + 0.1f) == null,
                  "a short message goes by itself");
            line.Flash("first", 20f);
            line.Flash("second", 21f);
            Check(line.Text(null, null, 20f + NoticeLine.FlashSeconds + 0.5f) == "second", "a newer one takes its place, for its whole time");
            Check(line.Text("editing", "saving", 21f) == "editing" && line.Text(null, "saving", 21f) == "second" && line.Text(null, "saving", 60f) == "saving",
                  "layout editing first, then the short message, then saving every hole");
        }
    }
}
