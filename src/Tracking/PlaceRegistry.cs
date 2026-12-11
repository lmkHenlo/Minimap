using System.Collections.Generic;

namespace HenlosMinimap
{
    /// <summary>
    /// The objects of one kind that exist now, kept as the game creates and destroys them (see
    /// <see cref="Patches.PlacePatches"/>), so they never have to be searched for in the scene.
    /// </summary>
    internal sealed class PlaceRegistry<T> where T : class
    {
        private readonly HashSet<T> _items = new HashSet<T>();

        /// <summary>Changes whenever the set changes.</summary>
        internal int Version { get; private set; }

        internal void Add(T item)
        {
            if (item != null && _items.Add(item))
                Version++;
        }

        internal void Remove(T item)
        {
            if (item != null && _items.Remove(item))
                Version++;
        }

        /// <summary>Replaces <paramref name="into"/>'s contents with the objects listed now.</summary>
        internal void CopyTo(List<T> into)
        {
            into.Clear();
            into.AddRange(_items);
        }
    }

    /// <summary>The item boxes, checkpoints and jump pads the game has created, while the hooks are in.</summary>
    internal static class PlaceHooks
    {
        internal static readonly PlaceRegistry<ItemSpawner> Spawners = new PlaceRegistry<ItemSpawner>();
        internal static readonly PlaceRegistry<Checkpoint> Checkpoints = new PlaceRegistry<Checkpoint>();
        internal static readonly PlaceRegistry<JumpPad> JumpPads = new PlaceRegistry<JumpPad>();

        /// <summary>All six hooks are in; otherwise the tracker searches the scene as before.</summary>
        internal static bool Hooked;

        internal static int Version => Spawners.Version + Checkpoints.Version + JumpPads.Version;
    }
}
