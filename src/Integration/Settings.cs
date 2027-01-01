using System;
using BepInEx.Configuration;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Every setting of the mod, bound in one place. Saved in BepInEx/config/com.lmkhenlo.minimap.cfg.
    /// Sections are numbered because BepInEx and config editors sort them by name (a tenth section would need "01." style numbers, as "10." sorts before "2."); settings are listed in the order they
    /// are bound here. Renaming a section or setting needs a move in <see cref="SettingsCarryOver"/>, or players lose it.
    /// </summary>
    internal static class Settings
    {
        internal const string SectionGeneral = "1. General";
        internal const string SectionFullMap = "2. Full Map";
        internal const string SectionLayout = "3. Layout";
        internal const string SectionMap = "4. Map";
        internal const string SectionMarkers = "5. Markers";
        internal const string SectionShotLine = "6. Shot Line";
        internal const string SectionInfoStrip = "7. Info Strip";
        internal const string SectionMapBuilding = "8. Map Building";
        internal const string SectionTroubleshooting = "9. Troubleshooting";

        private const string KeyNames = "Key names: letters (M), F keys (F7), Tab, Digit1 for the 1 key, Backquote, LeftShift and so on. Empty means no key.";

        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<string> ToggleKey;
        internal static ConfigEntry<string> EditLayoutKey;
        internal static ConfigEntry<string> MapStyleKey;
        /// <summary>How the map is drawn (config key "MapStyle"; the name avoids the <see cref="MapStyle"/> struct).</summary>
        internal static ConfigEntry<MapView> MapStyleChoice;
        /// <summary>Raised when the map style changes, from the style key or a config editor.</summary>
        internal static event Action MapStyleChanged;

        /// <summary>Drops every <see cref="MapStyleChanged"/> listener (when the plugin is unloaded).</summary>
        internal static void ClearListeners() => MapStyleChanged = null;

        internal static ConfigEntry<string> FullMapKey;
        internal static ConfigEntry<string> FullMapButton;
        internal static ConfigEntry<FullMapMode> FullMapMode;
        internal static ConfigEntry<FullMapPosition> FullMapPosition;

        internal static ConfigEntry<float> AnchorX;
        internal static ConfigEntry<float> AnchorY;
        internal static ConfigEntry<float> HeightPercent;
        internal static ConfigEntry<float> Aspect;
        internal static ConfigEntry<float> Opacity;
        internal static ConfigEntry<bool> ResetLayout;

        internal static ConfigEntry<bool> RotateWithCamera;
        internal static ConfigEntry<float> ZoomMetres;
        internal static ConfigEntry<bool> AutoZoomWhileAiming;
        internal static ConfigEntry<bool> Hillshade;
        internal static ConfigEntry<bool> ShowBoundary;
        internal static ConfigEntry<bool> ShowTreeShapes;
        internal static ConfigEntry<bool> ShowStructureShapes;

        internal static ConfigEntry<bool> ShowOwnBall;
        internal static ConfigEntry<bool> ShowOtherPlayers;
        internal static ConfigEntry<bool> TeammatesOnly;
        internal static ConfigEntry<bool> ShowOtherBalls;
        internal static ConfigEntry<bool> EdgePointers;
        internal static ConfigEntry<bool> ShowItemBoxes;
        internal static ConfigEntry<bool> ShowCheckpoints;
        internal static ConfigEntry<bool> ShowJumpPads;
        internal static ConfigEntry<Color> RedTeamColour;
        internal static ConfigEntry<Color> BlueTeamColour;

        internal static ConfigEntry<bool> ShowShotLine;
        internal static ConfigEntry<bool> ShowFlagTick;
        internal static ConfigEntry<bool> ShowReachArea;
        internal static ConfigEntry<int> ReachAreaDirections;

        internal static ConfigEntry<bool> ShowDistanceToPin;
        internal static ConfigEntry<bool> ShowWind;
        internal static ConfigEntry<bool> ShowCarry;
        internal static ConfigEntry<UnitChoice> Units;

        internal static ConfigEntry<float> MapDetailOverride;
        internal static ConfigEntry<bool> CacheAllHoles;
        internal static ConfigEntry<float> MapBudgetMs;
        internal static ConfigEntry<float> WaterStepMetres;

        internal static ConfigEntry<bool> ClearMapCache;
        internal static ConfigEntry<string> DebugDumpKey;
        internal static ConfigEntry<bool> LogTimings;

        internal static ConfigFile File { get; private set; }

        /// <summary>
        /// While true, a changed setting only takes effect; nothing is written until <see cref="ConfigFile.Save"/>. Otherwise
        /// every change writes the whole file there and then, which while dragging the minimap is every frame.
        /// </summary>
        internal static void HoldSaves(bool hold)
        {
            if (File != null)
                File.SaveOnConfigSet = !hold;
        }

        private static ConfigFile _cfg;
        private static int _order;

        /// <summary>Binds one setting, listed after the one bound before it in config editors that read the order.</summary>
        private static ConfigEntry<T> BindOne<T>(string section, string key, T defaultValue, string description, AcceptableValueBase range = null) =>
            _cfg.Bind(section, key, defaultValue, new ConfigDescription(description, range, new ConfigurationManagerAttributes { Order = _order-- }));

        internal static void Bind(ConfigFile cfg)
        {
            File = cfg;
            _cfg = cfg;
            _order = 1000;
            bool carried = SettingsCarryOver.Run(cfg);

            Enabled = BindOne(SectionGeneral, "Enabled", true,
                "Show the minimap. Off also turns off the full map.");
            ToggleKey = BindOne(SectionGeneral, "ToggleKey", "",
                "Key that hides or shows the minimap. " + KeyNames);
            EditLayoutKey = BindOne(SectionGeneral, "EditLayoutKey", "F7",
                "Key that turns layout editing on and off. While editing, the cursor is free: drag the minimap to move it, drag its top-right handle to resize it, scroll over it to zoom, and right-click it for Reset position. " + KeyNames);

            FullMapKey = BindOne(SectionFullMap, "FullMapKey", "C",
                "Key for the full map: a large map of the whole hole, turned so the tee is straight below the pin. Hold it or press it, depending on FullMapMode. " + KeyNames);
            FullMapButton = BindOne(SectionFullMap, "FullMapButton", "LeftStickPress",
                "Gamepad button for the full map: LeftStickPress, RightStickPress, South, East, West, North, Select, Start, LeftShoulder, RightShoulder, " +
                "LeftTrigger, RightTrigger or a Dpad direction (DpadUp and so on). Empty means no button. " +
                "The game uses most buttons: LeftStickPress is free on foot but honks the horn in a golf cart, and Select opens the scoreboard, which hides the map.");
            FullMapMode = BindOne(SectionFullMap, "FullMapMode", Minimap.FullMapMode.Hold,
                "Hold: the full map shows while the key or button is held. Toggle: one press opens it and the next closes it.");
            FullMapPosition = BindOne(SectionFullMap, "FullMapPosition", Minimap.FullMapPosition.Left,
                "Where the full map sits on screen. Left keeps it clear of your golfer in the middle.");

            AnchorX = BindOne(SectionLayout, "AnchorX", 0.02f,
                "Left edge of the minimap: 0 is the left of the screen, 1 the right. Easier to set by dragging in layout editing (EditLayoutKey).",
                new AcceptableValueRange<float>(0f, 1f));
            AnchorY = BindOne(SectionLayout, "AnchorY", 0.32f,
                "Bottom edge of the minimap: 0 is the bottom of the screen, 1 the top. Easier to set by dragging in layout editing (EditLayoutKey).",
                new AcceptableValueRange<float>(0f, 1f));
            HeightPercent = BindOne(SectionLayout, "HeightPercent", 22f,
                "Height of the minimap, in percent of the screen height.",
                new AcceptableValueRange<float>(10f, 60f));
            Aspect = BindOne(SectionLayout, "Aspect", 1.3333f,
                "Shape of the minimap, as width divided by height: 1.33 is 4:3, 1 is square, 0.75 is taller than wide.",
                new AcceptableValueRange<float>(0.75f, 2f));
            Opacity = BindOne(SectionLayout, "Opacity", 0.9f,
                "How solid the minimap is: 1 is fully solid, 0.2 is faint.",
                new AcceptableValueRange<float>(0.2f, 1f));
            ResetLayout = BindOne(SectionLayout, "ResetLayout", false,
                "Set to true to put the minimap back in its default place and height. It turns itself off again.");

            MapStyleChoice = BindOne(SectionMap, "MapStyle", MapView.Drawn,
                "How the map is drawn, and it changes at once. Drawn: the drawn map (ground colours, water, hillshade) with the real trees and structures seen from above. " +
                "Satellite: the hole as seen from above. Plain: the drawn map only. MapStyleKey steps through them.");
            MapStyleChoice.SettingChanged += (_, __) => MapStyleChanged?.Invoke();
            MapStyleKey = BindOne(SectionMap, "MapStyleKey", "F6",
                "Key that steps through the map styles (Drawn, Satellite, Plain). Empty turns it off. " + KeyNames);
            RotateWithCamera = BindOne(SectionMap, "RotateWithCamera", true,
                "Turn the map with the camera so the way you look is always up. Off keeps north up.");
            ZoomMetres = BindOne(SectionMap, "ZoomMetres", 160f,
                "How much of the hole the minimap shows from top to bottom, in metres (always metres, whatever Units is set to). Smaller is closer.",
                new AcceptableValueRange<float>(60f, 600f));
            AutoZoomWhileAiming = BindOne(SectionMap, "AutoZoomWhileAiming", true,
                "Zoom out while you are lined up at your ball so the whole shot line fits. Needs ShowShotLine.");
            Hillshade = BindOne(SectionMap, "Hillshade", true,
                "Shade slopes so hills and dips show on the map. Shows in Drawn and Plain only; Satellite ignores it. Applies from the next hole.");
            ShowBoundary = BindOne(SectionMap, "ShowBoundary", true,
                "Shade a narrow band (about 2 m) just inside the edge of the playable area. Shows in all three styles. Applies from the next hole.");
            ShowTreeShapes = BindOne(SectionMap, "ShowTreeShapes", false,
                "Simpler drawing of trees, bushes and plants from sampled shapes; MapStyle is the usual way to see them (Drawn already shows the real ones). Shows in Drawn and Plain. Applies from the next hole.");
            ShowStructureShapes = BindOne(SectionMap, "ShowStructureShapes", false,
                "Simpler drawing of buildings, rocks, tree trunks and bridges from sampled shapes; MapStyle is the usual way to see them (Drawn already shows the real ones). Shows in Drawn and Plain. Applies from the next hole.");

            ShowOwnBall = BindOne(SectionMarkers, "ShowOwnBall", true,
                "Show your own ball.");
            ShowOtherPlayers = BindOne(SectionMarkers, "ShowOtherPlayers", true,
                "Show other players. Off also hides their balls.");
            TeammatesOnly = BindOne(SectionMarkers, "TeammatesOnly", false,
                "In team matches, show only your teammates and their balls. Needs ShowOtherPlayers.");
            ShowOtherBalls = BindOne(SectionMarkers, "ShowOtherBalls", false,
                "Show other players' balls. Needs ShowOtherPlayers.");
            EdgePointers = BindOne(SectionMarkers, "EdgePointers", true,
                "When the flag, your ball or a teammate is off the map, keep a pointer to it on the map's edge.");
            ShowItemBoxes = BindOne(SectionMarkers, "ShowItemBoxes", true,
                "Show item boxes, coloured by type: blue-violet for regular, salmon-orange for mobility, yellow-orange for jump. Dimmed while refilling.");
            ShowCheckpoints = BindOne(SectionMarkers, "ShowCheckpoints", true,
                "Show checkpoints. Yours is green.");
            ShowJumpPads = BindOne(SectionMarkers, "ShowJumpPads", true,
                "Show jump pads, pointing the way they launch you. Pads that launch straight up show as a ring.");
            RedTeamColour = BindOne(SectionMarkers, "RedTeamColour", (Color)TeamColours.DefaultRed,
                "Colour of the red team's markers and balls, as a hex code (RRGGBBAA). Transparency is ignored, so markers stay solid.");
            BlueTeamColour = BindOne(SectionMarkers, "BlueTeamColour", (Color)TeamColours.DefaultBlue,
                "Colour of the blue team's markers and balls, as a hex code (RRGGBBAA). Transparency is ignored, so markers stay solid.");

            ShowShotLine = BindOne(SectionShotLine, "ShowShotLine", false,
                "While you are lined up at your ball, show where your shot lands at each power. Also shows which way a player you spectate is aiming. The carry readout under the map doesn't need this.");
            ShowFlagTick = BindOne(SectionShotLine, "ShowFlagTick", true,
                "Mark the power that reaches the flag on the shot line. Needs ShowShotLine.");
            ShowReachArea = BindOne(SectionShotLine, "ShowReachArea", false,
                "Once your ball has stopped and you are not lined up at it, show how far it can go at full power in every direction.");
            ReachAreaDirections = BindOne(SectionShotLine, "ReachAreaDirections", 32,
                "How many directions the reach area is worked out in. More gives a smoother outline but takes more work.",
                new AcceptableValueRange<int>(8, 64));

            ShowDistanceToPin = BindOne(SectionInfoStrip, "ShowDistanceToPin", true,
                "Show the distance from you to the pin under the map.");
            ShowWind = BindOne(SectionInfoStrip, "ShowWind", true,
                "Show the wind direction and speed under the map.");
            ShowCarry = BindOne(SectionInfoStrip, "ShowCarry", true,
                "While you are lined up, show under the map how far your shot will carry at full power, or at the power you are charging. On the putter it shows ROLL: how far the ball rolls.");
            Units = BindOne(SectionInfoStrip, "Units", UnitChoice.Game,
                "Units for the distances and wind under the map. Game: the ones chosen in the game's settings. Metres: metres and km/h. Yards: yards and mph.");

            MapDetailOverride = BindOne(SectionMapBuilding, "MapDetailOverride", 0f,
                "Map sharpness, in metres of ground per map pixel. 0 is automatic and suits most players. " +
                "0.1 to 2 fixes it: smaller is sharper but slower to build. Applies from the next hole.",
                new AcceptableValueRange<float>(0f, 2f));
            MapBudgetMs = BindOne(SectionMapBuilding, "MapBudgetMs", 2f,
                "The most milliseconds per frame spent on a new hole's map; most of it is made in the background and needs none. Higher can finish it sooner but may cause stutter.",
                new AcceptableValueRange<float>(0.5f, 8f));
            CacheAllHoles = BindOne(SectionMapBuilding, "CacheAllHoles", false,
                "Set to true to save every hole's map ahead of time, so none has to be built while you play. Host a lobby by yourself, set to invite only so nobody joins, and stay on the driving range: " +
                "after a 10-second countdown the game goes through every hole that isn't saved yet and comes back. Backspace stops it, and so does anyone joining. " +
                "It turns itself off again.");
            WaterStepMetres = BindOne(SectionMapBuilding, "WaterStepMetres", 0.05f,
                "How far rising or falling water and lava move, in metres, before the map is recoloured, on holes where they can't be drawn live. " +
                "Smaller follows the shoreline more closely but recolours more often.",
                new AcceptableValueRange<float>(0.01f, 1f));

            ClearMapCache = BindOne(SectionTroubleshooting, "ClearMapCache", false,
                "Set to true to delete the saved hole maps and overhead renders, so each hole's map is built again. It turns itself off again.");
            DebugDumpKey = BindOne(SectionTroubleshooting, "DebugDumpKey", "",
                "Key that saves the current map to a PNG and writes shot checks to the log. " + KeyNames);
            LogTimings = BindOne(SectionTroubleshooting, "LogTimings", false,
                "Write timing lines to the log (slow steps, long frames, map uploads, water updates), to help find stutter.");

            if (carried)
                cfg.Save();
        }
    }
}
