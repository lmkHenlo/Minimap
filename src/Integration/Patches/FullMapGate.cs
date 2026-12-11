using UnityEngine;

namespace HenlosMinimap.Patches
{
    /// <summary>
    /// While the full map is up, the mouse wheel and right stick zoom it, so the game's swing pitch (on the wheel)
    /// is paused, and on a gamepad so is camera look (on the right stick). The mouse still looks around.
    /// Both gates are set every frame and turn themselves off if that stops (FrameGate).
    /// </summary>
    internal static class FullMapGate
    {
        internal static FrameGate Open;
        internal static FrameGate BlockLook;

        internal static void CanChangePitchPostfix(ref bool __result)
        {
            if (Open.On(Time.frameCount))
                __result = false;
        }

        internal static void RotatePrefix(ref Vector2 __0)
        {
            if (BlockLook.On(Time.frameCount))
                __0 = Vector2.zero;
        }
    }
}
