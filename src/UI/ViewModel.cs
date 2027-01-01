using UnityEngine;

namespace Minimap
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
        OtherBall,
        CheckpointActive,
        Checkpoint,
        ItemBox,
        JumpPad,
        JumpPadUp
    }

    internal enum PlaceKind : byte
    {
        ItemBox,
        Checkpoint,
        JumpPad
    }

    /// <summary>A fixed place on the hole: an item box spawner or a checkpoint.</summary>
    internal struct PlaceSnapshot
    {
        internal PlaceKind Kind;
        internal Vector3 Pos;
        /// <summary>Item boxes: 0 = regular, 1 = mobility, 2 = jump (the game's ItemSpawnerVisualType).</summary>
        internal byte Variant;
        /// <summary>Item boxes: a box is there to take.</summary>
        internal bool Ready;
        /// <summary>Item boxes: how far a taken box has refilled (0 to 1).</summary>
        internal float Fill;
        /// <summary>Checkpoints: the one you (or the player you watch) would respawn at.</summary>
        internal bool Active;
        /// <summary>Jump pads: the launch direction (Unity yaw), unless <see cref="Vertical"/>.</summary>
        internal float YawDeg;
        /// <summary>Jump pads: launches straight up.</summary>
        internal bool Vertical;
    }

    internal struct PlaceOptions
    {
        internal bool ShowItemBoxes;
        internal bool ShowCheckpoints;
        internal bool ShowJumpPads;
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
        /// <summary>Item boxes: their type (see <see cref="PlaceSnapshot.Variant"/>).</summary>
        internal byte Variant;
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
        /// <summary>Spectating a player: the map follows them, they are the centre arrow, and their ball is shown.</summary>
        internal bool HasSpectated;
        internal Vector3 SpectatedPos;
        /// <summary>The way they face (Unity yaw).</summary>
        internal float SpectatedYawDeg;
        internal Vector3? SpectatedBall;
        internal bool SpectatedBallMoving;
        /// <summary>The full map: a fixed frame (centre and turn) instead of following you and the camera.</summary>
        internal bool FixedView;
        internal Vector2 FixedCentre;
        internal float FixedYawDeg;
    }

    /// <summary>The minimap's contents for one frame. Reused every frame; never reallocated.</summary>
    internal sealed class ViewState
    {
        internal const int Capacity = 128;
        /// <summary>Boxes and checkpoints never take more than this, so players, balls, the flag and you always fit.</summary>
        internal const int PlaceBudget = Capacity - 40;

        internal bool Visible;
        internal MapFrame Frame;
        /// <summary>Who the map follows (you, or the player you watch), on the ground plane. Usually the frame's centre.</summary>
        internal Vector2 FollowedWorld;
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

    /// <summary>Settings for drawing other players.</summary>
    internal struct OthersOptions
    {
        internal Team LocalTeam;
        internal bool ShowOthers;
        internal bool TeammatesOnly;
        internal bool ShowOtherBalls;
        internal bool EdgePointers;
        /// <summary>The player you spectate (their <see cref="PlayerSnapshot.Id"/>), 0 for none: drawn as the centre arrow instead.</summary>
        internal int SpectatedId;
    }

    /// <summary>Turns <see cref="ViewInputs"/> into a <see cref="ViewState"/>. Pure, so it is tested without the game.</summary>
    internal static class ViewModel
    {
        private const float RimInset = 10f;
        private const float YawSmoothingSeconds = 0.08f;
        private const float OverlapPixels = 6f;
        private const float OverlapScale = 0.8f;

        /// <summary>
        /// Fills <paramref name="state"/>. Markers are added bottom first (tee, then the others, then own ball,
        /// flag, and the local arrow last so it is drawn on top). <paramref name="addOthers"/> lets the caller add
        /// other players' markers at their place in that order.
        /// </summary>
        /// <summary>
        /// Whether the minimap shows: turned on, not hidden with the toggle key, something to show, the game
        /// not paused (the game hides its own HUD then without fading it, so fading with the HUD isn't enough), and
        /// not faded out for the scoreboard (<paramref name="share"/>, see <see cref="EaseCover"/>).
        /// </summary>
        internal static bool Shows(bool enabled, bool hiddenByKey, bool hasView, bool gamePaused, float share) =>
            enabled && !hiddenByKey && hasView && !gamePaused && share > 0f;

        /// <summary>As long as the scoreboard's own fade.</summary>
        private const float CoverFadeSeconds = 0.075f;

        /// <summary>How much of the minimap is left (1 to 0) while the scoreboard or the loading screen comes up, and how much is back once it goes.</summary>
        internal static float EaseCover(float share, bool covered, float dt) =>
            Mathf.MoveTowards(share, covered ? 0f : 1f, dt / CoverFadeSeconds);

        /// <summary>
        /// Metres from where the map is centred (you, or the spectator camera when spectating) to the cup, on the
        /// ground plane. Not from the local player: after finishing, the game parks it far away.
        /// </summary>
        internal static float PinMetres(ViewState state, Vector3 cup) =>
            Vector2.Distance(state.FollowedWorld, new Vector2(cup.x, cup.z));

        internal static void Build(in ViewInputs inputs, ViewState state, System.Action<ViewState> addOthers = null)
        {
            state.Clear();
            if (!inputs.HasLocal)
                return;
            state.Visible = true;
            bool following = inputs.IsSpectating && inputs.HasSpectated;
            Vector3 centre = following ? inputs.SpectatedPos : inputs.LocalPos;
            state.FollowedWorld = new Vector2(centre.x, centre.z);
            state.Frame = new MapFrame
            {
                CentreWorld = inputs.FixedView ? inputs.FixedCentre : state.FollowedWorld,
                YawDeg = inputs.FixedView ? inputs.FixedYawDeg : inputs.RotateWithCamera ? inputs.CameraYawDeg : 0f,
                MetresAcross = inputs.MetresAcross,
                SizePx = inputs.SizePx,
                CentreOffsetY = inputs.OffsetFraction * inputs.SizePx.y,
            };
            Vector2 half = inputs.SizePx * 0.5f;

            if (inputs.Tee.HasValue)
                AddPoint(state, MarkerKind.Tee, inputs.Tee.Value, half, false);

            addOthers?.Invoke(state);

            // While following a player, "your" ball is theirs.
            Vector3? ball = following ? inputs.SpectatedBall : inputs.OwnBall;
            if (inputs.ShowOwnBall && ball.HasValue)
            {
                int before = state.MarkerCount;
                AddPoint(state, MarkerKind.OwnBall, ball.Value, half, inputs.EdgePointers);
                if (state.MarkerCount > before)
                    state.Markers[before].Moving = following ? inputs.SpectatedBallMoving : inputs.BallMoving;
            }

            if (inputs.HasCup)
                AddPoint(state, MarkerKind.Flag, inputs.Cup, half, inputs.EdgePointers);

            if (!inputs.IsSpectating || following)
            {
                state.Add(new MarkerState
                {
                    Kind = MarkerKind.LocalArrow,
                    MapPos = state.Frame.WorldToMap(state.FollowedWorld),
                    RotationDeg = HeadingRotation(following ? inputs.SpectatedYawDeg : inputs.CameraYawDeg, state.Frame.YawDeg),
                    Scale = 1f,
                    Alpha = 1f,
                });
            }

            ShrinkCoveredOpponents(state);
        }

        /// <summary>Adds other balls, opponents and teammates (in that order, bottom first).</summary>
        internal static void AddOthers(ViewState state, PlayerTable players, in OthersOptions options, Vector3 localPos)
        {
            if (!options.ShowOthers)
                return;
            Vector2 half = state.Frame.SizePx * 0.5f;
            // Only in team matches: without a team of your own (free for all, or while spectating) nobody is a teammate.
            bool teammatesOnly = options.TeammatesOnly && options.LocalTeam != Team.None;

            if (options.ShowOtherBalls)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    ref readonly TrackedPlayer p = ref players[i];
                    if (!p.Snapshot.HasBall || IsSpectated(p.Snapshot, options) || (teammatesOnly && !IsTeammate(p.Snapshot.Team, options.LocalTeam)))
                        continue;
                    AddPoint(state, MarkerKind.OtherBall, p.Snapshot.Ball, half, false, 0f, 1f, 1f, (byte)p.Snapshot.Team);
                }
            }

            if (!teammatesOnly)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    ref readonly TrackedPlayer p = ref players[i];
                    if (!Shown(p.Snapshot) || IsSpectated(p.Snapshot, options) || IsTeammate(p.Snapshot.Team, options.LocalTeam))
                        continue;
                    float metres = Vector2.Distance(new Vector2(p.SmoothPos.x, p.SmoothPos.z), new Vector2(localPos.x, localPos.z));
                    AddPoint(state, MarkerKind.Opponent, p.SmoothPos, half, false,
                             HeadingRotation(p.SmoothYaw, state.Frame.YawDeg), 1f, OpponentAlpha(metres), (byte)p.Snapshot.Team);
                }
            }

            for (int i = 0; i < players.Count; i++)
            {
                ref readonly TrackedPlayer p = ref players[i];
                if (!p.Snapshot.Visible || IsSpectated(p.Snapshot, options) || !IsTeammate(p.Snapshot.Team, options.LocalTeam))
                    continue; // teammates stay on the map while smoke-bombed
                AddPoint(state, MarkerKind.Teammate, p.SmoothPos, half, options.EdgePointers,
                         HeadingRotation(p.SmoothYaw, state.Frame.YawDeg), 1f, 1f, (byte)p.Snapshot.Team);
            }
        }

        /// <summary>Adds item boxes and checkpoints that are on the map (no edge pointers), under everything else.</summary>
        internal static void AddPlaces(ViewState state, System.Collections.Generic.IReadOnlyList<PlaceSnapshot> places, in PlaceOptions options)
        {
            if (places == null || (!options.ShowItemBoxes && !options.ShowCheckpoints && !options.ShowJumpPads))
                return;
            Vector2 half = state.Frame.SizePx * 0.5f;
            int limit = state.MarkerCount + ViewState.PlaceBudget;
            for (int i = 0; i < places.Count && state.MarkerCount < limit; i++)
            {
                PlaceSnapshot p = places[i];
                int before = state.MarkerCount;
                if (p.Kind == PlaceKind.ItemBox && options.ShowItemBoxes)
                    AddPoint(state, MarkerKind.ItemBox, p.Pos, half, false, 0f, 1f, p.Ready ? 1f : 0.3f + 0.3f * Mathf.Clamp01(p.Fill));
                else if (p.Kind == PlaceKind.Checkpoint && options.ShowCheckpoints)
                    AddPoint(state, p.Active ? MarkerKind.CheckpointActive : MarkerKind.Checkpoint, p.Pos, half, false, 0f, 1f, p.Active ? 1f : 0.7f);
                else if (p.Kind == PlaceKind.JumpPad && options.ShowJumpPads)
                    AddPoint(state, p.Vertical ? MarkerKind.JumpPadUp : MarkerKind.JumpPad, p.Pos, half, false,
                             p.Vertical ? 0f : HeadingRotation(p.YawDeg, state.Frame.YawDeg));
                if (state.MarkerCount > before)
                    state.Markers[before].Variant = p.Variant;
            }
        }

        /// <summary>Whether an opponent may be drawn: spawned, not spectating, and not invisible (smoke bomb). Teammates skip the smoke-bomb check.</summary>
        internal static bool Shown(in PlayerSnapshot p) => p.Visible && !p.Invisible;

        private static bool IsSpectated(in PlayerSnapshot p, in OthersOptions options) => options.SpectatedId != 0 && p.Id == options.SpectatedId;

        internal static bool IsTeammate(Team theirs, Team mine) => theirs != Team.None && theirs == mine;

        /// <summary>1 up to 50 m away, fading to 0.6 at 300 m and beyond.</summary>
        internal static float OpponentAlpha(float metres) => Mathf.Lerp(1f, 0.6f, Mathf.InverseLerp(50f, 300f, metres));

        /// <summary>Opponent markers within a few pixels of a marker drawn above them shrink, so the one on top stays readable.</summary>
        private static void ShrinkCoveredOpponents(ViewState state)
        {
            for (int i = 0; i < state.MarkerCount; i++)
            {
                if (state.Markers[i].Kind != MarkerKind.Opponent)
                    continue;
                for (int j = i + 1; j < state.MarkerCount; j++)
                {
                    MarkerKind above = state.Markers[j].Kind;
                    if (above == MarkerKind.Opponent || above == MarkerKind.OtherBall)
                        continue;
                    if ((state.Markers[j].MapPos - state.Markers[i].MapPos).sqrMagnitude <= OverlapPixels * OverlapPixels)
                    {
                        state.Markers[i].Scale = OverlapScale;
                        break;
                    }
                }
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

        /// <summary>Eases the zoom towards <paramref name="target"/>: out at 3 per second, back in at 1.5 per second.</summary>
        internal static float EaseZoom(float current, float target, float dt)
        {
            float rate = target > current ? 3f : 1.5f;
            return current + (target - current) * (1f - Mathf.Exp(-rate * Mathf.Max(0f, dt)));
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
