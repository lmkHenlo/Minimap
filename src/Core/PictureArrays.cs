using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Whole-map pixel arrays used again instead of made new: each is tens of MB, and making one can set off a garbage
    /// collection that stops the game for 30 ms and more. Exact lengths only. Any thread.
    /// </summary>
    internal static class PictureArrays
    {
        /// <summary>Smaller arrays (detail tiles) are not worth keeping.</summary>
        internal const int Smallest = 1 << 20;
        /// <summary>How many are kept while renders are put together (five to a part), and between renders.</summary>
        private const int Most = 6, MostIdle = 3;
        private static readonly List<BigArray<Color32>> Free = new List<BigArray<Color32>>();

        /// <summary>An array of exactly <paramref name="length"/>; its contents are whatever they were.</summary>
        internal static BigArray<Color32> Rent(int length)
        {
            if (length >= Smallest)
                lock (Free)
                    for (int k = Free.Count - 1; k >= 0; k--)
                        if (Free[k].Length == length)
                        {
                            BigArray<Color32> found = Free[k];
                            Free.RemoveAt(k);
                            return found;
                        }
            return BigArray<Color32>.Unset(length);
        }

        /// <summary>Gives an array back. The caller must not touch it again; nothing else may still be reading it.</summary>
        internal static void Return(BigArray<Color32> array)
        {
            if (array == null || array.Length < Smallest)
                return;
            lock (Free)
                if (Free.Count < Most && !Free.Contains(array))
                    Free.Add(array);
        }

        /// <summary>Lets go of those only a render needs.</summary>
        internal static void Trim()
        {
            lock (Free)
                if (Free.Count > MostIdle)
                    Free.RemoveRange(MostIdle, Free.Count - MostIdle);
        }

        /// <summary>Lets go of all of them (on hole change: the next hole's map is another size).</summary>
        internal static void Clear()
        {
            lock (Free)
                Free.Clear();
        }
    }
}
