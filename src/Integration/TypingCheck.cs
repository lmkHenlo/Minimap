using System;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Minimap
{
    /// <summary>
    /// <see cref="TypingGate"/> fed from the game and Unity, worked out once a frame. Each part turns itself off (and
    /// logs once) if it throws, so the others keep working.
    /// </summary>
    internal static class TypingCheck
    {
        private static readonly Func<bool> GameModeRead = GameTextMode;
        private static readonly Func<bool> UiRead = UiFieldFocused;
        private static readonly Func<bool> ImguiRead = ImguiTextFocused;

        private static int _frame = -1;
        private static bool _typing;
        private static bool _gameModeBroken, _uiBroken, _imguiBroken;
        private static bool _resolved;
        private static InputMode _textChat, _devConsole;

        /// <summary>True while the player is typing in the chat, the dev console or a text box.</summary>
        internal static bool Typing
        {
            get
            {
                int frame = Time.frameCount;
                if (frame != _frame)
                {
                    _frame = frame;
                    _typing = TypingGate.Decide(
                        GameAccess.FeatureWorks(GameAccess.TypingFeature) && Guard(ref _gameModeBroken, GameModeRead, "the game's chat and console input modes"),
                        Guard(ref _uiBroken, UiRead, "focused text boxes"),
                        Guard(ref _imguiBroken, ImguiRead, "focused IMGUI text fields"),
                        Cursor.visible,
                        LayoutEditor.Active);
                }
                return _typing;
            }
        }

        private static bool Guard(ref bool broken, Func<bool> read, string what)
        {
            if (broken)
                return false;
            try
            {
                return read();
            }
            catch (Exception e)
            {
                broken = true;
                Plugin.Log.LogWarning($"The minimap's keys can't check for {what}, so they may act while you type there ({e.GetType().Name}: {e.Message}).");
                return false;
            }
        }

        // The enum's values are read by name so a renumbered InputMode still finds them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool GameTextMode()
        {
            if (!_resolved)
            {
                _textChat = (InputMode)Enum.Parse(typeof(InputMode), "TextChat");
                _devConsole = (InputMode)Enum.Parse(typeof(InputMode), "DevConsole");
                _resolved = true;
            }
            InputMode mask = InputManager.CurrentModeMask;
            return mask.HasMode(_textChat) || mask.HasMode(_devConsole);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool UiFieldFocused()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            if (selected == null)
                return false;
            TMP_InputField tmp = selected.GetComponent<TMP_InputField>();
            if (tmp != null && tmp.isFocused)
                return true;
            InputField field = selected.GetComponent<InputField>();
            return field != null && field.isFocused;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ImguiTextFocused()
        {
            int id = GUIUtility.keyboardControl;
            return id != 0 && GUIUtility.QueryStateObject(typeof(TextEditor), id) is TextEditor;
        }
    }
}
