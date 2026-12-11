using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>Reads the other players from the game each frame into a <see cref="PlayerTable"/>.</summary>
    internal sealed class PlayerTracker
    {
        private PlayerSnapshot[] _frame = new PlayerSnapshot[32];

        internal PlayerTable Table { get; } = new PlayerTable();
        internal Team LocalTeam { get; private set; }

        internal void Tick(float dt)
        {
            PlayerInfo local = GameManager.LocalPlayerInfo;
            LocalTeam = local != null ? local.GetEffectiveTeam() : Team.None;

            // RemotePlayers is filled on every peer (RemotePlayerPerConnectionId only on the host).
            List<PlayerInfo> remote = GameManager.RemotePlayers;
            int count = 0;
            if (remote != null)
            {
                for (int i = 0; i < remote.Count; i++)
                {
                    PlayerInfo p = remote[i];
                    if (p == null)
                        continue;
                    if (count == _frame.Length)
                        System.Array.Resize(ref _frame, _frame.Length * 2);
                    ref PlayerSnapshot s = ref _frame[count++];
                    Transform t = p.transform;
                    s.Id = p.GetInstanceID();
                    s.InstanceId = s.Id;
                    s.Pos = t.position;
                    s.YawDeg = t.eulerAngles.y;
                    s.Team = p.GetEffectiveTeam();
                    bool spectating = p.AsSpectator != null && p.AsSpectator.IsSpectating;
                    s.Visible = p.Movement != null && p.Movement.IsVisible && !spectating;
                    s.Invisible = p.IsSmokeBombInvisibilityActive;
                    GolfBall ball = p.AsGolfer != null ? p.AsGolfer.OwnBall : null;
                    s.HasBall = ball != null;
                    s.Ball = ball != null ? ball.transform.position : default;
                    s.BallMoving = ball != null && !ball.IsStationary;
                }
            }
            Table.Update(_frame, count, dt);
        }
    }
}
