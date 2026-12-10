using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>The reach fan's model: when to recompute, the outline, completeness, and out-of-level landings.</summary>
    internal static partial class Tests
    {
        private static FanKey Key(float x, float pitch = 30f, int swing = 0, int generation = 1) =>
            FanKey.From(new Vector3(x, 0f, 10f), pitch, swing, false, 1f, 0f, generation, 32);

        private static void FanTests()
        {
            // KeyEqualityRounding
            Check(Key(1.00f).Equals(Key(1.10f)), "ball 0.1 m apart: same key");
            Check(!Key(1.00f).Equals(Key(1.30f)), "ball 0.3 m apart: new key");
            Check(!Key(1f, pitch: 30f).Equals(Key(1f, pitch: 31f)), "pitch changed: new key");
            Check(!Key(1f, swing: 0).Equals(Key(1f, swing: 1)), "swing type changed: new key");
            Check(!Key(1f, generation: 1).Equals(Key(1f, generation: 2)), "new hole: new key");
            Check(!default(FanKey).Equals(Key(0f)), "an empty key never matches a real one");

            // OutlineUsesMaxPower
            var model = new FanModel();
            model.Begin(Key(0f), 4, new Vector2(0f, 10f));
            ShotSample[] shot = Samples(TerrainLayer.Fairway);
            for (int i = 0; i < shot.Length; i++) shot[i].PosWorld = new Vector2(0f, 10f + i * 0.5f);
            shot[300].Layer = (byte)TerrainLayer.Green;
            model.SetDirection(0, 0f, shot, null);
            Check(model.OutlinePoint(0) == shot[300].PosWorld, "the outline point is the full-power landing");
            Check(Same(model.WedgeColour(0), RibbonModel.ColourFor(shot[300])), "the wedge is coloured by where full power lands");

            // FanIncompleteUntilAllDirections
            Check(!model.Complete, "one of four directions: not complete");
            model.SetDirection(1, 90f, shot, null);
            model.SetDirection(2, 180f, shot, null);
            Check(!model.Complete, "three of four: not complete");
            model.SetDirection(3, 270f, shot, null);
            Check(model.Complete, "all four: complete");
            model.Begin(Key(5f), 4, Vector2.zero);
            Check(!model.Complete, "a new key starts incomplete");

            // Landings outside the level's outline are marked out of level.
            var square = new List<IReadOnlyList<Vector2>> { new List<Vector2> { new Vector2(-20, -20), new Vector2(20, -20), new Vector2(20, 20), new Vector2(-20, 20), new Vector2(-20, -20) } };
            Check(FanModel.Inside(new Vector2(0f, 0f), square), "the middle is inside");
            Check(!FanModel.Inside(new Vector2(30f, 0f), square), "outside the square is outside");
            Check(FanModel.Inside(new Vector2(999f, 0f), new List<IReadOnlyList<Vector2>>()), "with no outline, everything counts as inside");
            ShotSample[] far = Samples(TerrainLayer.Fairway);
            far[300].PosWorld = new Vector2(100f, 0f);
            model.Begin(Key(0f), 1, Vector2.zero);
            model.SetDirection(0, 90f, far, square);
            Check(Same(model.WedgeColour(0), RibbonModel.ColourFor(new ShotSample { OutOfLevel = true })), "a full-power landing out of the level is coloured out of bounds");
        }
    }
}
