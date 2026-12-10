using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace HenlosMinimap
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.henlosminimap";
        public const string Name = "Henlo's Minimap";
        /// <summary>The only place the version is written; AssemblyInfo.cs uses it.</summary>
        public const string Version = "0.1.0";

        internal static ManualLogSource Log;
        internal static Harmony Harmony;

        private void Awake()
        {
            Log = Logger;
            Settings.Bind(Config);

            GameAccess.Init();
            foreach (string missing in GameAccess.Missing)
                Log.LogWarning($"Not found in this version of the game: {missing}");

            Harmony = new Harmony(Guid);
            if (GameAccess.FeatureWorks(GameAccess.MapFeature))
                MapBuilder.Init();
            Log.LogInfo($"{Name} {Version} loaded.");
        }

        private void Update()
        {
            if (GameAccess.FeatureWorks(GameAccess.MapFeature))
            {
                HoleContext.Tick();
                MapBuilder.Tick();
                if (Keys.Pressed(Settings.DebugDumpKey.Value))
                    MapBuilder.Dump();
            }
        }

        private void OnDestroy()
        {
            MapBuilder.Shutdown();
            Harmony?.UnpatchSelf();
        }
    }
}
