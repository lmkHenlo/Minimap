namespace Minimap.Dev
{
    /// <summary>Cover rules: what a map sample shows from its three top-down ray hits.</summary>
    internal static partial class Tests
    {
        private static void CoverTests()
        {
            Check(CoverRules.Classify(10f, 10f, float.NaN, float.NaN, float.NaN) == CoverKind.None, "nothing hit: bare ground");
            Check(CoverRules.Classify(10f, 10f, 18f, float.NaN, float.NaN) == CoverKind.Foliage, "leaves hit: foliage");
            Check(CoverRules.Classify(10f, 10f, 9.5f, float.NaN, float.NaN) == CoverKind.None && CoverRules.Classify(10f, 10f, 9.8f, float.NaN, float.NaN) == CoverKind.Foliage,
                "leaves first hit more than 0.25 m below the ground don't count (0.5 m below no, 0.2 m below yes)");
            Check(CoverRules.Classify(10f, 9.7f, 9f, float.NaN, 10f) == CoverKind.Raised, "a buried leaf hit doesn't hide a raised piece");
            Check(CoverRules.Classify(10f, 10f, float.NaN, 14f, float.NaN) == CoverKind.Structure, "solid 4 m up: structure");
            Check(CoverRules.Classify(10f, 10f, float.NaN, 10.3f, float.NaN) == CoverKind.None, "solid flush with the ground is not a structure");
            Check(CoverRules.Classify(10f, 10f, 18f, 14f, float.NaN) == CoverKind.Foliage && CoverRules.Classify(10f, 10f, 12f, 14f, float.NaN) == CoverKind.Structure, "the higher of leaves and solid wins");
            Check(CoverRules.Classify(10f, 10f, 14f, 14f, float.NaN) == CoverKind.Structure, "on an exact tie the structure wins");
            Check(CoverRules.Classify(10f, 10f, float.NaN, float.NaN, 10.2f) == CoverKind.Raised && CoverRules.Classify(10f, 10f, float.NaN, float.NaN, 10.05f) == CoverKind.None, "raised only from 0.1 m");
            Check(CoverRules.Classify(10f, 10f, float.NaN, 14f, 11f) == CoverKind.Structure, "a structure on a raised piece is a structure");
            // Raised pieces are measured from the terrain alone: the map's ground already includes them.
            Check(CoverRules.Classify(10f, 9.7f, float.NaN, float.NaN, 10f) == CoverKind.Raised, "a raised piece 0.3 m above the terrain shows, though the map ground is its top");
            Check(CoverRules.Classify(10f, 10f, float.NaN, float.NaN, 10f) == CoverKind.None, "a piece flush with the terrain does not");
            Check(CoverRules.Classify(10f, 5f, float.NaN, 10.3f, float.NaN) == CoverKind.None && CoverRules.Classify(10f, 5f, float.NaN, 14f, 10f) == CoverKind.Structure,
                "structures still measure from the map ground");
            Check(CoverRules.Classify(10f, 10f, 18f, 10.3f, 11f) == CoverKind.Foliage, "leaves over a flush solid still show foliage");
            Check(CoverRules.Classify(10f, 10f, 12f, 10.3f, 11f) == CoverKind.Foliage && CoverRules.TopOf(CoverKind.Foliage, 12f, 10.3f, 11f) == 12f, "leaves beat raised when no structure counts");
            Check(CoverRules.TopOf(CoverKind.Structure, 12f, 14f, 11f) == 14f && CoverRules.TopOf(CoverKind.Raised, float.NaN, float.NaN, 11f) == 11f, "TopOf returns the top Classify used");
            Check(float.IsNaN(CoverRules.TopOf(CoverKind.None, 12f, 14f, 11f)), "no cover has no top");
            Check(CoverRules.EncodeTop(4f) == 16 && CoverRules.EncodeTop(-1f) == 0 && CoverRules.EncodeTop(100f) == 255 && Near(CoverRules.DecodeTop(16), 4f), "tops in quarter metres, capped");
            Check(CoverRules.Shown(CoverKind.Trunk, false, true) && !CoverRules.Shown(CoverKind.Trunk, true, false), "trunks follow ShowStructureShapes");
            Check(CoverRules.Shown(CoverKind.Foliage, true, false) && !CoverRules.Shown(CoverKind.Foliage, false, true), "leaves follow ShowTreeShapes");
            Check(CoverRules.Shown(CoverKind.Raised, false, true) && CoverRules.Shown(CoverKind.Pole, false, true), "raised pieces and poles follow ShowStructureShapes");
            Check(!CoverRules.Shown(CoverKind.None, true, true), "bare ground is never cover");
            Check(CoverRules.PoleShowsOver(CoverKind.None, 0, 8) && CoverRules.PoleShowsOver(CoverKind.Raised, 12, 8),
                "a pole shows over bare ground and over raised pieces, however tall");
            Check(!CoverRules.PoleShowsOver(CoverKind.Structure, 16, 8) && CoverRules.PoleShowsOver(CoverKind.Structure, 16, 16) &&
                  CoverRules.PoleShowsOver(CoverKind.Structure, 4, 8) && !CoverRules.PoleShowsOver(CoverKind.Foliage, 24, 8),
                "over a structure or leaves, only a pole at least as tall shows");
            Check(CoverRules.Submerged(10f, 16, 14.5f) && !CoverRules.Submerged(10f, 16, 13.9f), "under water once the water passes the top");
        }
    }
}
