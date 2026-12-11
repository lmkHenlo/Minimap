namespace HenlosMinimap.Patches
{
    /// <summary>Read-only: the game's wind readout tells the info strip it exists as it starts.</summary>
    internal static class HudStylePatches
    {
        internal static void StartPostfix(WindInfoUi __instance) => HudStyle.Announced = __instance;
    }
}
