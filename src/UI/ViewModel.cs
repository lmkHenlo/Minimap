using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>Marker kinds, from top of the visual hierarchy to bottom.</summary>
    internal enum MarkerKind : byte
    {
        LocalArrow,
        Flag,
        Tee,
        OwnBall,
        Teammate,
        Opponent,
        OtherBall
    }

    internal struct MarkerState
    {
        internal MarkerKind Kind;
        /// <summary>Pixels from the map rect's centre, +y up.</summary>
        internal Vector2 MapPos;
        /// <summary>UI rotation in degrees (counter-clockwise), 0 = pointing up.</summary>
        internal float RotationDeg;
        /// <summary>Pinned to the rim because the thing is off the map.</summary>
        internal bool OnRim;
        internal float Scale;
        internal float Alpha;
        /// <summary>0 = none, 1 = red, 2 = blue (the game's Team values).</summary>
        internal byte TeamColour;
        internal bool Moving;
    }

    /// <summary>What the game looks like right now, as far as the minimap cares.</summary>
    internal struct ViewInputs
    {
        internal bool HasLocal;
        internal bool IsSpectating;
        internal Vector3 LocalPos;
        /// <summary>Camera yaw, already smoothed (Unity yaw: 0 = +Z, 90 = +X).</summary>
        internal float CameraYawDeg;
        internal bool RotateWithCamera;
        internal bool HasCup;
        internal Vector3 Cup;
        internal Vector3? Tee;
        internal Vector3? OwnBall;
        internal bool BallMoving;
        internal Vector2 SizePx;
        internal float MetresAcross;
        /// <summary>How far below the centre the player sits, as a fraction of the map height.</summary>
        internal float OffsetFraction;
        internal bool EdgePointers;
        internal bool ShowOwnBall;
    }

    /// <summary>The minimap's contents for one frame. Reused every frame; never reallocated.</summary>
    internal sealed class ViewState
    {
        internal const int Capacity = 72;

        internal bool Visible;
        internal MapFrame Frame;
        internal readonly MarkerState[] Markers = new MarkerState[Capacity];
        internal int MarkerCount;

        internal void Clear()
        {
            Visible = false;
            MarkerCount = 0;
        }

        internal bool Add(in MarkerState m)
        {
            if (MarkerCount >= Capacity)
                return false;
            Markers[MarkerCount++] = m;
            return true;
        }
    }

    /// <summary>Turns <see cref="ViewInputs"/> into a <see cref="ViewState"/>. Pure, so it is tested without the game.</summary>
    internal static class ViewModel
    {
        private const float RimInset = 10f;
        private const float YawSmoothingSeconds = 0.08f;

        /// <summary>
        /// Fills <paramref name="state"/>. Markers are added bottom first (tee, then the others, then own ball,
        /// flag, and the local arrow last so it is drawn on top). <paramref name="addOthers"/> lets the caller add
        /// other players' markers at their place in that order.
        /// </summary>
        internal static void Build(in ViewInputs inputs, ViewState state, System.Action<ViewState> addOthers = null)
        {
            state.Clear();
            if (!inputs.HasLocal)
                return;
            state.Visible = true;
            state.Frame = new MapFrame
            {
                CentreWorld = new Vector2(inputs.LocalPos.x, inputs.LocalPos.z),
                YawDeg = inputs.RotateWithCamera ? inputs.CameraYawDeg : 0f,
                MetresAcross = inputs.MetresAcross,
                SizePx = inputs.SizePx,
                CentreOffsetY = inputs.OffsetFraction * inputs.SizePx.y,
            };
            Vector2 half = inputs.SizePx * 0.5f;

            if (inputs.Tee.HasValue)
                AddPoint(state, MarkerKind.Tee, inputs.Tee.Value, half, false);

            addOthers?.Invoke(state);

            if (inputs.ShowOwnBall && inputs.OwnBall.HasValue)
            {
                int before = state.MarkerCount;
                AddPoint(state, MarkerKind.OwnBall, inputs.OwnBall.Value, half, inputs.EdgePointers);
                if (state.MarkerCount > before)
                    state.Markers[before].Moving = inputs.BallMoving;
            }

            if (inputs.HasCup)
                AddPoint(state, MarkerKind.Flag, inputs.Cup, half, inputs.EdgePointers);

            if (!inputs.IsSpectating)
            {
                state.Add(new MarkerState
                {
                    Kind = MarkerKind.LocalArrow,
                    MapPos = state.Frame.WorldToMap(state.Frame.CentreWorld),
                    RotationDeg = HeadingRotation(inputs.CameraYawDeg, state.Frame.YawDeg),
                    Scale = 1f,
                    Alpha = 1f,
                });
            }
        }

        /// <summary>A world point as a marker; off the map it goes to the rim when <paramref name="pinToRim"/>, else it is left out.</summary>
        internal static void AddPoint(ViewState state, MarkerKind kind, Vector3 world, Vector2 half, bool pinToRim,
                                      float rotationDeg = 0f, float scale = 1f, float alpha = 1f, byte team = 0)
        {
            Vector2 p = state.Frame.WorldToMap(new Vector2(world.x, world.z));
            bool off = EdgeClamp.Clamp(p, half, RimInset, out Vector2 rim, out float angle);
            if (off && !pinToRim)
                return;
            state.Add(new MarkerState
            {
                Kind = kind,
                MapPos = off ? rim : p,
                RotationDeg = off ? angle - 90f : rotationDeg,
                OnRim = off,
                Scale = scale,
                Alpha = alpha,
                TeamColour = team,
            });
        }

        /// <summary>UI rotation for something facing <paramref name="yawDeg"/> on a map turned to <paramref name="mapYawDeg"/>.</summary>
        internal static float HeadingRotation(float yawDeg, float mapYawDeg) => -Mathf.DeltaAngle(mapYawDeg, yawDeg);

        /// <summary>Moves <paramref name="current"/> towards <paramref name="target"/> the short way round (80 ms time constant).</summary>
        internal static float SmoothYaw(float current, float target, float dt)
        {
            float k = 1f - Mathf.Exp(-Mathf.Max(0f, dt) / YawSmoothingSeconds);
            return Mathf.Repeat(current + Mathf.DeltaAngle(current, target) * k, 360f);
        }
    }
}
