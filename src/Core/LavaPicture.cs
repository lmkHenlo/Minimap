using System;
using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>The heights of a hole's lava or water: the main one and each separate pool's.</summary>
    internal sealed class LavaLevels
    {
        internal float Main;
        internal readonly float[] Pools;

        internal LavaLevels(float main, params float[] pools)
        {
            Main = main;
            Pools = pools;
        }

        /// <summary>The furthest any pool is from another reading's; infinite when pools came or went.</summary>
        internal float PoolDistance(LavaLevels other)
        {
            if (Pools.Length != other.Pools.Length)
                return float.PositiveInfinity;
            float most = 0f;
            for (int k = 0; k < Pools.Length; k++)
                most = Mathf.Max(most, Mathf.Abs(Pools[k] - other.Pools[k]));
            return most;
        }
    }

    /// <summary>
    /// The two pictures a map with moving lava is drawn from: the map without lava, and the lava over it (see-through
    /// where it never shows). Which shows at a pixel is decided on the GPU, every frame, from the ground's height.
    /// </summary>
    internal static class LavaPicture
    {
        /// <summary>Levels under and over everything: a map drawn at the first has no lava or water, at the second it is everywhere.</summary>
        internal const float Below = -1e6f, Above = 1e6f;

        /// <summary>The style with the main level and every separate pool at one height (each pool keeps its own kind, and so its colour).</summary>
        internal static MapStyle AtLevel(MapStyle style, float level)
        {
            style.WaterHeight = level;
            var pools = new WaterPool[style.Pools?.Count ?? 0];
            for (int k = 0; k < pools.Length; k++)
                pools[k] = style.Pools[k].At(level);
            style.Pools = pools;
            return style;
        }

        /// <summary>Satellite: the render without lava, and the lava's own surface except where something stands out of it.</summary>
        internal static void Satellite(BigArray<Color32> dry, BigArray<bool> stands, BigArray<Color32> lava, BigArray<byte> edgeShade, BigArray<Color32> ground, BigArray<Color32> over)
        {
            Check(dry.Length, stands.Length, lava.Length, edgeShade?.Length ?? dry.Length, ground.Length, over.Length);
            for (int i = 0; i < dry.Length; i++)
            {
                int s = edgeShade == null ? 255 : edgeShade[i];
                ground[i] = Shade(dry[i], s, 255);
                // Where it never shows, still its own colour: the smaller levels mix neighbours.
                over[i] = Shade(lava[i].a > 127 ? lava[i] : dry[i], s, (byte)(lava[i].a > 127 && !stands[i] ? 255 : 0));
            }
        }

        /// <summary>
        /// Drawn: the drawn map without water and with water everywhere, each with the rendered objects over it, but not
        /// those under the lava. The lava is the rendered one when it is itself on one of the objects' layers.
        /// </summary>
        internal static void Drawn(BigArray<Color32> drawnDry, BigArray<Color32> drawnWet, BigArray<Color32> dry, BigArray<bool> stands, BigArray<Color32> lava, bool lavaIsObject,
                                   bool night, BigArray<Color32> ground, BigArray<Color32> over)
        {
            Check(drawnDry.Length, drawnWet.Length, dry.Length, stands.Length, lava.Length, ground.Length, over.Length);
            for (int i = 0; i < dry.Length; i++)
            {
                ground[i] = SceneImage.Over(drawnDry[i], dry[i], night);
                Color32 top = dry[i];
                if (!stands[i] && lava[i].a > 127)
                {
                    top = lava[i];
                    top.a = lavaIsObject ? (byte)255 : (byte)0;
                }
                over[i] = SceneImage.Over(drawnWet[i], top, night);
            }
        }

        private const byte Open = 255, Covered = 192;

        /// <summary>
        /// Puts what stands out of the lava into the lava's own alpha, so that one picture holds both (and can be saved):
        /// lava, lava with something standing out of it, or nothing, which then has no colour either.
        /// </summary>
        internal static void Pack(BigArray<Color32> lava, BigArray<bool> stands)
        {
            Check(lava.Length, stands.Length);
            for (int i = 0; i < lava.Length; i++)
                if (lava[i].a <= 127)
                    lava[i] = default;
                else
                    lava[i].a = stands[i] ? Covered : Open;
        }

        /// <summary>What stands out of the lava, where there is any, from a picture made by <see cref="Pack"/>.</summary>
        internal static BigArray<bool> Unpack(BigArray<Color32> lava)
        {
            var stands = BigArray<bool>.Unset(lava.Length);
            for (int i = 0; i < stands.Length; i++)
                stands[i] = lava[i].a == Covered;
            return stands;
        }

        private static void Check(params int[] lengths)
        {
            foreach (int n in lengths)
                if (n != lengths[0])
                    throw new ArgumentException("The images must all be the same length.");
        }

        private static Color32 Shade(Color32 c, int s, byte alpha) =>
            new Color32((byte)((c.r * s + 127) / 255), (byte)((c.g * s + 127) / 255), (byte)((c.b * s + 127) / 255), alpha);

        /// <summary>How alike (sum of channel differences) an object must look in both renders to have been in sight at rest.</summary>
        private const int SameLook = 48;

        /// <summary>
        /// Which pixels stand out of the lava, from the render without it (<paramref name="dry"/>, whose alpha says what is
        /// an object) and the last one with it (<paramref name="atRest"/>). Where the ground is well under
        /// that one's level (<paramref name="under"/>), lava should have been seen: a pixel that looks the same in both has
        /// something over it. Elsewhere it takes an object that looks the same in both. Patches of fewer than
        /// <paramref name="least"/> pixels are left out (specks where something dark hangs over dark ground), unless
        /// <paramref name="leastSure"/> of them are of the first kind.
        /// </summary>
        internal static BigArray<bool> Standing(BigArray<Color32> dry, BigArray<Color32> atRest, BigArray<bool> under, int width, int least, int leastSure)
        {
            Check(dry.Length, atRest.Length, under?.Length ?? dry.Length);
            var stands = BigArray<bool>.Unset(dry.Length);
            for (int i = 0; i < stands.Length; i++)
                stands[i] = ((under != null && under[i]) || SceneImage.IsObject(dry[i])) && Difference(dry[i], atRest[i]) < SameLook;
            using var seen = new BigArray<bool>(stands.Length);
            using var open = new BigList<int>();
            using var small = new BigList<int>(); // the patch so far, while it may still prove too small
            for (int start = 0; start < stands.Length; start++)
            {
                if (!stands[start] || seen[start])
                    continue;
                int count = 0, sure = 0;
                small.Clear();
                Add(start);
                while (open.Count > 0)
                {
                    int i = open.Pop(), x = i % width;
                    if (under != null && under[i])
                        sure++;
                    if (++count < least)
                        small.Add(i);
                    if (x > 0) Add(i - 1);
                    if (x + 1 < width) Add(i + 1);
                    if (i >= width) Add(i - width);
                    if (i + width < stands.Length) Add(i + width);
                }
                if (count < least && sure < leastSure)
                    for (int k = 0; k < small.Count; k++)
                        stands[small[k]] = false;
            }
            return stands;

            void Add(int j)
            {
                if (seen[j] || !stands[j]) return;
                seen[j] = true;
                open.Add(j);
            }
        }

        private static int Difference(Color32 a, Color32 b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
    }

    /// <summary>Heights of a hole's ground on a grid of square cells; negative infinity where there is none.</summary>
    internal sealed class GroundGrid
    {
        internal readonly Vector2 Origin;
        internal readonly float Cell;
        internal readonly int Columns, Rows;
        internal readonly BigArray<float> Height;

        internal GroundGrid(Vector2 origin, float cell, int columns, int rows, BigArray<float> height)
        {
            if (height.Length != columns * rows)
                throw new ArgumentException("One height per cell.");
            Origin = origin;
            Cell = cell;
            Columns = columns;
            Rows = rows;
            Height = height;
        }

        /// <summary>Which pixels of a picture of <paramref name="world"/> have their ground below a level (none known counts as below).</summary>
        internal BigArray<bool> Under(float level, Rect world, int width, int height)
        {
            var under = BigArray<bool>.Unset(width * height);
            for (int y = 0; y < height; y++)
            {
                int row = Mathf.Clamp(Mathf.FloorToInt((world.yMin + (y + 0.5f) * world.height / height - Origin.y) / Cell), 0, Rows - 1) * Columns;
                for (int x = 0; x < width; x++)
                    under[y * width + x] = Height[row + Mathf.Clamp(Mathf.FloorToInt((world.xMin + (x + 0.5f) * world.width / width - Origin.x) / Cell), 0, Columns - 1)] < level;
            }
            return under;
        }

        /// <summary>Cells made from a map's samples are at least this wide (metres): the shore looks no better finer, and it all goes to the GPU in one frame.</summary>
        private const float LeastCell = 0.75f;

        /// <summary>From the drawn map's samples, at half their detail or less (each cell the average of its pixels with ground): only read.</summary>
        internal static GroundGrid From(MapRaster raster)
        {
            int step = Math.Max(2, Mathf.CeilToInt(LeastCell / raster.MetresPerPixel - 0.01f));
            int w = raster.Width, h = raster.Rows, columns = (w + step - 1) / step, rows = (h + step - 1) / step;
            BigArray<byte> layer = raster.Layer;
            BigArray<float> height = raster.Height;
            var cells = BigArray<float>.Unset(columns * rows);
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < columns; x++)
            {
                float sum = 0f;
                int n = 0;
                for (int yy = y * step; yy < Math.Min(h, (y + 1) * step); yy++)
                for (int xx = x * step; xx < Math.Min(w, (x + 1) * step); xx++)
                    if (layer[yy * w + xx] != MapRaster.NoTerrain)
                    {
                        sum += height[yy * w + xx];
                        n++;
                    }
                cells[y * columns + x] = n == 0 ? float.NegativeInfinity : sum / n;
            }
            return new GroundGrid(raster.OriginWorld, raster.MetresPerPixel * step, columns, rows, cells);
        }
    }

    /// <summary>
    /// How far below a reference level each spot's ground is, as a texture's alpha (half floats, every level): the lava
    /// shows where that plus (level - reference) is above zero, so a new level is one number for the GPU.
    /// </summary>
    internal sealed class LavaDepth
    {
        /// <summary>Stands for "always" (no ground) and "never" (a pool that is dry there).</summary>
        internal const float Always = 1000f;

        internal readonly int Width, Height;
        internal readonly Rect World;
        internal readonly float Reference;
        /// <summary>Each mip level's texels, four half floats each (only the last is used: see <see cref="Texel"/>).</summary>
        internal readonly BigArray<ulong>[] Levels;
        /// <summary>All but the first of them.</summary>
        internal BigArray<ulong>[] Smaller => new ArraySegment<BigArray<ulong>>(Levels, 1, Levels.Length - 1).ToArray();

        private LavaDepth(int width, int height, Rect world, float reference, BigArray<ulong>[] levels)
        {
            Width = width;
            Height = height;
            World = world;
            Reference = reference;
            Levels = levels;
        }

        /// <param name="pools">Separate pools, which keep their own level: their spots are fixed at it.</param>
        internal static LavaDepth Make(GroundGrid ground, float reference, IReadOnlyList<WaterPool> pools)
        {
            int w = ground.Columns, h = ground.Rows;
            var depth = BigArray<float>.Unset(w * h);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float g = ground.Height[y * w + x];
                float d = !Known(g) ? Always : Mathf.Clamp(reference - g, -Always, Always);
                if (pools != null && Known(g))
                {
                    var p = new Vector3(ground.Origin.x + (x + 0.5f) * ground.Cell, g, ground.Origin.y + (y + 0.5f) * ground.Cell);
                    for (int k = 0; k < pools.Count; k++)
                        if (pools[k].Contains(p))
                        {
                            d = g <= pools[k].Height ? Always : -Always;
                            break;
                        }
                }
                depth[y * w + x] = d;
            }

            var levels = new List<BigArray<ulong>>();
            int lw = w, lh = h;
            while (true)
            {
                BigArray<ulong> texels = BigArray<ulong>.Unset(lw * lh);
                for (int i = 0; i < lw * lh; i++)
                    texels[i] = Texel(depth[i]);
                levels.Add(texels);
                if (lw == 1 && lh == 1)
                {
                    depth.Dispose();
                    break;
                }
                int nw = Math.Max(1, lw >> 1), nh = Math.Max(1, lh >> 1);
                var next = BigArray<float>.Unset(nw * nh);
                for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                {
                    int x0 = Math.Min(x * 2, lw - 1), x1 = Math.Min(x * 2 + 1, lw - 1), y0 = Math.Min(y * 2, lh - 1), y1 = Math.Min(y * 2 + 1, lh - 1);
                    next[y * nw + x] = (depth[y0 * lw + x0] + depth[y0 * lw + x1] + depth[y1 * lw + x0] + depth[y1 * lw + x1]) * 0.25f;
                }
                depth.Dispose();
                depth = next;
                lw = nw;
                lh = nh;
            }
            var world = new Rect(ground.Origin.x, ground.Origin.y, w * ground.Cell, h * ground.Cell);
            return new LavaDepth(w, h, world, reference, levels.ToArray());
        }

        /// <summary>A depth as the last of a texel's four half floats, and back.</summary>
        internal static ulong Texel(float depth) => (ulong)ToHalf(depth) << 48;
        internal static float DepthOf(ulong texel) => FromHalf((ushort)(texel >> 48));

        private static bool Known(float height) => !float.IsNaN(height) && !float.IsInfinity(height);

        /// <summary>A number of at most a few thousand as a half float (rounded to the nearest; tiny ones become zero).</summary>
        internal static ushort ToHalf(float value)
        {
            int bits = BitConverter.SingleToInt32Bits(value);
            int sign = (bits >> 16) & 0x8000, exponent = ((bits >> 23) & 0xff) - 127 + 15, mantissa = bits & 0x7fffff;
            if (exponent <= 0)
                return (ushort)sign;
            if (exponent >= 31)
                return (ushort)(sign | 0x7bff);
            int half = (exponent << 10) | (mantissa >> 13);
            if ((mantissa & 0x1000) != 0)
                half++; // may carry into the exponent, which is right
            return (ushort)(sign | half);
        }

        /// <summary>The other way, for tests.</summary>
        internal static float FromHalf(ushort half)
        {
            int exponent = (half >> 10) & 31, mantissa = half & 0x3ff;
            float v = exponent == 0 ? mantissa * Mathf.Pow(2f, -24f) : (1f + mantissa / 1024f) * Mathf.Pow(2f, exponent - 15);
            return (half & 0x8000) != 0 ? -v : v;
        }
    }
}
