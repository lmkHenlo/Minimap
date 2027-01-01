using System;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Lets go of map-sized memory (<see cref="BigArray{T}"/>) at moments nobody can notice. It isn't the garbage collector's to
    /// count, so it alone would leave the last hole's maps lying about until the game happens to collect.
    /// </summary>
    internal static class MemoryCare
    {
        private const long WorthCollecting = 32L << 20;
        private const float QuietSeconds = 2f;

        private static int _generation = -1;
        private static float _quietSince;
        private static bool _tidied;

        /// <summary>Once a frame, after everything that holds a hole's maps has moved on to the next one.</summary>
        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (_generation != HoleContext.Generation)
            {
                _generation = HoleContext.Generation;
                _quietSince = now;
                _tidied = false;
                // The game has only just loaded the next hole (or dropped the last one): a frame of a second or more already.
                if (BigArrays.Bytes > WorthCollecting)
                    using (Hitches.Measure("freeing the last hole's maps"))
                        GC.Collect();
                return;
            }
            if (MapBuilder.Working || SceneRender.Working || DetailTiles.Working)
            {
                _quietSince = now;
                _tidied = false;
            }
            else if (!_tidied && now - _quietSince > QuietSeconds)
            {
                _tidied = true;
                PictureArrays.Clear(); // kept to be used again, which won't be soon
            }
        }
    }
}
