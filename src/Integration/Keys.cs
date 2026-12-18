using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Minimap
{
    /// <summary>
    /// Keys named in the settings (for example "F7", "M" or "Digit1"), read from the Input System's keyboard, and gamepad
    /// buttons (for example "LeftStickPress" or "Select"), read from the current gamepad. None of them count while the
    /// player is typing in the chat, the dev console or a text box (<see cref="TypingCheck"/>).
    /// </summary>
    internal static class Keys
    {
        private static readonly Dictionary<string, Key> Parsed = new Dictionary<string, Key>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, GamepadButton?> ParsedButtons = new Dictionary<string, GamepadButton?>(StringComparer.OrdinalIgnoreCase);

        internal static bool Pressed(string name) => !TypingCheck.Typing && TryKey(name, out Key key) && Keyboard.current[key].wasPressedThisFrame;

        internal static bool Held(string name) => !TypingCheck.Typing && TryKey(name, out Key key) && Keyboard.current[key].isPressed;

        internal static bool ButtonPressed(string name) => !TypingCheck.Typing && TryButton(name, out Gamepad pad, out GamepadButton b) && pad[b].wasPressedThisFrame;

        internal static bool ButtonHeld(string name) => !TypingCheck.Typing && TryButton(name, out Gamepad pad, out GamepadButton b) && pad[b].isPressed;

        /// <summary>
        /// Reads a gamepad button name: the Input System's names (South, Select, DpadUp, LeftShoulder...) or
        /// LeftStickPress / RightStickPress for pressing a stick in. Empty or unknown names give no button.
        /// </summary>
        internal static bool ParseButton(string name, out GamepadButton button)
        {
            button = default;
            if (string.IsNullOrWhiteSpace(name))
                return false;
            string s = name.Trim();
            if (s.EndsWith("StickPress", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - "Press".Length);
            return Enum.TryParse(s, true, out button) && Enum.IsDefined(typeof(GamepadButton), button) && !char.IsDigit(s[0]);
        }

        /// <summary>
        /// Reads a key name as the Input System names keys (F7, M, Digit1, LeftShift...), any case. Numbers are not
        /// names: <c>Enum.TryParse</c> would read "1" as the enum value 1, which is Space.
        /// </summary>
        internal static bool ParseKey(string name, out Key key)
        {
            key = Key.None;
            if (string.IsNullOrWhiteSpace(name))
                return false;
            string s = name.Trim();
            if (char.IsDigit(s[0]) || s[0] == '-' || s[0] == '+')
                return false;
            if (!Enum.TryParse(s, true, out key) || key == Key.None || !Enum.IsDefined(typeof(Key), key))
            {
                key = Key.None;
                return false;
            }
            return true;
        }

        private static bool TryKey(string name, out Key key)
        {
            key = Key.None;
            if (string.IsNullOrEmpty(name))
                return false;
            if (!Parsed.TryGetValue(name, out key))
            {
                if (!ParseKey(name, out key))
                    Plugin.Log.LogWarning($"'{name}' is not a key name; use names like F7, M or Digit1.");
                Parsed[name] = key;
            }
            return key != Key.None && Keyboard.current != null;
        }

        private static bool TryButton(string name, out Gamepad pad, out GamepadButton button)
        {
            pad = Gamepad.current;
            button = default;
            if (pad == null || string.IsNullOrEmpty(name))
                return false;
            if (!ParsedButtons.TryGetValue(name, out GamepadButton? parsed))
            {
                parsed = ParseButton(name, out GamepadButton b) ? b : (GamepadButton?)null;
                if (parsed == null)
                    Plugin.Log.LogWarning($"'{name}' is not a gamepad button name; use names like LeftStickPress, Select or DpadUp.");
                ParsedButtons[name] = parsed;
            }
            if (parsed == null)
                return false;
            button = parsed.Value;
            return true;
        }
    }
}
