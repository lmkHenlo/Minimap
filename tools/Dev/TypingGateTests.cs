namespace Minimap.Dev
{
    /// <summary>The minimap's keys and zoom are ignored while the player types into the chat, the dev console or a text box.</summary>
    internal static partial class Tests
    {
        private static void TypingGateTests()
        {
            Check(!TypingGate.Decide(false, false, false, false, false), "nothing open: the keys work");
            Check(!TypingGate.Decide(false, false, false, true, false), "a menu with the cursor showing but no text box: the keys work");
            Check(TypingGate.Decide(true, false, false, false, false), "the chat or dev console is open: the keys are ignored");
            Check(TypingGate.Decide(false, true, false, false, false), "a focused text box in the game's UI: the keys are ignored");
            Check(TypingGate.Decide(false, false, true, true, false), "a focused IMGUI text field with the cursor showing: the keys are ignored");
            Check(!TypingGate.Decide(false, false, true, false, false), "IMGUI focus left over from a closed menu (cursor hidden): the keys work");
            Check(!TypingGate.Decide(false, false, true, true, true), "editing the layout shows the cursor: left-over IMGUI focus must not stop F7 ending it");
            Check(TypingGate.Decide(true, false, false, true, true) && TypingGate.Decide(false, true, false, true, true), "editing the layout: the chat and a focused text box still count");
            Check(TypingGate.Zoom(1.5f, false) == 1.5f && TypingGate.Zoom(-0.7f, false) == -0.7f, "not typing: zoom input passes through");
            Check(TypingGate.Zoom(1.5f, true) == 0f && TypingGate.Zoom(-0.7f, true) == 0f, "typing: zoom input is ignored");
        }
    }
}
