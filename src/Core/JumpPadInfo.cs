using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// Which way a jump pad launches you on the ground. The game launches along the pad's forward, tilted up by the
    /// jump's pitch about the pad's right axis (JumpPadSpawner.GetJumpVelocity, 1.5.0-850), so on the map the
    /// direction is the pad's forward; at a pitch near 90 degrees it launches straight up.
    /// </summary>
    internal readonly struct JumpPadInfo
    {
        private const float VerticalPitchDeg = 80f;

        /// <summary>Unity yaw of the launch (0 = +Z, 90 = +X).</summary>
        internal readonly float YawDeg;
        internal readonly bool Vertical;

        private JumpPadInfo(float yawDeg, bool vertical)
        {
            YawDeg = yawDeg;
            Vertical = vertical;
        }

        internal static JumpPadInfo From(Vector3 forward, float pitchDeg)
        {
            var flat = new Vector2(forward.x, forward.z);
            if (flat.sqrMagnitude < 1e-4f || Mathf.Abs(pitchDeg) >= VerticalPitchDeg)
                return new JumpPadInfo(0f, true);
            return new JumpPadInfo(Mathf.Atan2(flat.x, flat.y) * Mathf.Rad2Deg, false);
        }
    }
}
