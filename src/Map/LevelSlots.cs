using System;
using System.Collections.Generic;

namespace HenlosMinimap
{
    /// <summary>
    /// One value per detail level, keeping the <c>keep</c> most recently used levels and freeing older ones, so
    /// switching back and forth between two zooms keeps both sets of tiles.
    /// </summary>
    internal sealed class LevelSlots<T> where T : class
    {
        private readonly int _keep;
        private readonly Action<T> _release;
        private readonly List<(float level, T value)> _slots = new List<(float, T)>(); // most recent first

        internal LevelSlots(int keep, Action<T> release)
        {
            _keep = Math.Max(1, keep);
            _release = release;
        }

        /// <summary>The value for <paramref name="level"/>, made with <paramref name="make"/> if it isn't kept.</summary>
        internal T Get(float level, Func<T> make, out bool made)
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].level != level)
                    continue;
                (float, T) hit = _slots[i];
                _slots.RemoveAt(i);
                _slots.Insert(0, hit);
                made = false;
                return hit.Item2;
            }
            T value = make();
            _slots.Insert(0, (level, value));
            while (_slots.Count > _keep)
            {
                T old = _slots[_slots.Count - 1].value;
                _slots.RemoveAt(_slots.Count - 1);
                _release?.Invoke(old);
            }
            made = true;
            return value;
        }

        internal void Clear()
        {
            foreach ((float _, T value) in _slots)
                _release?.Invoke(value);
            _slots.Clear();
        }
    }
}
