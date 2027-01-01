using System.Runtime.CompilerServices;

namespace Minimap
{
    /// <summary>The game's layers that hold things that move or come and go (players, balls, carts, items, effects, traffic), left out of the overhead renders.</summary>
    internal readonly struct SceneExclusions
    {
        internal readonly int StationaryBall, DynamicBall, Hittables, GolfCartPassengers, ElectromagnetShield,
            Player, GolfCart, Vfx, Items, IceBlock;
        internal readonly int TrafficVehiclesMask;

        internal SceneExclusions(int stationaryBall, int dynamicBall, int hittables, int golfCartPassengers,
            int electromagnetShield, int player, int golfCart, int vfx, int items, int iceBlock, int trafficVehiclesMask)
        {
            StationaryBall = stationaryBall;
            DynamicBall = dynamicBall;
            Hittables = hittables;
            GolfCartPassengers = golfCartPassengers;
            ElectromagnetShield = electromagnetShield;
            Player = player;
            GolfCart = golfCart;
            Vfx = vfx;
            Items = items;
            IceBlock = iceBlock;
            TrafficVehiclesMask = trafficVehiclesMask;
        }
    }

    /// <summary>The culling mask for the overhead renders: what the main camera draws, minus the UI and anything that moves.</summary>
    internal static class SceneLayers
    {
        internal const int UiLayer = 5;

        /// <summary>The main camera's mask without the UI layer, the excluded layers and the traffic vehicles' mask.</summary>
        internal static int StaticMask(int mainCameraMask, SceneExclusions ex)
        {
            int mask = mainCameraMask & ~Bit(UiLayer);
            mask &= ~(Bit(ex.StationaryBall) | Bit(ex.DynamicBall) | Bit(ex.Hittables) | Bit(ex.GolfCartPassengers)
                | Bit(ex.ElectromagnetShield) | Bit(ex.Player) | Bit(ex.GolfCart) | Bit(ex.Vfx) | Bit(ex.Items)
                | Bit(ex.IceBlock));
            return mask & ~ex.TrafficVehiclesMask;
        }

        /// <summary>A layer's bit, or nothing for a layer outside 0..31.</summary>
        private static int Bit(int layer) => layer < 0 || layer > 31 ? 0 : 1 << layer;

        /// <summary>The terrain's layers (nothing if the game isn't loaded).</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int TerrainMask() => GameManager.LayerSettings != null ? GameManager.LayerSettings.TerrainMask.value : 0;

        /// <summary>The excluded layers from the game's layer settings, or null if the game isn't loaded yet.</summary>
        // Kept in its own method so a missing member fails here, inside the caller's try, not when the caller is compiled.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static SceneExclusions? ReadGame()
        {
            LayerSettings s = GameManager.LayerSettings;
            if (s == null)
                return null;
            return new SceneExclusions(s.StationaryBallLayer, s.DynamicBallLayer, s.HittablesLayer,
                s.GolfCartPassengersLayer, s.ElectromagnetShieldLayer, s.PlayerLayer, s.GolfCartLayer, s.VfxLayer,
                s.ItemsLayer, s.IceBlockLayer, s.TrafficVehiclesMask.value);
        }
    }
}
