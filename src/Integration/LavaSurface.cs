using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Minimap
{
    /// <summary>
    /// The visible surfaces of the lava or water that rises and falls on this hole, so the overhead view can be rendered
    /// without them and they can be rendered alone. Looked for once per hole; only this machine's picture is affected.
    /// </summary>
    internal static class LavaSurface
    {
        private static readonly List<MeshRenderer> Found = new List<MeshRenderer>();
        /// <summary>What goes up and down during play: the lowest and the highest it gets.</summary>
        private static readonly List<(float lowest, float highest)> Swings = new List<(float, float)>();
        private static int _generation = -1;
        private static bool _broken;

        /// <summary>The surfaces on this hole; empty when nothing rises or falls (or they can't be found).</summary>
        internal static List<MeshRenderer> Current
        {
            get
            {
                if (_generation == HoleContext.Generation)
                    return Found;
                _generation = HoleContext.Generation;
                Found.Clear();
                Swings.Clear();
                if (_broken || HoleContext.Hole == null || !GameAccess.FeatureWorks(GameAccess.MovingLavaFeature))
                    return Found;
                try
                {
                    Find();
                }
                catch (Exception e)
                {
                    _broken = true;
                    Found.Clear();
                    Swings.Clear();
                    Plugin.Log?.LogInfo($"Rising and falling lava can't be followed smoothly in the overhead styles ({e.GetType().Name}: {e.Message}).");
                }
                return Found;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Find()
        {
            foreach (LevelHazardHeightController c in Object.FindObjectsByType<LevelHazardHeightController>(FindObjectsSortMode.None))
            {
                foreach (MeshRenderer r in c.GetComponentsInChildren<MeshRenderer>())
                    if (r.enabled)
                        Found.Add(r);
                // Not the kind that rises over everything in overtime.
                if (c.HazardType == LevelHazardHeightControllerType.Alternating && c.TryGetMaxHeight(out float highest))
                    Swings.Add((Mathf.Min(c.transform.position.y, c.TargetHeight), highest));
            }
        }

        /// <summary>The highest this level of water or lava gets during play: itself, unless it is one that goes up and down.</summary>
        internal static float Highest(float level)
        {
            _ = Current; // looks for them, once per hole
            return Highest(level, Swings);
        }

        /// <summary>See <see cref="Highest(float)"/>: a level belongs to whatever moves between heights it is within, give or take a little (the surface may sit a bit off what moves it).</summary>
        internal static float Highest(float level, List<(float lowest, float highest)> swings)
        {
            float top = level;
            if (swings != null)
                foreach ((float lowest, float highest) in swings)
                    if (level > lowest - 3f && level < highest + 3f)
                        top = Mathf.Max(top, highest);
            return top;
        }

        /// <summary>Whether the surfaces are on any of these layers.</summary>
        internal static bool IsOn(int mask)
        {
            foreach (MeshRenderer r in Current)
                if (r != null && (mask & (1 << r.gameObject.layer)) != 0)
                    return true;
            return false;
        }

        /// <summary>A layer no name is given to, from the top down; -1 if every one is named.</summary>
        internal static int SpareLayer(Func<int, string> nameOf)
        {
            for (int layer = 31; layer >= 8; layer--)
                if (string.IsNullOrEmpty(nameOf(layer)))
                    return layer;
            return -1;
        }

        /// <summary>Puts the surfaces on a layer of their own until disposed (within the same call), so a render can leave them out or draw only them.</summary>
        internal sealed class OnLayer : IDisposable
        {
            private readonly List<(GameObject go, int layer)> _was = new List<(GameObject, int)>();

            internal OnLayer(int layer)
            {
                try
                {
                    foreach (MeshRenderer r in Current)
                    {
                        if (r == null)
                            continue;
                        GameObject go = r.gameObject;
                        _was.Add((go, go.layer));
                        go.layer = layer;
                    }
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public void Dispose()
            {
                for (int k = _was.Count - 1; k >= 0; k--)
                    if (_was[k].go != null)
                        _was[k].go.layer = _was[k].layer;
                _was.Clear();
            }
        }
    }
}
