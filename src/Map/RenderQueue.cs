using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// One overhead render of a world rect: the scenery with and without the trees and structures, read back as two
    /// pictures of exactly Width × Height (row 0 at the south edge). Done when both have arrived; Failed when they
    /// never will (replaced, cleared, stale or the render failed), and then both layers are null.
    /// </summary>
    internal sealed class RenderPair
    {
        internal readonly Rect World;
        internal readonly int Width, Height, Generation;
        /// <summary>The water or lava level the render shows; a newer level replaces a queued render of the same rect.</summary>
        internal readonly int WaterKey;
        internal volatile bool Done, Failed;
        internal Color32[] With, Without;
        /// <summary>Asked for without the rising and falling lava (or water), which then comes alone in <see cref="Lava"/>.</summary>
        internal readonly bool Dry;
        /// <summary>A <see cref="Dry"/> pair that doesn't need the lava itself (detail tiles).</summary>
        internal readonly bool SkipLava;
        /// <summary>For a <see cref="Dry"/> pair: the lava's surface alone, seen through everything; alpha 0 where there is none.</summary>
        internal Color32[] Lava;
        /// <summary>Parts of this pair still to land and be put together (see <see cref="SceneRender"/>).</summary>
        internal int PartsLeft;
        /// <summary>Main-thread time spent copying the layers out of their readbacks (ms), for the render time log line.</summary>
        internal double ReadbackMs { get; private set; }

        internal RenderPair(Rect world, int width, int height, int generation, int waterKey, bool dry = false, bool skipLava = false)
        {
            Dry = dry;
            SkipLava = skipLava;
            World = world;
            Width = width;
            Height = height;
            Generation = generation;
            WaterKey = waterKey;
        }

        /// <summary>Why it failed, where that is worth telling; null otherwise.</summary>
        internal string Why { get; private set; }
        /// <summary>What to do with the parts that landed before the first one.</summary>
        private List<System.Action> _early;

        /// <summary>The first part has landed: its pictures are the pair's, and the parts that came before it can go into them. Main thread.</summary>
        internal void SetFirst(Color32[] with, Color32[] without)
        {
            if (Failed)
                return;
            With = with;
            Without = without;
            List<System.Action> early = _early;
            _early = null;
            if (early != null)
                foreach (System.Action put in early)
                    put();
        }

        /// <summary>
        /// Does this with the pair's pictures now, or as soon as the first part has landed. Parts are asked for in order but
        /// can land in any: a small one is read back before a big one asked for a frame earlier. Main thread.
        /// </summary>
        internal void OnceFirstLanded(System.Action put)
        {
            if (Failed)
                return;
            if (With != null && Without != null)
                put();
            else
                (_early ??= new List<System.Action>()).Add(put);
        }

        /// <summary>Gives up on the render: it will never be done, and any layer already read is dropped.</summary>
        internal void Fail(string why = null)
        {
            Why ??= why;
            _early = null;
            Failed = true;
            Done = false;
            With = null;
            Without = null;
            Lava = null;
        }

        internal void AddReadbackMs(double ms) => ReadbackMs += ms;

        internal bool SameView(RenderPair other) =>
            Dry == other.Dry && World == other.World && Width == other.Width && Height == other.Height;
    }

    /// <summary>
    /// Renders waiting their turn, first in first out. A new request for a queued rect and size takes the queued one's
    /// place (the newest water level wins); a request identical to a queued one gives the queued one back.
    /// </summary>
    internal sealed class RenderQueue
    {
        private readonly List<RenderPair> _pairs = new List<RenderPair>();

        internal int Count => _pairs.Count;

        /// <summary>
        /// Queues the render, or returns the identical queued one; replaced requests are marked failed. A queued one
        /// already failed (abandoned by whoever asked for it) is replaced, never handed out again.
        /// </summary>
        internal RenderPair Add(RenderPair pair)
        {
            for (int i = 0; i < _pairs.Count; i++)
            {
                RenderPair queued = _pairs[i];
                if (!queued.SameView(pair))
                    continue;
                if (!queued.Failed && queued.WaterKey == pair.WaterKey && queued.Generation == pair.Generation)
                    return queued;
                queued.Fail();
                _pairs[i] = pair;
                return pair;
            }
            _pairs.Add(pair);
            return pair;
        }

        /// <summary>The next render to do for this generation, or null; earlier generations' requests are failed and dropped.</summary>
        internal RenderPair Next(int generation)
        {
            while (_pairs.Count > 0)
            {
                RenderPair pair = _pairs[0];
                _pairs.RemoveAt(0);
                if (pair.Generation == generation && !pair.Failed)
                    return pair;
                pair.Fail();
            }
            return null;
        }

        /// <summary>Drops every waiting request (marked failed), on hole change.</summary>
        internal void Clear()
        {
            foreach (RenderPair pair in _pairs)
                pair.Fail();
            _pairs.Clear();
        }
    }
}
