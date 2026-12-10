using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>Reads the game's terrain: the dominant ground type and the height at a point.</summary>
    internal static class TerrainSampler
    {
        internal const float NoHeight = -10000f;

        internal static (byte layer, float height) Sample(float x, float z)
        {
            var p = new Vector3(x, 1000f, z);
            if (TerrainManager.GetTerrainAtPoint(p) == null)
                return (MapRaster.NoTerrain, NoHeight);
            byte layer = (byte)TerrainManager.GetDominantGlobalLayerAtPoint(p);
            float height = TerrainManager.GetWorldHeightAtPoint(p, false, true);
            return (layer, height);
        }
    }
}
