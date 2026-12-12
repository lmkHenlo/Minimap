using BepInEx.Configuration;

namespace Minimap
{
    /// <summary>Every setting of the mod, bound in one place. Saved in BepInEx/config/com.lmkhenlo.minimap.cfg.</summary>
    internal static class Settings
    {
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<string> ToggleKey;
        internal static ConfigEntry<string> FullMapKey;
        internal static ConfigEntry<string> FullMapButton;
        internal static ConfigEntry<FullMapMode> FullMapMode;
        internal static ConfigEntry<FullMapPosition> FullMapPosition;
        internal static ConfigEntry<string> EditLayoutKey;

        internal static ConfigEntry<float> AnchorX;
        internal static ConfigEntry<float> AnchorY;
        internal static ConfigEntry<float> HeightPercent;
        internal static ConfigEntry<float> Aspect;
        internal static ConfigEntry<float> Opacity;
        internal static ConfigEntry<bool> ResetLayout;

        internal static ConfigEntry<bool> RotateWithCamera;
        internal static ConfigEntry<float> ZoomMeters;
        internal static ConfigEntry<bool> AutoZoomWhileAiming;
        internal static ConfigEntry<bool> Hillshade;
        internal static ConfigEntry<bool> ShowBoundary;

        internal static ConfigEntry<bool> ShowOtherPlayers;
        internal static ConfigEntry<bool> TeammatesOnly;
        internal static ConfigEntry<bool> ShowOtherBalls;
        internal static ConfigEntry<bool> ShowOwnBall;
        internal static ConfigEntry<bool> ShowItemBoxes;
        internal static ConfigEntry<bool> ShowCheckpoints;
        internal static ConfigEntry<bool> ShowJumpPads;
        internal static ConfigEntry<bool> EdgePointers;
        internal static ConfigEntry<string> RedTeamColour;
        internal static ConfigEntry<string> BlueTeamColour;

        internal static ConfigEntry<bool> ShowRibbon;
        internal static ConfigEntry<bool> ShowReachFan;
        internal static ConfigEntry<bool> ShowFlagTick;
        internal static ConfigEntry<int> FanDirections;

        internal static ConfigEntry<bool> ShowDistanceToPin;
        internal static ConfigEntry<bool> ShowWind;
        internal static ConfigEntry<bool> ShowCarry;
        internal static ConfigEntry<DistanceUnit> Units;

        internal static ConfigEntry<float> MapDetailOverride;
        internal static ConfigEntry<float> MapBudgetMs;
        internal static ConfigEntry<float> WaterStepMetres;
        internal static ConfigEntry<bool> ClearMapCache;
        internal static ConfigEntry<string> DebugDumpKey;
        internal static ConfigEntry<bool> LogTimings;

        internal static ConfigFile File { get; private set; }

        internal static void Bind(ConfigFile cfg)
        {
            File = cfg;

            Enabled = cfg.Bind("General", "Enabled", true, "Show the minimap.");
            ToggleKey = cfg.Bind("General", "ToggleKey", "", "Key that hides or shows the minimap, as a key name (for example M). Empty means no key.");
            FullMapKey = cfg.Bind("General", "FullMapKey", "C", "Hold this key to show the whole hole on a large map, turned so the tee is straight below the pin. Empty means no key.");
            FullMapButton = cfg.Bind("General", "FullMapButton", "LeftStickPress", "Gamepad button for the full map: LeftStickPress, RightStickPress, or an Input System button name (South, East, West, North, Select, Start, LeftShoulder, RightShoulder, LeftTrigger, RightTrigger, DpadUp, DpadDown, DpadLeft, DpadRight). Empty means no button. The game uses most buttons; LeftStickPress is free on foot (it honks in a golf cart).");
            FullMapMode = cfg.Bind("General", "FullMapMode", Minimap.FullMapMode.Hold, "Hold: the full map shows while the key or button is held. Toggle: a press opens it and the next press closes it.");
            FullMapPosition = cfg.Bind("General", "FullMapPosition", Minimap.FullMapPosition.Left, "Where the full map sits: Left (clear of your golfer in the middle of the screen), Centre or Right.");
            EditLayoutKey = cfg.Bind("General", "EditLayoutKey", "F7", "Key that turns layout editing on and off, which frees the cursor to move and resize the minimap.");

            AnchorX = cfg.Bind("Layout", "AnchorX", 0.02f, new ConfigDescription("Left edge of the minimap, as a fraction of the screen width.", new AcceptableValueRange<float>(0f, 1f)));
            AnchorY = cfg.Bind("Layout", "AnchorY", 0.32f, new ConfigDescription("Bottom edge of the minimap, as a fraction of the screen height.", new AcceptableValueRange<float>(0f, 1f)));
            HeightPercent = cfg.Bind("Layout", "HeightPercent", 22f, new ConfigDescription("Height of the minimap as a percentage of the screen height.", new AcceptableValueRange<float>(10f, 60f)));
            Aspect = cfg.Bind("Layout", "Aspect", 1.3333f, new ConfigDescription("Width divided by height of the minimap.", new AcceptableValueRange<float>(0.75f, 2f)));
            Opacity = cfg.Bind("Layout", "Opacity", 0.9f, new ConfigDescription("How opaque the minimap is.", new AcceptableValueRange<float>(0.2f, 1f)));
            ResetLayout = cfg.Bind("Layout", "ResetLayout", false, "Set to true to put the minimap back in its default place and size. It turns itself off again.");

            RotateWithCamera = cfg.Bind("Map", "RotateWithCamera", true, "Turn the map with the camera so the way you look is always up. Off shows north up.");
            ZoomMeters = cfg.Bind("Map", "ZoomMeters", 160f, new ConfigDescription("How many metres of the hole the minimap shows from top to bottom.", new AcceptableValueRange<float>(60f, 600f)));
            AutoZoomWhileAiming = cfg.Bind("Map", "AutoZoomWhileAiming", true, "Zoom out while lined up at your ball so the whole shot line fits. Needs ShowRibbon.");
            Hillshade = cfg.Bind("Map", "Hillshade", true, "Shade slopes so hills and dips are visible on the map. Applies from the next hole.");
            ShowBoundary = cfg.Bind("Map", "ShowBoundary", true, "Shade the ground just inside the edge of the playable area (a soft shadow, about 2 m). Applies from the next hole.");

            ShowOtherPlayers = cfg.Bind("Markers", "ShowOtherPlayers", true, "Show other players on the map.");
            TeammatesOnly = cfg.Bind("Markers", "TeammatesOnly", false, "In team matches, show only your teammates.");
            ShowOtherBalls = cfg.Bind("Markers", "ShowOtherBalls", false, "Show other players' balls.");
            ShowOwnBall = cfg.Bind("Markers", "ShowOwnBall", true, "Show your own ball.");
            ShowItemBoxes = cfg.Bind("Markers", "ShowItemBoxes", true, "Show item boxes, coloured by type (blue-violet regular, salmon-orange mobility, yellow-orange jump); dimmed while refilling.");
            ShowCheckpoints = cfg.Bind("Markers", "ShowCheckpoints", true, "Show checkpoints; yours is green.");
            ShowJumpPads = cfg.Bind("Markers", "ShowJumpPads", true, "Show jump pads, pointing the way they launch you (a ring for pads that launch straight up).");
            EdgePointers = cfg.Bind("Markers", "EdgePointers", true, "Keep the flag, your ball and teammates on the map's edge when they are off the map.");
            RedTeamColour = cfg.Bind("Markers", "RedTeamColour", "", "Colour for the red team's markers and balls, as a hex code (for example #E8483E). Empty uses the usual red.");
            BlueTeamColour = cfg.Bind("Markers", "BlueTeamColour", "", "Colour for the blue team's markers and balls, as a hex code (for example #3E8EEC). Empty uses the usual blue.");

            ShowRibbon = cfg.Bind("ShotRange", "ShowRibbon", false, "Show the shot line: where your shot lands at each power while you are lined up at your ball. CARRY under the map works either way.");
            ShowReachFan = cfg.Bind("ShotRange", "ShowReachFan", false, "Show the reach area: how far your ball can go in every direction, while you are away from it.");
            ShowFlagTick = cfg.Bind("ShotRange", "ShowFlagTick", true, "Mark the power that reaches the flag on the shot line.");
            FanDirections = cfg.Bind("ShotRange", "FanDirections", 32, new ConfigDescription("How many directions the reach area is worked out in.", new AcceptableValueRange<int>(8, 64)));

            ShowDistanceToPin = cfg.Bind("InfoStrip", "ShowDistanceToPin", true, "Show the distance from you to the pin under the map.");
            ShowWind = cfg.Bind("InfoStrip", "ShowWind", true, "Show the wind direction and speed under the map.");
            ShowCarry = cfg.Bind("InfoStrip", "ShowCarry", true, "Show the predicted carry of the shot you are charging under the map.");
            Units = cfg.Bind("InfoStrip", "Units", DistanceUnit.Metres, "Units for distances.");

            MapDetailOverride = cfg.Bind("Advanced", "MapDetailOverride", 0f, new ConfigDescription("Map detail in metres of ground per map pixel. 0 = automatic: matched to the screen height (the default zoom and minimap size), so changing the zoom or the minimap's size never rebuilds saved maps; detail tiles sharpen close zooms (maps are at most 4096 px a side). Set 0.1-2 to fix it; smaller is sharper but slower to build. Applies from the next hole.", new AcceptableValueRange<float>(0f, 2f)));
            MapBudgetMs = cfg.Bind("Advanced", "MapBudgetMs", 2f, new ConfigDescription("Milliseconds per frame spent building a new hole's map. Detail tiles use at most a quarter of each frame, up to this.", new AcceptableValueRange<float>(0.5f, 8f)));
            WaterStepMetres = cfg.Bind("Advanced", "WaterStepMetres", 0.05f, new ConfigDescription("How far rising or falling water and lava move, in metres, before the map is recoloured. Smaller follows the shoreline more closely but recolours more often (each recolour is a short upload on the main thread).", new AcceptableValueRange<float>(0.01f, 1f)));
            ClearMapCache = cfg.Bind("Advanced", "ClearMapCache", false, "Set to true to delete the saved hole maps. It turns itself off again.");
            DebugDumpKey = cfg.Bind("Advanced", "DebugDumpKey", "", "Key that saves the current map to a PNG and logs shot checks, for troubleshooting. Empty means no key.");
            LogTimings = cfg.Bind("Advanced", "LogTimings", false, "Write timing lines to the log (slow steps, long frames, map uploads, following the water), for troubleshooting stutter.");
        }
    }
}
