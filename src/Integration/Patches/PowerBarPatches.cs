namespace HenlosMinimap.Patches
{
    /// <summary>
    /// Read-only postfixes on the game's power bar. SetTerrainLayers runs right after the game completes its
    /// landing estimate, so that is the one safe moment to read it.
    /// </summary>
    internal static class PowerBarPatches
    {
        internal static void SetTerrainLayersPostfix() => EstimateReader.OnSetTerrainLayers();

        internal static void HideTerrainLayersPostfix() => EstimateReader.OnHide();

        internal static void SetNormalizedPowerPostfix(float normalizedPower) => EstimateReader.OnSetNormalizedPower(normalizedPower);
    }
}
