using UnityEngine;

namespace HenlosMinimap.Patches
{
    /// <summary>
    /// While the full map is up, the mouse wheel and right stick zoom it, so the game's swing pitch (on the wheel)
    /// is paused, and on a gamepad so is camera look (on the right stick). The mouse still looks around.
    /// </summary>
    internal static class FullMapGate
    {
        internal static bool Open;
        internal static bool BlockLook;

        internal static void CanChangePitchPostfix(ref bool __result)
        {
            if (Open)
                __result = false;
        }

        internal static void RotatePrefix(ref Vector2 __0)
        {
            if (BlockLook)
                __0 = Vector2.zero;
        }
    }
}
