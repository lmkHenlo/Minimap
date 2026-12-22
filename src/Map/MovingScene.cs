using System;
using System.Collections.Generic;
using System.Threading;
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

        internal LavaLevels Copy() => new LavaLevels(Main, (float[])Pools.Clone());

        /// <summary>The furthest any of them is from another reading's.</summary>
        internal float Distance(LavaLevels other)
        {
            if (Pools.Length != other.Pools.Length)
                return float.PositiveInfinity;
            float most = Mathf.Abs(Main - other.Main);
            for (int k = 0; k < Pools.Length; k++)
                most = Mathf.Max(most, Mathf.Abs(Pools[k] - other.Pools[k]));
            return most;
        }
    }

    /// <summary>
    /// What it takes to show a hole's lava (or water) at any level without rendering or colouring anything again: the hole
    /// without it and with the lava everywhere, for both styles, and the ground's height. A step from one level to the
    /// next looks only at the 32 px blocks with ground between the two and rewrites only the pixels that turned, so it
    /// takes a few milliseconds on a worker. Never changed once made.
    /// </summary>
    internal sealed class MovingScene
    {
        internal readonly int Width, Rows;
        /// <summary>The render without the lava; its alpha is how much of each pixel is an object.</summary>
        private readonly Color32[] _dry;
        /// <summary>The lava's surface alone; alpha 0 where there is none.</summary>
        private readonly Color32[] _lava;
        /// <summary>Objects that stay in sight when the lava is over their ground (see <see cref="Standing"/>).</summary>
        private readonly bool[] _stands;
        /// <summary>The drawn map with no water and with water everywhere.</summary>
        private readonly Color32[] _drawnDry, _drawnWet;
        /// <summary>The lava is on one of the objects' layers, so the Drawn style shows it as rendered, too.</summary>
        private readonly bool _lavaIsObject;
        private readonly byte[] _layer;
        private readonly float[] _height;
        /// <summary>Which pool each pixel is in (1 = the first), or null for none at all.</summary>
        private readonly byte[] _pool;
        /// <summary>Each block's lowest and highest ground that lava can show on.</summary>
        private readonly float[] _low, _high;

        internal int PoolCount { get; }

        internal MovingScene(int width, int rows, Color32[] dry, bool[] stands, Color32[] lava, bool lavaIsObject, byte[] layer, float[] height,
                             byte[] pool, int poolCount, Color32[] drawnDry, Color32[] drawnWet)
        {
            int n = width * rows;
            if (dry.Length != n || stands.Length != n || lava.Length != n || layer.Length != n || height.Length != n || drawnDry.Length != n || drawnWet.Length != n ||
                (pool != null && pool.Length != n))
                throw new ArgumentException("The images must all be the same length.");
            Width = width;
            Rows = rows;
            PoolCount = poolCount;
            _dry = dry;
            _stands = stands;
            _lava = lava;
            _lavaIsObject = lavaIsObject;
            _layer = layer;
            _height = height;
            _pool = pool;
            _drawnDry = drawnDry;
            _drawnWet = drawnWet;

            int across = MipChain.BlocksAcross(width);
            _low = new float[across * MipChain.BlocksAcross(rows)];
            _high = new float[_low.Length];
            for (int b = 0; b < _low.Length; b++)
            {
                _low[b] = float.MaxValue;
                _high[b] = float.MinValue;
            }
            for (int y = 0; y < rows; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x, b = y / MipChain.BlockSize * across + x / MipChain.BlockSize;
                if (layer[i] == MapRaster.NoTerrain || lava[i].a < 128)
                    continue;
                if (height[i] < _low[b]) _low[b] = height[i];
                if (height[i] > _high[b]) _high[b] = height[i];
            }
        }

        internal bool Fits(int width, int rows) => Width == width && Rows == rows;

        /// <summary>As the game has it: below the main level, or at or below its pool's.</summary>
        private bool Wet(int i, LavaLevels at)
        {
            if (_layer[i] == MapRaster.NoTerrain)
                return true;
            int pool = _pool == null ? 0 : _pool[i];
            return pool == 0 ? _height[i] < at.Main : _height[i] <= at.Pools[pool - 1];
        }

        /// <summary>
        /// Writes one style's picture at <paramref name="to"/>. With <paramref name="from"/>, the output holds the picture at
        /// that level: only pixels that turned are written, and their blocks are returned (null: all was written).
        /// </summary>
        internal bool[] Compose(MapView view, LavaLevels from, LavaLevels to, bool night, byte[] edgeShade,
                                Color32[] output, Func<bool> cancelled)
        {
            int w = Width, h = Rows, n = w * h, across = MipChain.BlocksAcross(w);
            if (output.Length != n || (edgeShade != null && edgeShade.Length != n) ||
                to.Pools.Length < PoolCount)
                throw new ArgumentException("The images must all be the same length.");
            const int size = MipChain.BlockSize;
            bool[] blocks = from == null ? null : new bool[_low.Length];
            for (int by = 0; by * size < h; by++)
            {
                if (cancelled != null && cancelled())
                    return blocks;
                for (int bx = 0; bx < across; bx++)
                {
                    int b = by * across + bx;
                    if (from != null && !Crossed(b, from, to))
                        continue;
                    bool turned = false;
                    int x1 = Math.Min(w, (bx + 1) * size), y1 = Math.Min(h, (by + 1) * size);
                    for (int y = by * size; y < y1; y++)
                    for (int i = y * w + bx * size, end = y * w + x1; i < end; i++)
                    {
                        bool wet = Wet(i, to);
                        if (from != null)
                        {
                            if (wet == Wet(i, from))
                                continue;
                            turned = true;
                        }
                        output[i] = Pixel(view, i, wet, night, edgeShade);
                    }
                    if (turned)
                        blocks[b] = true;
                }
            }
            return blocks;
        }

        private bool Crossed(int b, LavaLevels from, LavaLevels to)
        {
            if (Between(b, from.Main, to.Main))
                return true;
            for (int k = 0; k < PoolCount; k++)
                if (Between(b, from.Pools[k], to.Pools[k]))
                    return true;
            return false;
        }

        private bool Between(int b, float a, float c) => a != c && _low[b] <= Math.Max(a, c) && _high[b] >= Math.Min(a, c);

        private Color32 Pixel(MapView view, int i, bool wet, bool night, byte[] edgeShade)
        {
            Color32 dry = _dry[i];
            bool lava = wet && !_stands[i] && _lava[i].a > 127;
            if (view == MapView.Satellite)
            {
                Color32 c = lava ? _lava[i] : dry;
                int s = edgeShade == null ? 255 : edgeShade[i];
                return new Color32((byte)((c.r * s + 127) / 255), (byte)((c.g * s + 127) / 255), (byte)((c.b * s + 127) / 255), 255);
            }
            Color32 over = lava ? _lava[i] : dry;
            if (lava)
                over.a = _lavaIsObject ? (byte)255 : (byte)0;
            return SceneImage.Over(wet ? _drawnWet[i] : _drawnDry[i], over, night);
        }

        /// <summary>How alike (sum of channel differences) an object must look in both renders to have been in sight at rest.</summary>
        private const int SameLook = 48;

        /// <summary>
        /// Which pixels are objects standing out of the lava: opaque in the render without it (<paramref name="dry"/>'s
        /// alpha) and looking the same in the last one with it (<paramref name="atRest"/>), so in sight there. Patches of
        /// fewer than <paramref name="least"/> pixels are left out: specks where something dark hangs over dark ground.
        /// </summary>
        internal static bool[] Standing(Color32[] dry, Color32[] atRest, int width, int least)
        {
            if (dry.Length != atRest.Length)
                throw new ArgumentException("The images must all be the same length.");
            var stands = new bool[dry.Length];
            for (int i = 0; i < stands.Length; i++)
                stands[i] = dry[i].a > 127 && Difference(dry[i], atRest[i]) < SameLook;
            var seen = new bool[stands.Length];
            var patch = new List<int>();
            for (int start = 0; start < stands.Length; start++)
            {
                if (!stands[start] || seen[start])
                    continue;
                patch.Clear();
                patch.Add(start);
                seen[start] = true;
                for (int p = 0; p < patch.Count; p++)
                {
                    int i = patch[p], x = i % width;
                    if (x > 0) Add(i - 1);
                    if (x + 1 < width) Add(i + 1);
                    if (i >= width) Add(i - width);
                    if (i + width < stands.Length) Add(i + width);
                }
                if (patch.Count < least)
                    foreach (int i in patch)
                        stands[i] = false;
            }
            return stands;

            void Add(int j)
            {
                if (seen[j] || !stands[j]) return;
                seen[j] = true;
                patch.Add(j);
            }
        }

        private static int Difference(Color32 a, Color32 b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
    }

    /// <summary>Makes a <see cref="MovingScene"/> on a worker, from its landed renders and the hole's samples. Never throws to the caller.</summary>
    internal sealed class MovingSceneJob
    {
        /// <summary>The smallest thing (square metres) that stands out of the lava.</summary>
        private const float LeastStanding = 10f;

        private volatile bool _done;

        internal bool Done => _done;
        internal Exception Error { get; private set; }
        /// <summary>Null when it failed or the lava alone came out empty.</summary>
        internal MovingScene Scene { get; private set; }

        /// <param name="without">The render without lava or objects; overwritten.</param>
        /// <param name="atRest">The hole's render with the lava in place (only read).</param>
        /// <param name="ground">The hole's raster: only its samples are read, which never change.</param>
        /// <param name="style">The drawn map's look; its water levels are not used.</param>
        internal static MovingSceneJob Start(Color32[] dry, Color32[] without, Color32[] atRest, Color32[] lava, bool lavaIsObject, MapRaster ground, MapStyle style,
                                             IReadOnlyList<IReadOnlyList<Vector2>> polygons)
        {
            var job = new MovingSceneJob();
            WaterPool[] pools = null;
            Vector2[][] outline = null;
            try
            {
                // Copied here: the hole's own lists are refilled on the main thread.
                pools = style.Pools == null ? new WaterPool[0] : new List<WaterPool>(style.Pools).ToArray();
                outline = new Vector2[polygons?.Count ?? 0][];
                for (int k = 0; k < outline.Length; k++)
                    outline[k] = new List<Vector2>(polygons[k]).ToArray();
            }
            catch (Exception e)
            {
                job.Error = e;
                job._done = true;
                return job;
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    job.Scene = Make(dry, without, atRest, lava, lavaIsObject, ground, style, pools, outline);
                }
                catch (Exception e)
                {
                    job.Error = e;
                }
                finally
                {
                    job._done = true;
                }
            });
            return job;
        }

        private static MovingScene Make(Color32[] dry, Color32[] without, Color32[] atRest, Color32[] lava, bool lavaIsObject, MapRaster ground, MapStyle style,
                                        WaterPool[] pools, Vector2[][] outline)
        {
            if (!Array.Exists(lava, c => c.a > 127))
                return null;
            SceneImage.Cutout(dry, without, without); // the colours stay those of the render: only the alpha is new

            int w = ground.Width, h = ground.Rows;
            bool[] stands = MovingScene.Standing(without, atRest, w, Mathf.CeilToInt(LeastStanding / (ground.MetresPerPixel * ground.MetresPerPixel)));
            byte[] pool = null;
            if (pools.Length > 0)
            {
                if (pools.Length > 254)
                    throw new InvalidOperationException("too many separate pools");
                pool = new byte[w * h];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    Vector2 c = ground.PixelCentreWorld(x, y);
                    var p = new Vector3(c.x, ground.Height[y * w + x], c.y);
                    for (int k = 0; k < pools.Length; k++)
                        if (pools[k].Contains(p))
                        {
                            pool[y * w + x] = (byte)(k + 1);
                            break;
                        }
                }
            }

            // The drawn map at both ends, on a raster of its own over the same samples. Its trees and structures (off by
            // default) are copied, since colouring tidies them.
            bool cover = ground.HasCover && (style.Foliage || style.Structures);
            var own = new MapRaster(w, h, ground.MetresPerPixel, ground.OriginWorld, ground.Layer, ground.Height,
                                    cover ? (byte[])ground.Cover.Clone() : null, cover ? (byte[])ground.CoverTop.Clone() : null);
            style.Pools = null;
            return new MovingScene(w, h, without, stands, lava, lavaIsObject, ground.Layer, ground.Height, pool, pools.Length,
                                   Drawn(own, style, outline, -1e6f), Drawn(own, style, outline, 1e6f));
        }

        private static Color32[] Drawn(MapRaster raster, MapStyle style, Vector2[][] outline, float level)
        {
            style.WaterHeight = level;
            var output = new Color32[raster.Width * raster.Rows];
            raster.ClearBoundary();
            foreach (Vector2[] polygon in outline)
                raster.DrawBoundary(polygon);
            foreach (bool _ in raster.ComposeSteps(style, output, 64)) { }
            return output;
        }
    }
}
