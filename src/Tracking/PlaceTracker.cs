using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// Finds the hole's item box spawners and checkpoints, and reads their state each frame into
    /// <see cref="Places"/>. The lists are found again on a new hole and every few seconds (spawners and
    /// checkpoints can appear as the hole's network objects spawn).
    /// </summary>
    internal sealed class PlaceTracker
    {
        private const float RescanSeconds = 3f;

        internal readonly List<PlaceSnapshot> Places = new List<PlaceSnapshot>();

        private readonly List<ItemSpawner> _spawners = new List<ItemSpawner>();
        private readonly List<byte> _spawnerTypes = new List<byte>();
        private readonly List<Checkpoint> _checkpoints = new List<Checkpoint>();
        private int _generation = -1;
        private float _nextScan;

        internal void Tick(float now)
        {
            Places.Clear();
            bool boxes = Settings.ShowItemBoxes.Value, checkpoints = Settings.ShowCheckpoints.Value;
            if ((!boxes && !checkpoints) || HoleContext.Hole == null || !GameAccess.FeatureWorks(GameAccess.PlacesFeature))
                return;
            if (_generation != HoleContext.Generation || now >= _nextScan)
            {
                Scan();
                _generation = HoleContext.Generation;
                _nextScan = now + RescanSeconds;
            }

            if (boxes)
                for (int i = 0; i < _spawners.Count; i++)
                {
                    ItemSpawner s = _spawners[i];
                    if (s == null || !s.isActiveAndEnabled)
                        continue;
                    Places.Add(new PlaceSnapshot
                    {
                        Kind = PlaceKind.ItemBox,
                        Pos = s.transform.position,
                        Variant = _spawnerTypes[i],
                        Ready = s.NetworkhasItemBox,
                        Fill = s.NetworkvisualsFill,
                    });
                }

            if (checkpoints)
                foreach (Checkpoint c in _checkpoints)
                {
                    if (c == null || !c.isActiveAndEnabled)
                        continue;
                    Places.Add(new PlaceSnapshot
                    {
                        Kind = PlaceKind.Checkpoint,
                        Pos = c.transform.position,
                        Active = GameAccess.CheckpointLit(c),
                    });
                }
        }

        private void Scan()
        {
            _spawners.Clear();
            _spawnerTypes.Clear();
            _spawners.AddRange(Object.FindObjectsByType<ItemSpawner>(FindObjectsSortMode.None));
            foreach (ItemSpawner s in _spawners)
                _spawnerTypes.Add(GameAccess.SpawnerType(s));
            _checkpoints.Clear();
            _checkpoints.AddRange(Object.FindObjectsByType<Checkpoint>(FindObjectsSortMode.None));
        }
    }
}
