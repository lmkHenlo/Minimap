using System;
using System.Threading;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// What it takes to show lava (or water) at any level without rendering again: the hole without it, the objects cut
    /// out of that, and its surface alone. Which of them a pixel shows comes from the drawn map's own shoreline, so while
    /// the level moves only the blocks the shoreline crosses are put together again. Never changed once made.
    /// </summary>
    internal sealed class MovingScene
    {
        /// <summary>How alike (sum of channel differences) an object must look in both renders to have been in sight at rest.</summary>
        private const int SameLook = 48;

        internal readonly Color32[] Dry, Objects, Lava;
        /// <summary>The lava is on one of the objects' layers, so the Drawn style shows it as rendered, too.</summary>
        internal readonly bool LavaIsObject;

        internal MovingScene(Color32[] dry, Color32[] objects, Color32[] lava, bool lavaIsObject)
        {
            Dry = dry;
            Objects = objects;
            Lava = lava;
            LavaIsObject = lavaIsObject;
        }

        internal bool Fits(int pixels) => Dry.Length == pixels && Objects.Length == pixels && Lava.Length == pixels;

        /// <summary>
        /// Writes one style's pixels for the level <paramref name="shore"/> was last coloured for: into every block, or only
        /// the marked ones. <paramref name="atRest"/> is the last full render with the lava in place: an object out of
        /// sight in it stays out of sight while the lava is over its ground (null: every object shows).
        /// </summary>
        internal void Compose(MapView view, Color32[] drawn, bool night, Color32[] atRest, MapRaster shore, byte[] edgeShade,
                              bool[] blocks, Color32[] output, Func<bool> cancelled)
        {
            int w = shore.Width, h = shore.Rows, across = MipChain.BlocksAcross(w);
            if (!Fits(w * h) || output.Length != w * h || (view == MapView.Drawn && drawn.Length != w * h) ||
                (atRest != null && atRest.Length != w * h) || (edgeShade != null && edgeShade.Length != w * h))
                throw new ArgumentException("The images must all be the same length.");
            const int size = MipChain.BlockSize;
            for (int by = 0; by * size < h; by++)
            {
                if (cancelled != null && cancelled())
                    return;
                for (int bx = 0; bx < across; bx++)
                {
                    if (blocks != null && !blocks[by * across + bx])
                        continue;
                    int x1 = Math.Min(w, (bx + 1) * size), y1 = Math.Min(h, (by + 1) * size);
                    for (int y = by * size; y < y1; y++)
                    for (int i = y * w + bx * size, end = y * w + x1; i < end; i++)
                    {
                        Color32 dry = Dry[i];
                        bool lava = Lava[i].a > 127 && shore.WetOrOffTerrain(i) &&
                                    !(Objects[i].a > 127 && (atRest == null || Difference(dry, atRest[i]) < SameLook));
                        if (view == MapView.Satellite)
                        {
                            Color32 c = lava ? Lava[i] : dry;
                            int s = edgeShade == null ? 255 : edgeShade[i];
                            output[i] = new Color32((byte)((c.r * s + 127) / 255), (byte)((c.g * s + 127) / 255), (byte)((c.b * s + 127) / 255), 255);
                            continue;
                        }
                        Color32 over = lava ? Lava[i] : Objects[i];
                        if (lava)
                            over.a = LavaIsObject ? (byte)255 : (byte)0;
                        output[i] = SceneImage.Over(drawn[i], over, night);
                    }
                }
            }
        }

        private static int Difference(Color32 a, Color32 b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
    }

    /// <summary>Makes a <see cref="MovingScene"/> from its landed renders on a worker. Never throws to the caller.</summary>
    internal sealed class MovingSceneJob
    {
        private volatile bool _done;

        internal bool Done => _done;
        internal Exception Error { get; private set; }
        /// <summary>Null when it failed or the lava alone came out empty.</summary>
        internal MovingScene Scene { get; private set; }

        internal static MovingSceneJob Start(Color32[] dry, Color32[] without, Color32[] lava, bool lavaIsObject)
        {
            var job = new MovingSceneJob();
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    SceneImage.Cutout(dry, without, without);
                    foreach (Color32 c in lava)
                        if (c.a > 127)
                        {
                            job.Scene = new MovingScene(dry, without, lava, lavaIsObject);
                            break;
                        }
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
    }
}
