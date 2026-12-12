namespace HenlosMinimap.Patches
{
    /// <summary>
    /// The game's terrain height lookup checks every level hazard (on holes such as Frozen Bay) even when told to
    /// ignore them, and each check queues debug lines the game keeps for 4 seconds: millions of map samples made
    /// gigabytes of them and slowed the game to a crawl. While the mod samples (and only then), the check is
    /// skipped; the lookup would have thrown its answer away anyway.
    /// </summary>
    internal static class HazardSkip
    {
        internal static bool TryGetLevelHazardHeightAtPrefix(ref bool __result)
        {
            if (!TerrainSampler.Sampling)
                return true;
            __result = false;
            return false;
        }
    }
}
