using System;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The object cut-out and map style composition.</summary>
    internal static partial class Tests
    {
        private static Color32[] One(byte r, byte g, byte b, byte a = 255) => new[] { new Color32(r, g, b, a) };

        private static byte CutAlpha(int delta)
        {
            var into = new Color32[1];
            SceneImage.Cutout(One((byte)(100 + delta), 100, 100), One(100, 100, 100), into);
            return into[0].a;
        }

        private static bool Throws(Action a)
        {
            try { a(); } catch (ArgumentException) { return true; }
            return false;
        }

        private static void SceneImageTests()
        {
            Check(CutAlpha(0) == 0, "cut-out: identical pixels give alpha 0");
            Check(CutAlpha(12) == 0, "cut-out: difference 12 gives alpha 0");
            Check(CutAlpha(13) == 6, "cut-out: difference 13 gives alpha 6");
            Check(CutAlpha(14) == 12, "cut-out: difference 14 gives alpha 12");
            Check(CutAlpha(54) == 252, "cut-out: difference 54 gives alpha 252");
            Check(CutAlpha(55) == 255, "cut-out: difference 55 gives alpha 255");
            Check(CutAlpha(100) == 255, "cut-out: a big difference stays 255");
            {
                var into = new Color32[1];
                SceneImage.Cutout(One(10, 20, 30), One(40, 15, 30), into); // d = 30 + 5 + 0 = 35
                Check(into[0].a == 138, "cut-out: sums the three channel differences (35 -> 138)");
                Check(into[0].r == 10 && into[0].g == 20 && into[0].b == 30, "cut-out: colour is the 'with' pixel");
            }
            Check(Throws(() => SceneImage.Cutout(new Color32[2], new Color32[1], new Color32[2])), "cut-out: unequal lengths throw");
            Check(Throws(() => SceneImage.Cutout(new Color32[1], new Color32[1], new Color32[2])), "cut-out: unequal output length throws");

            var o = new Color32[1];
            SceneImage.ComposeDrawn(One(100, 110, 120), One(200, 200, 200, 0), false, o);
            Check(o[0].r == 100 && o[0].g == 110 && o[0].b == 120 && o[0].a == 255, "drawn: alpha 0 keeps the drawn map exactly");
            SceneImage.ComposeDrawn(One(100, 110, 120), One(200, 50, 10, 255), false, o);
            Check(o[0].r == 200 && o[0].g == 50 && o[0].b == 10 && o[0].a == 255, "drawn: alpha 255 gives the cut-out");
            SceneImage.ComposeDrawn(One(100, 100, 100), One(200, 200, 200, 128), false, o);
            Check(o[0].r == 150 && o[0].a == 255, "drawn: alpha 128 is the rounded blend (150)");
            SceneImage.ComposeDrawn(One(100, 100, 100, 7), One(200, 200, 200, 255), true, o);
            Check(o[0].r == 120 && o[0].g == 120 && o[0].b == 120 && o[0].a == 255, "drawn night: cut-out 200 becomes 120");
            SceneImage.ComposeDrawn(One(100, 100, 100), One(100, 0, 255, 255), true, o);
            Check(o[0].r == 60 && o[0].g == 0 && o[0].b == 153, "drawn night: 100 -> 60, 0 -> 0, 255 -> 153");
            SceneImage.ComposeDrawn(One(100, 100, 100), One(200, 200, 200, 0), true, o);
            Check(o[0].r == 100, "drawn night: the drawn map is not shaded");
            SceneImage.ComposeDrawn(One(100, 100, 100), One(200, 200, 200, 128), true, o);
            Check(o[0].r == 110, "drawn night: alpha 128 blends the shaded cut-out (110)");
            Check(Throws(() => SceneImage.ComposeDrawn(new Color32[1], new Color32[2], false, new Color32[1])), "drawn: unequal lengths throw");
            Check(Throws(() => SceneImage.ComposeDrawn(new Color32[1], new Color32[1], false, new Color32[2])), "drawn: unequal output length throws");

            SceneImage.ComposeSatellite(One(10, 200, 255, 9), null, o);
            Check(o[0].r == 10 && o[0].g == 200 && o[0].b == 255 && o[0].a == 255, "satellite: null shade leaves colour, alpha 255");
            SceneImage.ComposeSatellite(One(10, 200, 255), new byte[] { 128 }, o);
            Check(o[0].r == 5 && o[0].g == 100 && o[0].b == 128 && o[0].a == 255, "satellite: shade 128 halves, rounded (5, 100, 128)");
            SceneImage.ComposeSatellite(One(10, 200, 255), new byte[] { 255 }, o);
            Check(o[0].r == 10 && o[0].g == 200 && o[0].b == 255, "satellite: shade 255 unchanged");
            SceneImage.ComposeSatellite(One(10, 200, 255), new byte[] { 0 }, o);
            Check(o[0].r == 0 && o[0].g == 0 && o[0].b == 0 && o[0].a == 255, "satellite: shade 0 is black");
            Check(Throws(() => SceneImage.ComposeSatellite(new Color32[1], new byte[2], new Color32[1])), "satellite: unequal shade length throws");
            Check(Throws(() => SceneImage.ComposeSatellite(new Color32[1], null, new Color32[2])), "satellite: unequal output length throws");
        }
    }
}
