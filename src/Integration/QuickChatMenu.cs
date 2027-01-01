using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// The game's quick chat menu, which opens at the left of the screen, where the minimap starts out: the map makes room
    /// for it, but only if it is in its way.
    /// </summary>
    internal static class QuickChatMenu
    {
        /// <summary>Room around the map in canvas units: the line under it is part of it.</summary>
        private const float Room = 30f;

        private static readonly Vector3[] Corners = new Vector3[4];
        private static bool _broken;
        private static FieldInfo _menuField;
        private static RectTransform _menu;

        /// <summary>Whether it is open and lies under <paramref name="frame"/>; false when it can't be read.</summary>
        internal static bool IsUnder(RectTransform frame, float scale)
        {
            if (_broken || !GameAccess.FeatureWorks(GameAccess.QuickChatFeature))
                return false;
            try
            {
                return IsOpen() && LayoutMath.Touch(OnScreen(frame), OnScreen(Menu()), Room * scale);
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Log?.LogWarning($"The map no longer makes room for the quick chat: it could not be read ({e.GetType().Name}).");
                return false;
            }
        }

        /// <summary>Not inlined, like <see cref="Menu"/>: a type missing after a game update shows only when this is called.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsOpen() => QuickChat.IsVisible;

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static RectTransform Menu()
        {
            if (_menu != null)
                return _menu; // one a level
            _menuField ??= AccessTools.Field(typeof(QuickChat), "quickChat");
            return _menu = (RectTransform)((Component)_menuField.GetValue(SingletonBehaviour<QuickChat>.Instance)).transform;
        }

        /// <summary>In pixels: both canvases lie flat on the screen.</summary>
        private static Rect OnScreen(RectTransform part)
        {
            part.GetWorldCorners(Corners);
            return Rect.MinMaxRect(Corners[0].x, Corners[0].y, Corners[2].x, Corners[2].y);
        }
    }
}
