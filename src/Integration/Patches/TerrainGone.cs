namespace Minimap.Patches
{
    /// <summary>Just before the game frees a hole's terrain arrays: the mod's worker lets go of them first. Changes nothing of the game's.</summary>
    internal static class TerrainGone
    {
        internal static void OnDestroyPrefix() => LiveTerrain.Close();
    }
}
