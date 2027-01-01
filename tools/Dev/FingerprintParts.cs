using UnityEngine;

namespace Minimap.Dev
{
    internal static partial class Tests
    {
        private static BigArray<Color32> NewPicture(int n) => new Color32[n];

        private static void BigOrNot(string at, int w, int h, BigArray<Color32> made, BigArray<Color32> lit, BigArray<Color32> ground)
        {
            int n = w * h;
            var output = NewPicture(n);
            foreach (bool night in new[] { false, true })
            {
                SceneImage.ComposeDrawn(ground, made, night, output);
                Print(at + "drawn " + night, n, i => Bits(output[i]));
            }
            var shade = new byte[n];
            for (int i = 0; i < n; i++) shade[i] = (byte)(i * 31 % 256);
            SceneImage.ComposeSatellite(lit, shade, output);
            Print(at + "satellite", n, i => Bits(output[i]));
            SceneImage.ComposeSatellite(lit, null, output);
            Print(at + "satellite, no shade", n, i => Bits(output[i]));
            SceneImage.Cutout(lit, ground, output);
            Print(at + "cut out", n, i => Bits(output[i]));
            var lava = NewPicture(n);
            for (int i = 0; i < n; i++) lava[i] = new Color32(250, 120, (byte)(i % 9), (byte)(i % w > w / 3 && i % 41 > 3 ? 255 : i % w > w / 3 ? 90 : 0));
            var under = new bool[n];
            for (int i = 0; i < n; i++) under[i] = i / w % 50 < 30;
            var stands = LavaPicture.Standing(lit, output, under, w, 30, 5);
            Print(at + "standing", n, i => stands[i] ? 1u : 0u);
            var over = NewPicture(n);
            LavaPicture.Satellite(lit, stands, lava, shade, output, over);
            Print(at + "lava satellite", n, i => Bits(output[i]) * 31 + Bits(over[i]));
            foreach (bool isObject in new[] { false, true })
            {
                LavaPicture.Drawn(ground, lit, made, stands, lava, isObject, !isObject, output, over);
                Print(at + "lava drawn " + isObject, n, i => Bits(output[i]) * 31 + Bits(over[i]));
            }
        }

        private static BigArray<Color32>[] MadeUpOver(int count, int w, int h)
        {
            var over = new BigArray<Color32>[count];
            for (int k = 0; k < count; k++)
            {
                int kk = k;
                over[k] = MadeUpPicture(w, h, 5 + k, (x, y) => (x + kk * 20) % 190 < 90 && y % 210 < 170 && !(x % 37 == 3) ? (Color32?)null : SceneImage.Nothing);
            }
            return over;
        }

        private static void PrintBlend(string what, RoofMap map, int size)
        {
            int w = size * 2, h = size * 2;
            var world = new Rect(0, 0, size, size);
            var into = MadeUpPicture(w, h, 3);
            foreach (int k in map.UsedIn(world))
            {
                RectInt area = map.PixelArea(k, world, w, h);
                var part = MadeUpPicture(area.width, area.height, 9 + k, (x, y) => (x + y) % 23 == 0 ? SceneImage.Nothing : (Color32?)null);
                map.Blend(k, world, w, h, area, part, into);
            }
            Print(what + " blended", into.Length, i => Bits(into[i]));
        }
    }
}
