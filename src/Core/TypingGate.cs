namespace Minimap
{
    /// <summary>
    /// Whether the player is typing, so the minimap's keys, buttons and zoom should be ignored: the game's chat or dev
    /// console is open, a text box in the game's UI has focus, or an IMGUI text field (as in BepInEx-style config menus)
    /// has focus while the cursor shows. IMGUI focus can outlive a menu that has closed, so it counts only while the
    /// cursor is visible (in play the game hides it) and not while the layout is edited, which shows the cursor and
    /// must always be ended by its key.
    /// </summary>
    internal static class TypingGate
    {
        internal static bool Decide(bool gameTextMode, bool uiFieldFocused, bool imguiTextFocused, bool cursorVisible, bool editingLayout) =>
            gameTextMode || uiFieldFocused || (imguiTextFocused && cursorVisible && !editingLayout);

        /// <summary>A zoom input (mouse wheel or stick), or 0 while typing.</summary>
        internal static float Zoom(float input, bool typing) => typing ? 0f : input;
    }
}
