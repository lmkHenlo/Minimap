using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// How far the full map is zoomed in: 1 is the whole hole. The mouse wheel steps it, the right stick moves it
    /// smoothly; it goes back to 1 each time the full map opens.
    /// </summary>
    internal sealed class FullMapZoom
    {
        internal const float StepPerNotch = 1.25f;
        internal const float StickDoublingsPerSecond = 1.5f;
        internal const float StickDeadZone = 0.2f;
        /// <summary>The closest view, in metres from top to bottom.</summary>
        internal const float MinMetres = 40f;

        private bool _wasOpen;

        internal float Zoom { get; private set; } = 1f;

        /// <param name="notches">Wheel notches this frame, up positive (see <see cref="Notches"/>).</param>
        /// <param name="stickY">The right stick's up/down, -1 to 1.</param>
        /// <param name="fitMetres">The whole-hole view's height in metres.</param>
        internal void Update(bool open, float notches, float stickY, float dt, float fitMetres)
        {
            if (!open || !_wasOpen)
                Zoom = 1f;
            _wasOpen = open;
            if (!open)
                return;
            float z = Zoom;
            if (notches != 0f)
                z *= Mathf.Pow(StepPerNotch, notches);
            if (Mathf.Abs(stickY) > StickDeadZone)
                z *= Mathf.Pow(2f, stickY * StickDoublingsPerSecond * dt);
            Zoom = Mathf.Clamp(z, 1f, MaxZoom(fitMetres));
        }

        /// <summary>The wheel's reading as notches: 120 a notch on Windows; smaller readings count as one notch each way.</summary>
        internal static float Notches(float rawScrollY)
        {
            if (rawScrollY == 0f)
                return 0f;
            return Mathf.Abs(rawScrollY) >= 60f ? rawScrollY / 120f : Mathf.Sign(rawScrollY);
        }

        internal static float MaxZoom(float fitMetres) => Mathf.Max(1f, fitMetres / MinMetres);
    }
}
