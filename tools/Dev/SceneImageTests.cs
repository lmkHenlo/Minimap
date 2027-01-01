using System;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>The object cut-out and map style composition.</summary>
    internal static partial class Tests
    {
        private static BigArray<Color32> One(byte r, byte g, byte b, byte a = 255) => new[] { new Color32(r, g, b, a) };

        private static byte CutAlpha(int delta)
        {
            BigArray<Color32> into = new Color32[1];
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
                BigArray<Color32> into = new Color32[1];
                SceneImage.Cutout(One(10, 20, 30), One(40, 15, 30), into); // d = 30 + 5 + 0 = 35
                Check(into[0].a == 138, "cut-out: sums the three channel differences (35 -> 138)");
                Check(into[0].r == 10 && into[0].g == 20 && into[0].b == 30, "cut-out: colour is the 'with' pixel");
            }
            Check(Throws(() => SceneImage.Cutout(new Color32[2], new Color32[1], new Color32[2])), "cut-out: unequal lengths throw");
            Check(Throws(() => SceneImage.Cutout(new Color32[1], new Color32[1], new Color32[2])), "cut-out: unequal output length throws");

            BigArray<Color32> o = new Color32[1];
            SceneImage.ComposeDrawn(One(100, 110, 120), One(200, 200, 200, 0), false, o);
            Check(o[0].r == 100 && o[0].g == 110 && o[0].b == 120 && o[0].a == 255, "drawn: no object and no shade keeps the drawn map exactly");
            SceneImage.ComposeDrawn(One(100, 110, 120), One(200, 50, 10, 255), false, o);
            Check(o[0].r == 200 && o[0].g == 50 && o[0].b == 10 && o[0].a == 255, "drawn: an object is the render's own colour");
            SceneImage.ComposeDrawn(One(100, 200, 40, 7), One(200, 50, 10, 64), false, o);
            Check(o[0].r == 50 && o[0].g == 100 && o[0].b == 20 && o[0].a == 255, "drawn: a shadow darkens the drawn map, whatever colour the render has there");
            SceneImage.ComposeDrawn(One(100, 100, 100, 7), One(200, 200, 200, 255), true, o);
            Check(o[0].r == 120 && o[0].g == 120 && o[0].b == 120 && o[0].a == 255, "drawn: night darkens objects to 0.6");
            SceneImage.ComposeDrawn(One(100, 100, 100), One(200, 200, 200, 64), true, o);
            Check(o[0].r == 50, "drawn: a shadow on a night hole is as dark as by day");
            SeparateTests();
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

        private static readonly Color32 Bare = SceneImage.Nothing;

        /// <summary>Renders of a small scene: an object (same colour as the ground, or not), one under the ground, shadows and ripples.</summary>
        private static void SeparateTests()
        {
            const int w = 32, n = w * w;
            Color32 sand = new Color32(240, 170, 100, 255), rock = new Color32(238, 168, 101, 255), dark = new Color32(120, 85, 50, 255);
            BigArray<Color32> flat = Fill(n, sand), flatGround = Fill(n, sand), objects = Fill(n, Bare), lit = Fill(n, sand), litGround = Fill(n, sand);
            void Each(int x0, int y0, int x1, int y1, System.Action<int> put)
            {
                for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++) put(y * w + x);
            }
            Each(4, 4, 10, 10, i => { flat[i] = objects[i] = lit[i] = rock; });              // almost the sand's own colour
            Each(6, 6, 8, 8, i => flatGround[i] = litGround[i] = rock);                       // and here exactly the ground's
            Each(10, 4, 16, 10, i => lit[i] = dark);                                          // its shadow
            Each(20, 4, 26, 10, i => objects[i] = new Color32(90, 80, 70, 255));              // another, under the sand
            Each(20, 20, 30, 21, i => lit[i] = dark);                                         // a ripple one pixel wide
            Each(4, 20, 12, 28, i => { flat[i] = objects[i] = rock; lit[i] = dark; });        // in the shadow of a cliff
            Each(20, 12, 26, 17, i => lit[i] = dark);                                         // a scrap of shade away from everything
            Each(27, 12, 32, 17, i => lit[i] = dark);                                         // and one that may go on past the picture
            BigArray<Color32> made = SceneImage.Separate(flat, flatGround, objects, lit, litGround, n, w, 2, 35);
            Check(ReferenceEquals(made, lit), "separate: into the lit render");
            bool rocks = true, shadow = true, buried = true, ripple = true, shaded = true;
            Each(4, 4, 10, 10, i => rocks &= SceneImage.IsObject(made[i]));
            Each(10, 4, 16, 10, i => shadow &= made[i].a == 64 && made[i].Equals(new Color32(dark.r, dark.g, dark.b, 64)));
            Each(20, 4, 26, 10, i => buried &= made[i].a == 0);
            Each(20, 20, 30, 21, i => ripple &= made[i].a == 0);
            Each(4, 20, 12, 28, i => shaded &= SceneImage.IsObject(made[i]));
            Check(rocks, "separate: an object the colour of the ground is whole");
            Check(shadow, "separate: its shadow is how dark the ground gets, right up to it");
            Check(buried, "separate: one under the ground doesn't show");
            Check(ripple, "separate: a thin ripple is no shadow");
            Check(made[14 * w + 22].a == 0, "separate: a loose scrap of shade is left out");
            Check(made[14 * w + 29].a == 64, "separate: one at the picture's edge isn't");
            Check(shaded, "separate: an object in a cliff's shadow is whole too");

            // Under a roof there are no shadows, and only the picture's first part may be in use.
            BigArray<Color32> under = Fill(n + 7, sand), ground = Fill(n + 7, sand), alone = Fill(n + 7, Bare);
            under[5] = alone[5] = rock;
            made = SceneImage.Separate(under, ground, alone, null, null, n, w, 2, 0);
            Check(ReferenceEquals(made, under) && SceneImage.IsObject(made[5]) && made[6].a == 0 && made[n].a == 255, "separate: without shadows, in place");
            Check(Throws(() => SceneImage.Separate(under, ground, new Color32[4], null, null, n, w, 2, 0)), "separate: short pictures throw");

            static BigArray<Color32> Fill(int count, Color32 c)
            {
                BigArray<Color32> a = new Color32[count];
                for (int i = 0; i < count; i++) a[i] = c;
                return a;
            }
        }
    }
}
