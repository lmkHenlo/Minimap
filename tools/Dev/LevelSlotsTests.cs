using System.Collections.Generic;

namespace HenlosMinimap.Dev
{
    /// <summary>Detail tiles are kept for the last two levels, so switching between the minimap and the full map's close zoom doesn't throw them away.</summary>
    internal static partial class Tests
    {
        private static void LevelSlotsTests()
        {
            var released = new List<string>();
            var slots = new LevelSlots<string>(2, s => released.Add(s));
            string a = slots.Get(1f, () => "one", out bool made);
            Check(a == "one" && made, "a new level is made");
            slots.Get(2f, () => "two", out made);
            Check(made && released.Count == 0, "a second level is made; the first is kept");
            string again = slots.Get(1f, () => "one again", out made);
            Check(again == "one" && !made && released.Count == 0, "back to the first level: its tiles are still there");
            slots.Get(4f, () => "four", out made);
            Check(made && released.Count == 1 && released[0] == "two", "a third level frees the least recently used one");
            slots.Clear();
            Check(released.Count == 3 && released.Contains("one") && released.Contains("four"), "clearing (new hole) frees every level");
            slots.Get(1f, () => "fresh", out made);
            Check(made, "after clearing, a level is made afresh");
        }
    }
}
