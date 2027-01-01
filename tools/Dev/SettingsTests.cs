using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;

namespace Minimap.Dev
{
    /// <summary>Every setting exists with the default the design gives it.</summary>
    internal static partial class Tests
    {
        private static void SettingsTests()
        {
            string path = Path.Combine(Path.GetTempPath(), "minimap-test-" + System.Guid.NewGuid().ToString("N") + ".cfg");
            var cfg = new ConfigFile(path, false);
            Settings.Bind(cfg);

            Check(Settings.Enabled.Value, "enabled by default");
            Check(Settings.ToggleKey.Value == "", "no toggle key by default");
            Check(Settings.EditLayoutKey.Value == "F7", "edit key defaults to F7 (the game uses F1 and F2 for vote-kick votes)");
            Check(Settings.FullMapKey.Value == "C", "the full map is held on C by default");
            Check(Settings.FullMapButton.Value == "LeftStickPress", "the full map's gamepad button is L3 by default");
            Check(Settings.FullMapMode.Value == FullMapMode.Hold, "the full map is held, not toggled, by default");
            Check(Near(Settings.AnchorX.Value, 0.02f) && Near(Settings.AnchorY.Value, 0.32f), "anchor defaults to the middle of the left edge");
            Check(Near(Settings.HeightPercent.Value, 22f), "height 22% of screen");
            Check(Near(Settings.Aspect.Value, 1.3333f), "aspect 4:3");
            Check(Near(Settings.Opacity.Value, 0.9f), "opacity 0.9");
            Check(!Settings.ResetLayout.Value, "reset trigger off");
            Check(Settings.RotateWithCamera.Value, "rotates with camera by default");
            Check(Near(Settings.ZoomMetres.Value, 160f), "zoom 160 m across");
            Check(Settings.AutoZoomWhileAiming.Value, "auto zoom on");
            Check(Settings.Hillshade.Value, "hillshade on");
            Check(Settings.ShowBoundary.Value, "boundary on");
            Check(!Settings.ShowTreeShapes.Value && !Settings.ShowStructureShapes.Value, "the older sampled trees and structures are off by default");
            Check(Settings.MapStyleChoice.Value == MapView.Drawn, "the map style is Drawn by default");
            Check(Settings.MapStyleChoice.Definition.Section == "4. Map" && Settings.MapStyleChoice.Definition.Key == "MapStyle", "MapStyle is in the Map section");
            Check(Settings.MapStyleKey.Value == "F6" && Settings.MapStyleKey.Definition.Section == "4. Map", "the style key defaults to F6 in the Map section");

            // Dragging the minimap changes its place every frame; the file is written once, when layout editing ends.
            Check(File.Exists(path), "the settings file is there");
            File.Delete(path);
            int moves = 0;
            void Moved(object _, System.EventArgs __) => moves++;
            Settings.AnchorX.SettingChanged += Moved;
            Settings.HoldSaves(true);
            for (int k = 1; k <= 100; k++)
                Settings.AnchorX.Value = 0.02f + k * 0.005f;
            Settings.AnchorX.SettingChanged -= Moved;
            Check(moves == 100 && Near(Settings.AnchorX.Value, 0.52f), $"every move still takes effect at once ({moves})");
            Check(!File.Exists(path), "and none of them writes the settings file");
            Settings.HoldSaves(false);
            Settings.File.Save();
            Check(File.Exists(path) && File.ReadAllText(path).Contains("AnchorX = 0.52"), "the last place is saved at the end");
            File.Delete(path);
            Settings.AnchorX.Value = 0.02f;
            Check(File.Exists(path), "from then on a changed setting is saved at once again");

            int styleEvents = 0;
            Settings.MapStyleChanged += () => styleEvents++;
            Settings.MapStyleChoice.Value = MapView.Satellite;
            Check(styleEvents == 1 && Settings.MapStyleChoice.Value == MapView.Satellite, "changing the map style raises MapStyleChanged once");
            Settings.MapStyleChoice.Value = MapView.Drawn;
            {
                var mapKeys = new List<string>();
                foreach (var k in Settings.File.Keys)
                    if (k.Section == "4. Map")
                        mapKeys.Add(k.Key);
                Check(string.Join(",", mapKeys) == "MapStyle,MapStyleKey,RotateWithCamera,ZoomMetres,AutoZoomWhileAiming,Hillshade,ShowBoundary,ShowTreeShapes,ShowStructureShapes",
                      "the Map section is in reading order, the style key right after the style");
                string D(ConfigEntryBase e) => e.Description.Description;
                Check(D(Settings.Hillshade).Contains("Drawn and Plain") && D(Settings.ShowBoundary).Contains("all three styles")
                      && D(Settings.ShowTreeShapes).Contains("Drawn and Plain") && D(Settings.ShowStructureShapes).Contains("Drawn and Plain"),
                      "the look settings say which styles they affect");
                Check(D(Settings.ClearMapCache).Contains("overhead renders") && !D(Settings.ShowCarry).Contains("ROLL for putts") && D(Settings.ShowCarry).Contains("ROLL"),
                      "the cache and carry descriptions are plain");
            }
            Check(Settings.ShowTreeShapes.Definition.Section == "4. Map" && Settings.ShowStructureShapes.Definition.Section == "4. Map", "both in the Map section");
            Check(Settings.ShowOtherPlayers.Value, "other players on");
            Check(!Settings.TeammatesOnly.Value, "teammates-only off");
            Check(!Settings.ShowOtherBalls.Value, "other balls off");
            Check(Settings.ShowOwnBall.Value, "own ball on");
            Check(Settings.ShowItemBoxes.Value && Settings.ShowCheckpoints.Value, "item boxes and checkpoints show by default");
            Check(Settings.ShowJumpPads.Value, "jump pads show by default");
            Check(Settings.EdgePointers.Value, "edge pointers on");
            Check(Same(Settings.RedTeamColour.Value, TeamColours.DefaultRed) && Same(Settings.BlueTeamColour.Value, TeamColours.DefaultBlue), "team colours default to the usual red and blue");
            Check(!Settings.ShowShotLine.Value, "shot line off by default");
            Check(!Settings.ShowReachArea.Value, "reach area off by default");
            Check(Settings.ShowFlagTick.Value, "flag tick on");
            Check(Settings.ReachAreaDirections.Value == 32, "32 reach area directions");
            Check(Settings.ShowDistanceToPin.Value && Settings.ShowWind.Value && Settings.ShowCarry.Value, "info strip fields on");
            Check(Settings.Units.Value == UnitChoice.Game, "the game's own units by default");
            Check(Near(Settings.MapDetailOverride.Value, 0f), "map detail is automatic (0) by default");
            Check(Near(Settings.MapBudgetMs.Value, 2f), "2 ms bake budget");
            Check(!Settings.ClearMapCache.Value, "clear-cache trigger off");
            Check(Settings.DebugDumpKey.Value == "", "no debug key by default");
            Check(!Settings.LogTimings.Value, "timing lines stay out of the log by default");

            int Order(ConfigEntryBase e) => ((ConfigurationManagerAttributes)e.Description.Tags[0]).Order.Value;
            ConfigEntryBase[] listed = { Settings.Enabled, Settings.ToggleKey, Settings.EditLayoutKey, Settings.FullMapKey, Settings.ShowOwnBall,
                                         Settings.ShowOtherPlayers, Settings.ShowShotLine, Settings.ShowFlagTick, Settings.LogTimings };
            bool descending = true;
            for (int i = 1; i < listed.Length; i++)
                descending &= Order(listed[i]) < Order(listed[i - 1]);
            Check(descending, "config editors are told to list settings in the order the file has them");
            Check(Settings.Enabled.Definition.Section == "1. General" && Settings.LogTimings.Definition.Section == "9. Troubleshooting",
                  "sections are numbered so they sort in reading order");

            Settings.HeightPercent.Value = 90f;
            Check(Near(Settings.HeightPercent.Value, 60f), "height is clamped to 60%");
            Settings.ReachAreaDirections.Value = 2;
            Check(Settings.ReachAreaDirections.Value == 8, "reach area directions clamped to 8");

            File.Delete(path);
        }
    }
}
