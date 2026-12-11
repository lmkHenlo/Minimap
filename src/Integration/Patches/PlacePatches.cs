namespace HenlosMinimap.Patches
{
    /// <summary>Read-only: item boxes, checkpoints and jump pads report themselves as the game creates and destroys them.</summary>
    internal static class PlacePatches
    {
        internal static void SpawnerAwakePostfix(ItemSpawner __instance) => PlaceHooks.Spawners.Add(__instance);
        internal static void SpawnerDestroyPostfix(ItemSpawner __instance) => PlaceHooks.Spawners.Remove(__instance);
        internal static void CheckpointAwakePostfix(Checkpoint __instance) => PlaceHooks.Checkpoints.Add(__instance);
        internal static void CheckpointDestroyPostfix(Checkpoint __instance) => PlaceHooks.Checkpoints.Remove(__instance);
        internal static void JumpPadAwakePostfix(JumpPad __instance) => PlaceHooks.JumpPads.Add(__instance);
        internal static void JumpPadDestroyPostfix(JumpPad __instance) => PlaceHooks.JumpPads.Remove(__instance);
    }
}
