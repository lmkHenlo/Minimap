using System;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>Reads the game's terrain: the dominant ground type and the height at a point.</summary>
    internal static class TerrainSampler
    {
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
                return (layer, TerrainManager.GetWorldHeightAtPoint(p, true, true)); // terrain only: no hazard check
            Sampling = true;
            try
            {
                return (layer, TerrainManager.GetWorldHeightAtPoint(p, false, true));
            }
            finally
            {
                Sampling = false;
            }
        }
    }
}
