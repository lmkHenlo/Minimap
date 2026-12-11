using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>
    /// Lists the hole's item box spawners, checkpoints and jump pads, and reads their state each frame into
    /// <see cref="Places"/>. The game reports them as it creates and destroys them (<see cref="PlaceHooks"/>);
    /// without those hooks the scene is searched on a new hole and every few seconds instead.
    /// </summary>
    internal sealed class PlaceTracker
    {
        private const float RescanSeconds = 3f;

        internal readonly List<PlaceSnapshot> Places = new List<PlaceSnapshot>();

        private readonly List<ItemSpawner> _spawners = new List<ItemSpawner>();
        private readonly List<byte> _spawnerTypes = new List<byte>();
        private readonly List<Checkpoint> _checkpoints = new List<Checkpoint>();
        private readonly List<JumpPad> _jumpPads = new List<JumpPad>();
        private int _generation = -1;
        private float _nextScan;
        private int _hookVersion = -1;

        internal void Tick(float now)
        {
            Places.Clear();
            bool boxes = Settings.ShowItemBoxes.Value && GameAccess.FeatureWorks(GameAccess.PlacesFeature);
            bool checkpoints = Settings.ShowCheckpoints.Value && GameAccess.FeatureWorks(GameAccess.PlacesFeature);
            bool pads = Settings.ShowJumpPads.Value && GameAccess.FeatureWorks(GameAccess.JumpPadsFeature);
            if ((!boxes && !checkpoints && !pads) || HoleContext.Hole == null)
                return;
            if (PlaceHooks.Hooked)
            {
                // The game reports them as it creates and destroys them: refresh only when that changed.
                if (_generation != HoleContext.Generation || _hookVersion != PlaceHooks.Version)
                {
                    FromHooks();
                    _generation = HoleContext.Generation;
                    _hookVersion = PlaceHooks.Version;
                }
            }
            else if (_generation != HoleContext.Generation || now >= _nextScan)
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

            if (pads)
                AddJumpPads();
        }

        private void AddJumpPads()
        {
            foreach (JumpPad pad in _jumpPads)
            {
                if (pad == null || !pad.isActiveAndEnabled)
                    continue;
                JumpPadInfo launch = GameAccess.JumpPadLaunch(pad);
                Places.Add(new PlaceSnapshot
                {
                    Kind = PlaceKind.JumpPad,
                    Pos = pad.transform.position,
                    YawDeg = launch.YawDeg,
                    Vertical = launch.Vertical,
                });
            }
        }

        private void FromHooks()
        {
            PlaceHooks.Spawners.CopyTo(_spawners);
            _spawnerTypes.Clear();
            foreach (ItemSpawner s in _spawners)
                _spawnerTypes.Add(s != null ? GameAccess.SpawnerType(s) : (byte)0);
            PlaceHooks.Checkpoints.CopyTo(_checkpoints);
            PlaceHooks.JumpPads.CopyTo(_jumpPads);
        }

        /// <summary>The fallback when the hooks could not go in: search the scene (on a new hole, then every few seconds).</summary>
        private void Scan()
        {
            _spawners.Clear();
            _spawnerTypes.Clear();
            _spawners.AddRange(Object.FindObjectsByType<ItemSpawner>(FindObjectsSortMode.None));
            foreach (ItemSpawner s in _spawners)
                _spawnerTypes.Add(GameAccess.SpawnerType(s));
            _checkpoints.Clear();
            _checkpoints.AddRange(Object.FindObjectsByType<Checkpoint>(FindObjectsSortMode.None));
            _jumpPads.Clear();
            _jumpPads.AddRange(Object.FindObjectsByType<JumpPad>(FindObjectsSortMode.None));
        }
    }
}
