using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>What a finished piece of a render is: all of it, a part under some roofs to put into that, or the lava alone.</summary>
    internal enum RenderPiece { Whole, UnderRoof, Lava }

    /// <summary>
    /// One overhead view of a world rect, exactly Width × Height (row 0 at the south edge): its colours, and by its alpha
    /// what is an object and what is shaded (<see cref="SceneImage"/>). Done when all its pieces are put together; Failed
    /// when they never will be (replaced, cleared, stale or the render failed), and then there is no picture.
    /// </summary>
    internal sealed class RenderPair
    {
        internal readonly Rect World;
        internal readonly int Width, Height, Generation;
        /// <summary>The water or lava level the render was asked for; a newer level replaces a queued render of the same rect.</summary>
        internal readonly int WaterKey;
        /// <summary>The level it shows: the one when its first render was made, which can be seconds later.</summary>
        internal int ShownKey;
        internal volatile bool Done, Failed;
        /// <summary>Its first render has been made.</summary>
        internal bool Begun;
        internal BigArray<Color32> Picture;
        /// <summary>Asked for without the rising and falling lava (or water), which then comes alone in <see cref="Lava"/>.</summary>
        internal readonly bool Dry;
        /// <summary>A <see cref="Dry"/> pair that doesn't need the lava itself (detail tiles).</summary>
        internal readonly bool SkipLava;
        /// <summary>For a <see cref="Dry"/> pair: the lava's surface alone, seen through everything; alpha 0 where there is none.</summary>
        internal BigArray<Color32> Lava;
        /// <summary>Pieces still to come (see <see cref="SceneRender"/>).</summary>
        internal int PartsLeft;
        /// <summary>Main-thread time spent making the renders (ms), for the render time log line.</summary>
        internal double MainMs { get; private set; }

        internal RenderPair(Rect world, int width, int height, int generation, int waterKey, bool dry = false, bool skipLava = false)
        {
            Dry = dry;
            SkipLava = skipLava;
            World = world;
            Width = width;
            Height = height;
            Generation = generation;
            WaterKey = ShownKey = waterKey;
        }

        /// <summary>Why it failed, where that is worth telling; null otherwise.</summary>
        internal string Why { get; private set; }
        private readonly List<(BigArray<Color32> picture, System.Action<BigArray<Color32>> put)> _underRoofs = new List<(BigArray<Color32>, System.Action<BigArray<Color32>>)>();

        /// <summary>
        /// Takes a finished piece, in any order and from any thread; the last one puts those under roofs into the whole
        /// (<paramref name="put"/>, with the piece's own picture then free again) and makes the pair done, unless it was dropped.
        /// </summary>
        internal void Add(RenderPiece piece, BigArray<Color32> picture, System.Action<BigArray<Color32>> put)
        {
            lock (_underRoofs)
            {
                if (Failed)
                    return;
                if (piece == RenderPiece.Whole)
                    Picture = picture;
                else if (piece == RenderPiece.Lava)
                    Lava = picture;
                else
                    _underRoofs.Add((picture, put));
                if (--PartsLeft > 0)
                    return;
                BigArray<Color32> whole = Picture;
                if (whole == null)
                    return; // dropped this moment
                foreach ((BigArray<Color32> under, System.Action<BigArray<Color32>> blend) in _underRoofs)
                {
                    blend(whole);
                    PictureArrays.Return(under);
                }
                _underRoofs.Clear();
                if (!Failed)
                    Done = true;
            }
        }

        /// <summary>Gives up on the render: it will never be done, and anything already made is dropped.</summary>
        internal void Fail(string why = null)
        {
            Why ??= why;
            Failed = true;
            Done = false;
            Picture = null;
            Lava = null;
        }

        internal void AddMainMs(double ms) => MainMs += ms;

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
