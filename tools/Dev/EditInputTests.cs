namespace HenlosMinimap.Dev
{
    /// <summary>The game's menu input mode while the layout is edited: kept on, and turned off only by whoever turned it on.</summary>
    internal static partial class Tests
    {
        private static void EditInputTests()
        {
            var hold = new EditInputHold();
            Check(hold.NeedsEnable(false), "editing with the menu mode off: turn it on");
            Check(!hold.NeedsEnable(true), "it stays on: nothing more to do");
            Check(hold.Release(), "leaving after turning it on: turn it off");
            Check(!hold.Release(), "a second leave does nothing");

            var menuOpen = new EditInputHold();
            Check(!menuOpen.NeedsEnable(true), "a game menu already has the mode on: leave it");
            Check(!menuOpen.Release(), "leaving does not turn off the game menu's mode");

            var menuClosed = new EditInputHold();
            Check(!menuClosed.NeedsEnable(true), "a game menu has the mode on when editing starts");
            Check(menuClosed.NeedsEnable(false), "the menu closes during editing and turns the mode off: turn it back on");
            Check(menuClosed.Release(), "then leaving turns it off, since this mod turned it on");
        }
    }
}
