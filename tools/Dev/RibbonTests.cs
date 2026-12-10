using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>The shot ribbon's model: segments, charge and flag positions, and going stale.</summary>
    internal static partial class Tests
    {
        private static ShotSample[] Samples(TerrainLayer layer, byte hazard = 0)
        {
            var s = new ShotSample[RibbonModel.SampleCount];
            for (int i = 0; i < s.Length; i++)
                s[i] = new ShotSample { PosWorld = new Vector2(0f, i), Distance = i, Layer = (byte)layer, Hazard = hazard };
            return s;
        }

        private static void RibbonTests()
        {
            var model = new RibbonModel();

            // SegmentsMergeRuns
            ShotSample[] mixed = Samples(TerrainLayer.Fairway);
            for (int i = 100; i < 201; i++) mixed[i].Layer = (byte)TerrainLayer.Rough;
            for (int i = 201; i < 301; i++) mixed[i].Hazard = ShotSample.HazardFor(OutOfBoundsHazard.Water);
            model.Replace(mixed, false, Vector2.zero, -1f, 0f);
            Check(model.SegmentCount == 3, $"fairway, rough, water make three segments ({model.SegmentCount})");
            Check(model.Segment(0).From == 0 && model.Segment(0).To == 99, "fairway runs 0 to 99");
            Check(model.Segment(1).From == 100 && model.Segment(1).To == 200, "rough runs 100 to 200");
            Check(model.Segment(2).From == 201 && model.Segment(2).To == 300, "water runs 201 to 300");
            Color32 waterRibbon = RibbonModel.ColourFor(mixed[250]);
            Check(Same(model.Segment(2).Colour, waterRibbon) && Same(waterRibbon, RibbonModel.HazardColour(ShotSample.HazardFor(OutOfBoundsHazard.Water))), "the last segment is water-coloured");
            Check(!Same(model.Segment(0).Colour, model.Segment(1).Colour), "fairway and rough segments differ");
            Check(Near(model.MaxDistance, 300f), "the longest landing is the shot's reach");

            // ChargeIndexMapping
            model.SetCharge(0f);
            Check(model.ChargeIndex == 0 && !model.Overcharged, "no charge: index 0");
            model.SetCharge(0.5f);
            Check(model.ChargeIndex == 150, "half charge: index 150");
            model.SetCharge(1f);
            Check(model.ChargeIndex == 300 && !model.Overcharged, "full charge: index 300");
            model.SetCharge(1.2f);
            Check(model.ChargeIndex == 300 && model.Overcharged, "overcharge clamps to 300 and is flagged");

            // FlagIndexFromSpeed
            model.Replace(mixed, false, Vector2.zero, 0.37f, 0f);
            Check(model.FlagIndex == 111, $"flag at speed 0.37 is index 111 ({model.FlagIndex})");
            model.Replace(mixed, false, Vector2.zero, -1f, 0f);
            Check(model.FlagIndex == -1, "no flag in reach: -1");

            // RibbonGoesStaleThenHides (Review Focus 4)
            model = new RibbonModel();
            Check(model.State(0f) == RibbonState.None, "nothing before the first estimate");
            model.Replace(Samples(TerrainLayer.Fairway), false, Vector2.zero, -1f, 0f);
            model.MarkHidden(1f);
            model.MarkHidden(1.3f);
            Check(model.State(0.9f) == RibbonState.Live, "live before it was hidden");
            Check(model.State(1.2f) == RibbonState.Stale, "stale just after");
            Check(model.State(1.6f) == RibbonState.None, "gone half a second after it was first hidden");

            // RibbonReplacesWholeOnNewCopy (Review Focus 4)
            model = new RibbonModel();
            model.Replace(Samples(TerrainLayer.Fairway), false, Vector2.zero, -1f, 0f);
            int version = model.Version;
            model.Replace(Samples(TerrainLayer.Sand), false, Vector2.zero, -1f, 0.1f);
            Check(model.SegmentCount == 1 && Same(model.Segment(0).Colour, RibbonModel.ColourFor(Samples(TerrainLayer.Sand)[0])), "a new copy replaces the whole ribbon");
            Check(model.Version > version, "and bumps the version");
            Check(model.State(0.2f) == RibbonState.Live, "a new copy after hiding is live again");

            // Samples the game marks as no terrain or out of level bounds.
            Check(ShotSample.FromGame(-1, -1, -1, false, false).Layer == MapRaster.NoTerrain, "no terrain is mapped to NoTerrain");
            Check(ShotSample.FromGame((int)TerrainLayer.Green, -1, (int)OutOfBoundsHazard.Lava, false, false).Hazard == ShotSample.HazardFor(OutOfBoundsHazard.Lava), "a lava landing is a lava hazard");
            Check(ShotSample.FromGame((int)TerrainLayer.Green, -1, -1, false, false).Hazard == 0, "a green landing has no hazard");

            // Zoom easing: out quickly, back in slowly.
            float z = ViewModel.EaseZoom(160f, 400f, 0.1f);
            float back = ViewModel.EaseZoom(400f, 160f, 0.1f);
            Check(z > 160f && z < 400f && (z - 160f) > (400f - back), $"zoom eases out faster than it comes back ({z:0}, {back:0})");
        }
    }
}
