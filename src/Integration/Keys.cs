using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace HenlosMinimap
{
    /// <summary>Keys named in the settings (for example "F2" or "M"), read from the Input System's keyboard.</summary>
    internal static class Keys
    {
        private static readonly Dictionary<string, Key> Parsed = new Dictionary<string, Key>(StringComparer.OrdinalIgnoreCase);

        internal static bool Pressed(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;
            if (!Parsed.TryGetValue(name, out Key key))
            {
                if (!Enum.TryParse(name.Trim(), true, out key) || key == Key.None)
                {
                    Plugin.Log.LogWarning($"'{name}' is not a key name; use names like F2 or M.");
                    key = Key.None;
                }
                Parsed[name] = key;
            }
            Keyboard keyboard = Keyboard.current;
            return key != Key.None && keyboard != null && keyboard[key].wasPressedThisFrame;
        }
    }
}
