using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Minimap
{
    /// <summary>Reads the game's terrain: the dominant ground type and the height at a point.</summary>
    internal static class TerrainSampler
    {
        /// <summary>The terrain's own height at a point, leaving out terrain additions (raised pieces); <see cref="NoHeight"/> if not a number.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static float TerrainOnly(Vector3 p)
        {
            float h = TerrainManager.GetWorldHeightAtPoint(p, true, true);
            return float.IsNaN(h) || float.IsInfinity(h) ? NoHeight : h;
        }

        internal const float NoHeight = -10000f;

        /// <summary>True only inside <see cref="Sample"/>'s height lookup, for Patches.HazardSkip.</summary>
        [ThreadStatic] internal static bool Sampling;

        /// <summary>
        /// Set once Patches.HazardSkip is in place. Without it, heights leave out terrain additions (raised pieces
        /// such as platforms), which keeps the game's costly level hazard check out of the lookup.
        /// </summary>
        internal static bool HazardSkipReady;

        internal static (byte layer, float height) Sample(float x, float z)
        {
            var p = new Vector3(x, 1000f, z);
            if (TerrainManager.GetTerrainAtPoint(p) == null)
                return (MapRaster.NoTerrain, NoHeight);
            byte layer = (byte)TerrainManager.GetDominantGlobalLayerAtPoint(p);
            if (!HazardSkipReady)
                return (layer, TerrainOnly(p)); // terrain only: no hazard check
            float height;
            Sampling = true;
            try
            {
                height = TerrainManager.GetWorldHeightAtPoint(p, false, true);
            }
            finally
            {
                Sampling = false;
            }
            // A raised terrain piece can give a height that is not a number at a few points (seen on Seaside
            // Cliff, by the green): use the plain terrain there.
            if (float.IsNaN(height) || float.IsInfinity(height))
                height = TerrainOnly(p);
            return (layer, height);
        }
    }
}
