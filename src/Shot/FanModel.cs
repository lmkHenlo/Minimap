using System;
using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>Everything that changes the reach fan. A new key means recompute; small wobbles round away.</summary>
    internal readonly struct FanKey : IEquatable<FanKey>
    {
        private readonly bool _valid;
        private readonly int _x, _z, _pitch, _swing, _power, _water, _generation, _directions;
        private readonly bool _putt;

        private FanKey(int x, int z, int pitch, int swing, bool putt, int power, int water, int generation, int directions)
        {
            _valid = true;
            _x = x; _z = z; _pitch = pitch; _swing = swing; _putt = putt;
            _power = power; _water = water; _generation = generation; _directions = directions;
        }

        /// <summary>Ball position and water height rounded to 0.25 m, pitch to 0.5 degrees.</summary>
        internal static FanKey From(Vector3 ball, float pitchDeg, int swingType, bool isPutt, float swingPowerRule,
                                    float waterHeight, int holeGeneration, int directions) =>
            new FanKey(Mathf.RoundToInt(ball.x / 0.25f), Mathf.RoundToInt(ball.z / 0.25f), Mathf.RoundToInt(pitchDeg / 0.5f),
                       swingType, isPutt, Mathf.RoundToInt(swingPowerRule * 1000f), Mathf.RoundToInt(waterHeight / 0.25f),
                       holeGeneration, directions);

        internal int Generation => _generation;

        public bool Equals(FanKey o) =>
            _valid == o._valid && _x == o._x && _z == o._z && _pitch == o._pitch && _swing == o._swing && _putt == o._putt &&
            _power == o._power && _water == o._water && _generation == o._generation && _directions == o._directions;

        public override bool Equals(object obj) => obj is FanKey k && Equals(k);

        public override int GetHashCode() => (_x * 397) ^ (_z * 31) ^ _pitch ^ (_generation << 8);
    }

    /// <summary>
    /// The area your ball can reach from where it lies: the full-power landing in each of N directions,
    /// joined into an outline, with each wedge tinted by the ground it lands on.
    /// </summary>
    internal sealed class FanModel
    {
        private Vector2[] _outline = new Vector2[32];
        private Color32[] _colours = new Color32[32];
        private bool[] _set = new bool[32];
        private int _setCount;

        internal FanKey Key { get; private set; }
        internal int Directions { get; private set; }
        internal Vector2 BallWorld { get; private set; }
        internal int Version { get; private set; }
        internal bool Complete => Directions > 0 && _setCount == Directions;

        internal void Begin(FanKey key, int directions, Vector2 ballWorld)
        {
            if (_outline.Length < directions)
            {
                _outline = new Vector2[directions];
                _colours = new Color32[directions];
                _set = new bool[directions];
            }
            Array.Clear(_set, 0, _set.Length);
            _setCount = 0;
            Key = key;
            Directions = directions;
            BallWorld = ballWorld;
            Version++;
        }

        /// <summary>Takes the full-power landing for direction <paramref name="i"/>. Landings outside every polygon are out of level.</summary>
        internal void SetDirection(int i, float yawDeg, ShotSample[] samples, IReadOnlyList<IReadOnlyList<Vector2>> levelPolygons)
        {
            ShotSample full = samples[samples.Length - 1];
            if (levelPolygons != null && !Inside(full.PosWorld, levelPolygons))
                full.OutOfLevel = true;
            _outline[i] = full.PosWorld;
            _colours[i] = RibbonModel.ColourFor(full);
            if (!_set[i])
            {
                _set[i] = true;
                _setCount++;
            }
            Version++;
        }

        /// <summary>
        /// Only around a ball that is resting where the fan was worked out (within 0.25 m), and not while you are
        /// lined up at it (whether or not the shot line or carry is on).
        /// </summary>
        internal bool ShowsFor(Vector2 ballWorld, bool stationary, bool linedUp) =>
            Complete && stationary && !linedUp && (ballWorld - BallWorld).sqrMagnitude < 0.25f * 0.25f;

        internal Vector2 OutlinePoint(int i) => _outline[i];

        internal Color32 WedgeColour(int i) => _colours[i];

        /// <summary>Even-odd test against all polygons; with none, everything is inside.</summary>
        internal static bool Inside(Vector2 p, IReadOnlyList<IReadOnlyList<Vector2>> polygons)
        {
            if (polygons == null || polygons.Count == 0)
                return true;
            bool inside = false;
            foreach (IReadOnlyList<Vector2> poly in polygons)
            {
                int n = poly.Count;
                for (int k = 0, j = n - 1; k < n; j = k++)
                {
                    Vector2 a = poly[k], b = poly[j];
                    if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                        inside = !inside;
                }
            }
            return inside;
        }
    }
}
