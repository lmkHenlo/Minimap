using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// Pauses the game's own player input while the layout is edited, the way the game's pause and customisation
    /// menus do: its Paused input mode turns off the gameplay controls, so the golfer stops, a click is never a
    /// swing, and the cursor is free. When that mode can't be used, Patches.InputGate skips the player input
    /// instead and holds the golfer still.
    /// </summary>
    internal static class EditInput
    {
        private static readonly EditInputHold Hold = new EditInputHold();
        private static bool _broken;
        private static bool _resolved;
        private static InputMode _paused;

        /// <summary>True while the game's menu input mode is on for the layout editor.</summary>
        internal static bool MenuModeOn { get; private set; }

        /// <summary>Call when editing starts, every frame while editing, and when it ends.</summary>
        internal static void Tick(bool editing)
        {
            if (!editing)
            {
                MenuModeOn = false;
                if (Hold.Release())
                    Try(Disable); // also after a failure: a mode this mod turned on must not stay on
                return;
            }
            if (_broken || !GameAccess.FeatureWorks(GameAccess.MenuInputFeature))
                return;
            Try(KeepOn);
        }

        private static void KeepOn()
        {
            if (Hold.NeedsEnable(ModeOn()))
                Enable();
            MenuModeOn = ModeOn();
        }

        private static void Try(Action step)
        {
            try
            {
                step();
            }
            catch (Exception e)
            {
                MenuModeOn = false;
                if (_broken)
                    return;
                _broken = true;
                Plugin.Log.LogWarning($"The game's menu input mode can't be used while editing the layout; skipping the player input instead ({e.GetType().Name}: {e.Message}).");
            }
        }

        // The enum's value is read by name so a renumbered InputMode still finds Paused.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static InputMode Paused()
        {
            if (!_resolved)
            {
                _paused = (InputMode)Enum.Parse(typeof(InputMode), "Paused");
                _resolved = true;
            }
            return _paused;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ModeOn() => InputManager.CurrentModeMask.HasMode(Paused());

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Enable() => InputManager.EnableMode(Paused());

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Disable() => InputManager.DisableMode(Paused());

        /// <summary>The fallback: holds the local golfer still while its input is skipped.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void StopLocalGolfer()
        {
            PlayerMovement movement = GameManager.LocalPlayerInfo != null ? GameManager.LocalPlayerInfo.Movement : null;
            if (movement == null)
                return;
            movement.moveVector2d = Vector2.zero;
            movement.rawMoveVector2d = Vector2.zero;
        }
    }
}
