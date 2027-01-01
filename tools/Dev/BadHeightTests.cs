using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>
    /// The game can return a height that is not a number for a few points (seen on Seaside Cliff, by the green):
    /// hill shading around each one came out pure black, a hollow diamond per bad point.
    /// </summary>
    internal static partial class Tests
    {
        private static void BadHeightTests()
        {
            var style = Plain;
            style.Hillshade = true;
            foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                MapRaster r = Flat(24, 24, TerrainLayer.Fairway);
                r.Height[12 * 24 + 12] = bad;
                r.Height[5 * 24 + 7] = bad;
                BigArray<Color32> img = Compose(r, style);
                int black = 0;
                foreach (Color32 c in img.Span)
                    if (Brightness(c) == 0)
                        black++;
                Check(black == 0, $"a height of {bad} leaves no black pixels around it ({black} black)");
                Check(Same(img[12 * 24 + 13], img[0]), $"the ground next to a {bad} height is drawn like the rest");
            }
        }
    }
}
