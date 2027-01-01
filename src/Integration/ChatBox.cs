using System;
using System.Runtime.CompilerServices;

namespace Minimap
{
    /// <summary>
    /// Adds the minimap's own lines to the game's chat box, looking like a player's: "Minimap: Map style: Satellite". On this
    /// screen only: the game adds its own notes there the same way, and nothing is sent to anyone.
    /// </summary>
    internal static class ChatBox
    {
        private static bool _broken;

        /// <summary>False when there is no chat box right now, or it can't be used in this version of the game.</summary>
        internal static bool TryPost(string text)
        {
            if (_broken)
                return false;
            try { return Post(text); }
            catch (Exception e) when (!(e is MissingMemberException || e is TypeLoadException))
            {
                return false; // something isn't there yet, say while a level loads: only this message goes elsewhere
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Log?.LogWarning($"The minimap's messages show at the top of the screen: the game's chat could not be used ({e.GetType().Name}).");
                return false;
            }
        }

        /// <summary>Not inlined: a type missing after a game update shows only when this is called.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Post(string text)
        {
            if (!TextChatUi.HasInstance)
                return false;
            UiSettings ui = GameManager.UiSettings;
            string name = ui != null ? ui.ApplyColorTag("Minimap", TextHighlight.Regular) : "Minimap";
            TextChatUi.ShowMessage(name + ": " + GameManager.RichTextNoParse(text));
            return true;
        }
    }
}
