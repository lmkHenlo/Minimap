using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>One predicted landing, copied from the game's estimate.</summary>
    internal struct ShotSample
    {
        internal Vector2 PosWorld;
        internal float Distance;
        /// <summary>(byte)TerrainLayer, or <see cref="MapRaster.NoTerrain"/>.</summary>
        internal byte Layer;
        /// <summary>0 = none; 1 + OutOfBoundsHazard (water, fog, lava); 100 + LevelHazardType.</summary>
        internal byte Hazard;
        internal bool OutOfLevel;
        /// <summary>Could end up under rising water or lava.</summary>
        internal bool PotentialHazard;

        internal const byte LevelHazardBase = 100;

        internal static byte HazardFor(OutOfBoundsHazard type) => (byte)(1 + (int)type);

        /// <summary>From the game's fields, where -1 means "none" for the layer and both hazards.</summary>
        internal static ShotSample FromGame(int layer, int levelHazard, int outOfBoundsHazard, bool outOfLevel, bool potentialHazard)
        {
            byte hazard = 0;
            if (outOfBoundsHazard >= 0) hazard = (byte)(1 + outOfBoundsHazard);
            else if (levelHazard >= 0) hazard = (byte)(LevelHazardBase + levelHazard);
            return new ShotSample
            {
                Layer = layer < 0 || layer >= MapRaster.NoTerrain ? MapRaster.NoTerrain : (byte)layer,
                Hazard = hazard,
                OutOfLevel = outOfLevel,
                PotentialHazard = potentialHazard,
            };
        }
    }

    internal enum RibbonState
    {
        None,
        Live,
        Stale
    }

    internal struct RibbonSegment
    {
        /// <summary>First and last sample index, inclusive.</summary>
        internal int From, To;
        internal Color32 Colour;
    }

    /// <summary>
    /// The shot line: where the ball first lands (or, for putts, stops) at each of the game's 301 power steps,
    /// grouped into runs of the same ground. Replaced whole on every new estimate; never mixed.
    /// </summary>
    internal sealed class RibbonModel
    {
        internal const int SampleCount = 301;
        private const float StaleSeconds = 0.5f;
        private const float ChargeVisibleSeconds = 0.3f;

        private static readonly Color32 OutOfLevelColour = new Color32(226, 58, 52, 255);

        private readonly ShotSample[] _samples = new ShotSample[SampleCount];
        private readonly RibbonSegment[] _segments = new RibbonSegment[SampleCount];

        private bool _hasData;
        private float _hiddenAt = -1f;
        private float _chargeAt = float.NegativeInfinity;

        internal int Version { get; private set; }
        internal bool IsPutt { get; private set; }
        internal Vector2 BallWorld { get; private set; }
        internal int SegmentCount { get; private set; }
        internal int ChargeIndex { get; private set; }
        internal bool Overcharged { get; private set; }
        internal int FlagIndex { get; private set; } = -1;
        internal float MaxDistance { get; private set; }

        internal ref readonly ShotSample Sample(int i) => ref _samples[i];
        internal RibbonSegment Segment(int i) => _segments[i];

        /// <summary>The hole the current line belongs to (HoleContext.Generation when it was copied).</summary>
        internal int Generation { get; private set; }

        internal void Replace(ShotSample[] src, bool isPutt, Vector2 ballWorld, float flagSpeed, float now, int generation = 0)
        {
            Generation = generation;
            System.Array.Copy(src, _samples, SampleCount);
            IsPutt = isPutt;
            BallWorld = ballWorld;
            FlagIndex = flagSpeed < 0f ? -1 : Mathf.Clamp(Mathf.RoundToInt(flagSpeed * (SampleCount - 1)), 0, SampleCount - 1);
            _hasData = true;
            _hiddenAt = -1f;

            float max = 0f;
            int count = 0;
            for (int i = 0; i < SampleCount; i++)
            {
                max = Mathf.Max(max, _samples[i].Distance);
                if (count > 0 && SameRun(_samples[_segments[count - 1].From], _samples[i]))
                {
                    _segments[count - 1].To = i;
                    continue;
                }
                _segments[count++] = new RibbonSegment { From = i, To = i, Colour = ColourFor(_samples[i]) };
            }
            SegmentCount = count;
            MaxDistance = max;
            Version++;
        }

        /// <summary>The game stopped estimating. The first call starts the stale period; later calls don't extend it.</summary>
        internal void MarkHidden(float now)
        {
            if (_hasData && _hiddenAt < 0f)
                _hiddenAt = now;
        }

        /// <summary>
        /// Called every frame. The game only hides the power bar's bands while the player is aiming, so the line
        /// is also retired here: when aiming ends, when the line is switched off, or (at once) on a new hole.
        /// </summary>
        internal void Sync(bool aiming, bool enabled, int generation, float now)
        {
            if (!_hasData)
                return;
            if (generation != Generation)
            {
                _hasData = false;
                Version++;
                return;
            }
            if (!aiming || !enabled)
                MarkHidden(now);
        }

        internal void SetCharge(float normalizedPower, float now = float.NaN)
        {
            ChargeIndex = Mathf.RoundToInt(Mathf.Clamp01(normalizedPower) * (SampleCount - 1));
            Overcharged = normalizedPower > 1f;
            if (!float.IsNaN(now))
                _chargeAt = now;
        }

        /// <summary>Charging right now (the power bar was updated in the last 0.3 s).</summary>
        internal bool ChargeVisible(float now) => now - _chargeAt < ChargeVisibleSeconds;

        internal RibbonState State(float now)
        {
            if (!_hasData)
                return RibbonState.None;
            if (_hiddenAt < 0f || now < _hiddenAt)
                return RibbonState.Live;
            return now - _hiddenAt < StaleSeconds ? RibbonState.Stale : RibbonState.None;
        }

        private static bool SameRun(in ShotSample a, in ShotSample b) =>
            a.Layer == b.Layer && a.Hazard == b.Hazard && a.OutOfLevel == b.OutOfLevel && a.PotentialHazard == b.PotentialHazard;

        /// <summary>Ribbon colours are the map's colours made brighter, so the line stands out on the map.</summary>
        internal static Color32 ColourFor(in ShotSample s)
        {
            if (s.OutOfLevel)
                return OutOfLevelColour;
            if (s.Hazard != 0)
                return HazardColour(s.Hazard);
            if (s.Layer == MapRaster.NoTerrain)
                return OutOfLevelColour;
            Color32 c = Brighten(Palette.ForLayer((TerrainLayer)s.Layer, false), 0.45f);
            return s.PotentialHazard ? Mix(c, Palette.Water(OutOfBoundsHazard.Water, false), 0.4f) : c;
        }

        internal static Color32 HazardColour(byte hazard)
        {
            if (hazard >= ShotSample.LevelHazardBase)
                return Brighten(Palette.ForLayer(TerrainLayer.BreakableIce, false), 0.3f);
            return Brighten(Palette.Water((OutOfBoundsHazard)(hazard - 1), false), 0.25f);
        }

        private static Color32 Brighten(Color32 c, float t) => Mix(c, new Color32(255, 255, 255, 255), t);

        private static Color32 Mix(Color32 a, Color32 b, float t) => new Color32(
            (byte)Mathf.RoundToInt(a.r + (b.r - a.r) * t), (byte)Mathf.RoundToInt(a.g + (b.g - a.g) * t),
            (byte)Mathf.RoundToInt(a.b + (b.b - a.b) * t), 255);
    }
}
