using UnityEngine;

namespace Minimap
{
    /// <summary>What a map sample shows on top of the ground.</summary>
    internal enum CoverKind : byte
    {
        None = 0,
        Foliage = 1,
        Structure = 2,
        Raised = 3,
        Trunk = 4,
        Pole = 5
    }

    /// <summary>
    /// Decides what each map sample shows from three top-down ray hits (leaves, solid scenery, raised pieces).
    /// A top is <see cref="float.NaN"/> when its ray hit nothing.
    /// </summary>
    internal static class CoverRules
    {
        /// <summary>Solid scenery must stand this far above the ground to count as a structure.</summary>
        internal const float StructureMinMetres = 0.5f;

        /// <summary>
        /// Leaves first hit further than this below the ground don't count (leaf triggers that reach under the ground
        /// with nothing above it).
        /// </summary>
        internal const float FoliageBelowGroundMetres = 0.25f;

        /// <summary>A raised piece must stand this far above the terrain under it to be drawn.</summary>
        internal const float RaisedMinMetres = 0.1f;

        /// <summary>Stored tops are whole steps of this many metres.</summary>
        internal const float TopStep = 0.25f;

        /// <summary>
        /// The cover at a sample. The higher of leaves and a counting structure wins (a tie goes to the structure,
        /// the obstacle); a raised piece shows only when neither applies. Structures are measured from the map's
        /// <paramref name="ground"/>; raised pieces from <paramref name="terrainGround"/>, the terrain alone, since the
        /// map's ground already includes them.
        /// </summary>
        internal static CoverKind Classify(float ground, float terrainGround, float foliageTop, float structureTop, float raisedTop)
        {
            bool structure = !float.IsNaN(structureTop) && structureTop - ground >= StructureMinMetres;
            bool foliage = !float.IsNaN(foliageTop) && foliageTop >= ground - FoliageBelowGroundMetres;
            if (structure && foliage) return foliageTop > structureTop ? CoverKind.Foliage : CoverKind.Structure;
            if (structure) return CoverKind.Structure;
            if (foliage) return CoverKind.Foliage;
            if (!float.IsNaN(raisedTop) && raisedTop - terrainGround >= RaisedMinMetres) return CoverKind.Raised;
            return CoverKind.None;
        }

        /// <summary>The top that <see cref="Classify"/> used for this kind (NaN for none and for kinds it never returns).</summary>
        internal static float TopOf(CoverKind kind, float foliageTop, float structureTop, float raisedTop)
        {
            switch (kind)
            {
                case CoverKind.Foliage: return foliageTop;
                case CoverKind.Structure: return structureTop;
                case CoverKind.Raised: return raisedTop;
                default: return float.NaN;
            }
        }

        /// <summary>A height above the ground in whole quarter metres, from 0 to 255.</summary>
        internal static byte EncodeTop(float metresAboveGround)
        {
            float steps = Mathf.Round(metresAboveGround / TopStep);
            if (!(steps > 0f)) return 0;
            return steps >= 255f ? (byte)255 : (byte)steps;
        }

        internal static float DecodeTop(byte b) => b * TopStep;

        /// <summary>Whether this kind is drawn under the current settings.</summary>
        internal static bool Shown(CoverKind kind, bool foliage, bool structures)
        {
            switch (kind)
            {
                case CoverKind.Foliage: return foliage;
                case CoverKind.Structure:
                case CoverKind.Raised:
                case CoverKind.Trunk:
                case CoverKind.Pole: return structures;
                default: return false;
            }
        }

        /// <summary>
        /// Whether a pole with this top is stamped over a pixel's current cover: over bare ground and raised pieces,
        /// and elsewhere only when at least as tall (so poles under roofs and bridges don't show through them).
        /// </summary>
        internal static bool PoleShowsOver(CoverKind current, byte currentTop, byte poleTop) =>
            current == CoverKind.None || current == CoverKind.Raised || poleTop >= currentTop;

        /// <summary>True once the water has passed the top of the cover.</summary>
        internal static bool Submerged(float ground, byte top, float waterHeight) => ground + DecodeTop(top) < waterHeight;
    }
}
