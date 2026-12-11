namespace HenlosMinimap.Dev
{
    /// <summary>A new HUD style reaches the strip's parts one per frame, so no single frame pays for all of them.</summary>
    internal static partial class Tests
    {
        private static void StagedApplyTests()
        {
            var s = new StagedApply(4);
            Check(s.Next(0) == 0 && s.Next(0) == 1 && s.Next(0) == 2 && s.Next(0) == 3, "one part a frame, in order");
            Check(s.Next(0) == -1 && s.Next(0) == -1, "nothing more until the style changes");
            Check(s.Next(1) == 0 && s.Next(1) == 1, "a new style starts again from the first part");
            Check(s.Next(2) == 0, "a style change part way through starts again");
        }
    }
}
