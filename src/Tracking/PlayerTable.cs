using System;
using UnityEngine;

namespace Minimap
{
    /// <summary>Another player as read from the game this frame.</summary>
    internal struct PlayerSnapshot
    {
        /// <summary>The player object's instance id (a new object is a new player).</summary>
        internal int Id;
        /// <summary>The same value as <see cref="Id"/> from the game; the table still treats a change as a new player.</summary>
        internal int InstanceId;
        internal Vector3 Pos;
        internal float YawDeg;
        internal Team Team;
        /// <summary>Spawned and not spectating.</summary>
        internal bool Visible;
        /// <summary>Hidden by a smoke bomb: never shown (unless you spectate them, which draws them separately).</summary>
        internal bool Invisible;
        internal bool HasBall;
        internal Vector3 Ball;
        internal bool BallMoving;
    }

    internal struct TrackedPlayer
    {
        internal PlayerSnapshot Snapshot;
        internal Vector3 SmoothPos;
        internal float SmoothYaw;
        internal bool Seen;
    }

    /// <summary>
    /// Other players for the minimap, smoothed over 0.15 s. A player who leaves is dropped the same frame;
    /// a jump over 15 m (respawn) is shown at once, not glided to.
    /// </summary>
    internal sealed class PlayerTable
    {
        private const float SmoothingSeconds = 0.15f;
        private const float SnapMetres = 15f;

        private TrackedPlayer[] _items = new TrackedPlayer[32];

        internal int Count { get; private set; }
        internal int Capacity => _items.Length;

        internal ref readonly TrackedPlayer this[int i] => ref _items[i];

        internal void Update(PlayerSnapshot[] current, int count, float dt)
        {
            for (int i = 0; i < Count; i++)
                _items[i].Seen = false;

            float k = 1f - Mathf.Exp(-Mathf.Max(0f, dt) / SmoothingSeconds);
            for (int c = 0; c < count; c++)
            {
                ref PlayerSnapshot s = ref current[c];
                int i = Find(s.Id);
                if (i < 0)
                {
                    if (Count == _items.Length)
                        Array.Resize(ref _items, _items.Length * 2);
                    i = Count++;
                    Reset(ref _items[i], s);
                    continue;
                }
                ref TrackedPlayer t = ref _items[i];
                if (t.Snapshot.InstanceId != s.InstanceId || (s.Pos - t.SmoothPos).sqrMagnitude > SnapMetres * SnapMetres)
                {
                    Reset(ref t, s);
                    continue;
                }
                t.Snapshot = s;
                t.SmoothPos += (s.Pos - t.SmoothPos) * k;
                t.SmoothYaw = Mathf.Repeat(t.SmoothYaw + Mathf.DeltaAngle(t.SmoothYaw, s.YawDeg) * k, 360f);
                t.Seen = true;
            }

            int write = 0;
            for (int read = 0; read < Count; read++)
            {
                if (!_items[read].Seen)
                    continue;
                if (write != read)
                    _items[write] = _items[read];
                write++;
            }
            for (int i = write; i < Count; i++)
                _items[i] = default;
            Count = write;
        }

        private static void Reset(ref TrackedPlayer t, in PlayerSnapshot s)
        {
            t.Snapshot = s;
            t.SmoothPos = s.Pos;
            t.SmoothYaw = s.YawDeg;
            t.Seen = true;
        }

        private int Find(int id)
        {
            for (int i = 0; i < Count; i++)
                if (_items[i].Snapshot.Id == id)
                    return i;
            return -1;
        }
    }
}
