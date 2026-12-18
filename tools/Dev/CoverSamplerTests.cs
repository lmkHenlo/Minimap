using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The cover sampler's engine-free parts: which colliders are thin poles, and writing one pixel's cover.</summary>
    internal static partial class Tests
    {
        private static void CoverSamplerTests()
        {
            Check(CoverSampler.IsPole(new Vector3(0.3f, 6f, 0.3f), 0.5f) && !CoverSampler.IsPole(new Vector3(3f, 6f, 0.3f), 0.5f), "thin in both directions is a pole");
            Check(CoverSampler.IsPole(new Vector3(0.9f, 6f, 0.9f), 0.5f) && !CoverSampler.IsPole(new Vector3(1.1f, 6f, 0.9f), 0.5f), "under two pixels wide");

            // Trunks are never enlarged: only one whose radius is at least a pixel is stamped (a stamp is never under one).
            Check(CoverSampler.StampsTrunk(0.5f, 0.5f) && CoverSampler.StampsTrunk(0.6f, 0.5f) && !CoverSampler.StampsTrunk(0.3f, 0.5f),
                "a trunk is stamped only from a radius of one pixel (0.6 px no, 1.0 px yes)");
            Check(CoverSampler.StampsTrunk(0.3f, 0.25f) && !CoverSampler.StampsTrunk(0.3f, 1f), "a trunk shows on a fine map, not a coarse one");

            // SetCover writes one pixel and, like StampCover, makes the shown picture out of date.
            MapRaster r = Flat(16, 16, TerrainLayer.Fairway);
            Check(!r.HasCover, "no cover before SetCover");
            r.SetCover(5 * 16 + 7, CoverKind.Structure, 12);
            int marked = 0;
            for (int i = 0; i < r.Cover.Length; i++)
                if (r.Cover[i] != 0) marked++;
            Check(r.HasCover && marked == 1 && r.Cover[5 * 16 + 7] == (byte)CoverKind.Structure && r.CoverTop[5 * 16 + 7] == 12,
                $"SetCover makes the cover arrays and writes only its pixel ({marked})");

            MapStyle style = CoverStyle(water: 3f);
            Color32[] shown = Compose(r, style);
            Check(r.CanRecolourInPlace(style, shown), "freshly composed: can recolour in place");
            r.SetCover(0, CoverKind.Foliage, 20);
            Check(!r.CanRecolourInPlace(style, shown), "SetCover: the picture no longer matches, so the next drawing is in full");
            r.SetCover(0, CoverKind.None, 0);
            Check(r.Cover[0] == 0 && r.CoverTop[0] == 0, "SetCover can clear a pixel");
        }
    }
}
