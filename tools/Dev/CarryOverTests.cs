using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;

namespace Minimap.Dev
{
    /// <summary>Settings saved by 0.1.0 move to their new sections and names, so nobody loses them on updating.</summary>
    internal static partial class Tests
    {
        private static void CarryOverTests()
        {
            var warnings = new List<string>();
            ConfigDefinition D(string s, string k) => new ConfigDefinition(s, k);

            var o = new Dictionary<ConfigDefinition, string> { [D("General", "Enabled")] = "false" };
            Check(SettingsCarryOver.Apply(o, warnings) == 1 && o.Count == 1 && o[D(Settings.SectionGeneral, "Enabled")] == "false",
                  "a plain setting moves to its numbered section and the old line goes");

            o = new Dictionary<ConfigDefinition, string>
            {
                [D("ShotRange", "ShowRibbon")] = "true",
                [D("ShotRange", "ShowReachFan")] = "true",
                [D("ShotRange", "FanDirections")] = "48",
                [D("Map", "ZoomMeters")] = "307.2",
                [D("General", "FullMapKey")] = "V",
                [D("Advanced", "MapBudgetMs")] = "3",
                [D("Advanced", "LogTimings")] = "true",
            };
            Check(SettingsCarryOver.Apply(o, warnings) == 7, "renamed settings all move");
            Check(o[D(Settings.SectionShotLine, "ShowShotLine")] == "true" && o[D(Settings.SectionShotLine, "ShowReachArea")] == "true"
                  && o[D(Settings.SectionShotLine, "ReachAreaDirections")] == "48", "shot range settings take their new names");
            Check(o[D(Settings.SectionMap, "ZoomMetres")] == "307.2", "ZoomMeters becomes ZoomMetres, value kept exactly");
            Check(o[D(Settings.SectionFullMap, "FullMapKey")] == "V", "full map settings move to their own section");
            Check(o[D(Settings.SectionMapBuilding, "MapBudgetMs")] == "3" && o[D(Settings.SectionTroubleshooting, "LogTimings")] == "true",
                  "Advanced splits into Map Building and Troubleshooting");
            Check(o.Keys.All(k => !SettingsCarryOver.OldSections.Contains(k.Section)), "no old lines are left");

            o = new Dictionary<ConfigDefinition, string> { [D("Layout", "Opacity")] = "0.5", [D(Settings.SectionLayout, "Opacity")] = "0.7" };
            Check(SettingsCarryOver.Apply(o, warnings) == 0 && o.Count == 1 && o[D(Settings.SectionLayout, "Opacity")] == "0.7",
                  "when both names are present the new one wins and the old line goes");

            o = new Dictionary<ConfigDefinition, string> { [D("Other", "Thing")] = "1" };
            Check(SettingsCarryOver.Apply(o, warnings) == 0 && o[D("Other", "Thing")] == "1", "lines Minimap never wrote are left alone");

            warnings.Clear();
            o = new Dictionary<ConfigDefinition, string>
            {
                [D("Markers", "RedTeamColour")] = "",
                [D("Markers", "BlueTeamColour")] = "#3e8eec",
            };
            SettingsCarryOver.Apply(o, warnings);
            Check(!o.ContainsKey(D(Settings.SectionMarkers, "RedTeamColour")) && !o.ContainsKey(D("Markers", "RedTeamColour")),
                  "an empty colour is dropped, so the new default applies");
            Check(o[D(Settings.SectionMarkers, "BlueTeamColour")] == "3E8EECFF", "a hex colour becomes BepInEx's RRGGBBAA form");
            Check(warnings.Count == 0, "valid or empty colours give no warning");
            o = new Dictionary<ConfigDefinition, string> { [D("Markers", "RedTeamColour")] = "nope" };
            SettingsCarryOver.Apply(o, warnings);
            Check(o.Count == 0 && warnings.Count == 1 && warnings[0].Contains("nope") && warnings[0].Contains("RedTeamColour"),
                  "an invalid colour is dropped with a warning that names it");

            o = new Dictionary<ConfigDefinition, string>
            {
                [D(Settings.SectionMap, "ShowFoliage")] = "true",
                [D(Settings.SectionMap, "ShowStructures")] = "true",
                [D(Settings.SectionGeneral, "MapStyleKey")] = "F9",
            };
            Check(SettingsCarryOver.HasOldSettings(o), "settings from the test builds are recognised");
            Check(SettingsCarryOver.Apply(o, warnings) == 3 && o.Count == 3 && o[D(Settings.SectionMap, "ShowTreeShapes")] == "true"
                  && o[D(Settings.SectionMap, "ShowStructureShapes")] == "true" && o[D(Settings.SectionMap, "MapStyleKey")] == "F9",
                  "the test builds' renamed and moved settings move, and the old lines go");
            o = new Dictionary<ConfigDefinition, string> { [D(Settings.SectionMap, "ShowFoliage")] = "true", [D(Settings.SectionMap, "ShowTreeShapes")] = "false" };
            SettingsCarryOver.Apply(o, warnings);
            Check(o.Count == 1 && o[D(Settings.SectionMap, "ShowTreeShapes")] == "false", "a new name already present wins over a test build's old one");

            // 0.1.0 wrote Metres for everyone who never touched it; now the game's own units are the default.
            warnings.Clear();
            o = new Dictionary<ConfigDefinition, string> { [D("InfoStrip", "Units")] = "Metres" };
            SettingsCarryOver.Apply(o, warnings);
            Check(o.Count == 0 && warnings.Count == 0, "0.1.0's default units give way to the game's own");
            o = new Dictionary<ConfigDefinition, string> { [D("InfoStrip", "Units")] = "Yards" };
            Check(SettingsCarryOver.Apply(o, warnings) == 1 && o[D(Settings.SectionInfoStrip, "Units")] == "Yards", "yards were chosen, so they stay");

            string[] v010 =
            {
                "General.Enabled", "General.ToggleKey", "General.FullMapKey", "General.FullMapButton", "General.FullMapMode", "General.FullMapPosition", "General.EditLayoutKey",
                "Layout.AnchorX", "Layout.AnchorY", "Layout.HeightPercent", "Layout.Aspect", "Layout.Opacity", "Layout.ResetLayout",
                "Map.RotateWithCamera", "Map.ZoomMeters", "Map.AutoZoomWhileAiming", "Map.Hillshade", "Map.ShowBoundary",
                "Markers.ShowOtherPlayers", "Markers.TeammatesOnly", "Markers.ShowOtherBalls", "Markers.ShowOwnBall", "Markers.ShowItemBoxes",
                "Markers.ShowCheckpoints", "Markers.ShowJumpPads", "Markers.EdgePointers", "Markers.RedTeamColour", "Markers.BlueTeamColour",
                "ShotRange.ShowRibbon", "ShotRange.ShowReachFan", "ShotRange.ShowFlagTick", "ShotRange.FanDirections",
                "InfoStrip.ShowDistanceToPin", "InfoStrip.ShowWind", "InfoStrip.ShowCarry", "InfoStrip.Units",
                "Advanced.MapDetailOverride", "Advanced.MapBudgetMs", "Advanced.WaterStepMetres", "Advanced.ClearMapCache", "Advanced.DebugDumpKey", "Advanced.LogTimings",
            };
            Check(new HashSet<string>(SettingsCarryOver.Moves.Select(m => m.OldSection + "." + m.OldKey)).SetEquals(v010) && SettingsCarryOver.Moves.Length == 42,
                  "every one of 0.1.0's 42 settings has exactly one move");

            warnings.Clear();
            o = new Dictionary<ConfigDefinition, string> { [D("Layout", "Opacity")] = "0.5", [D(Settings.SectionLayout, "Opacity")] = "0.7",
                                                          [D("Layout", "Aspect")] = "1", [D(Settings.SectionLayout, "Aspect")] = "1" };
            SettingsCarryOver.Apply(o, warnings);
            Check(warnings.Count == 1 && warnings[0].Contains("Opacity") && warnings[0].Contains("0.5") && warnings[0].Contains("0.7"),
                  "a different old value that loses to the new one is reported; an equal one is not");

            o = new Dictionary<ConfigDefinition, string> { [D("General", "Enabeld")] = "true", [D("Other", "Thing")] = "1" };
            Check(!SettingsCarryOver.HasOldSettings(o), "a stray line in an old section is not a 0.1.0 setting");
            o[D("Map", "ZoomMeters")] = "200";
            Check(SettingsCarryOver.HasOldSettings(o), "a 0.1.0 setting is recognised");
            SettingsCarryOver.Apply(o, warnings);
            Check(!o.ContainsKey(D("General", "Enabeld")) && o.ContainsKey(D("Other", "Thing")),
                  "stray lines in old sections go with the carry-over; other sections are left alone");

            Check(SettingsCarryOver.HasOldSections("[General]\nEnabled = true\n") && SettingsCarryOver.HasOldSections("x\n  [Advanced]  \n"),
                  "a 0.1.0 file is recognised by its section headers");
            Check(!SettingsCarryOver.HasOldSections("[1. General]\nEnabled = true\n") && !SettingsCarryOver.HasOldSections(""),
                  "a current file is not");

            string path = Path.Combine(Path.GetTempPath(), "minimap-carry-" + System.Guid.NewGuid().ToString("N") + ".cfg");
            var cfg = new ConfigFile(path, false);
            Settings.Bind(cfg);
            var bound = new HashSet<ConfigDefinition>(cfg.Keys);
            var targets = new HashSet<ConfigDefinition>(SettingsCarryOver.Moves.Select(m => D(m.NewSection, m.NewKey)));
            var addedSince010 = new HashSet<ConfigDefinition> { D(Settings.SectionMap, "ShowTreeShapes"), D(Settings.SectionMap, "ShowStructureShapes"),
                D(Settings.SectionMap, "MapStyle"), D(Settings.SectionMap, "MapStyleKey"),
                D(Settings.SectionMapBuilding, "CacheAllHoles") };
            bound.ExceptWith(addedSince010);
            Check(bound.SetEquals(targets) && SettingsCarryOver.Moves.Length == bound.Count, "every setting has exactly one move from 0.1.0 (settings added later have none)");
            File.Delete(path);

            File.WriteAllText(path,
                "[Advanced]\nLogTimings = true\n\n[General]\nFullMapMode = Toggle\nEditLayoutKey = F8\n\n" +
                "[Layout]\nAnchorX = 0.01\nAnchorY = 0.5\nHeightPercent = 36.6\nAspect = 0.75\nOpacity = 1\n\n" +
                "[Map]\nZoomMeters = 307.2\n\n[Markers]\nShowOtherBalls = true\nRedTeamColour = \n\n[ShotRange]\nShowRibbon = true\n");
            cfg = new ConfigFile(path, false);
            Settings.Bind(cfg);
            Check(Settings.LogTimings.Value && Settings.FullMapMode.Value == FullMapMode.Toggle && Settings.EditLayoutKey.Value == "F8",
                  "a 0.1.0 file keeps its switches, choices and keys");
            Check(Near(Settings.AnchorX.Value, 0.01f) && Near(Settings.AnchorY.Value, 0.5f) && Near(Settings.HeightPercent.Value, 36.6f)
                  && Near(Settings.Aspect.Value, 0.75f) && Near(Settings.Opacity.Value, 1f), "a 0.1.0 file keeps its layout");
            Check(Near(Settings.ZoomMetres.Value, 307.2f) && Settings.ShowOtherBalls.Value && Settings.ShowShotLine.Value,
                  "a 0.1.0 file keeps its zoom and renamed switches");
            string saved = File.ReadAllText(path);
            Check(!SettingsCarryOver.HasOldSections(saved) && saved.Contains("[1. General]") && saved.Contains("[9. Troubleshooting]"),
                  "the saved file has only the new sections");
            Check(File.Exists(path + ".bak") && SettingsCarryOver.HasOldSections(File.ReadAllText(path + ".bak")),
                  "the 0.1.0 file is kept as a .bak copy");

            File.AppendAllText(path, "\n[General]\nTypo = 1\n");
            File.WriteAllText(path + ".bak", "earlier");
            cfg = new ConfigFile(path, false);
            Settings.Bind(cfg);
            Check(File.ReadAllText(path + ".bak") == "earlier", "a stray line under an old section header alone does not start a carry-over");

            cfg = new ConfigFile(path, false);
            Settings.Bind(cfg);
            Check(File.ReadAllText(path + ".bak") == "earlier" && Near(Settings.ZoomMetres.Value, 307.2f),
                  "loading a current file again changes nothing and leaves the backup alone");

            File.WriteAllText(path, "[1. General]\nMapStyleKey = F9\n\n[4. Map]\nShowFoliage = true\nShowStructures = true\n");
            cfg = new ConfigFile(path, false);
            Settings.Bind(cfg);
            saved = File.ReadAllText(path);
            Check(Settings.MapStyleKey.Value == "F9" && Settings.ShowTreeShapes.Value && Settings.ShowStructureShapes.Value
                  && !saved.Contains("ShowFoliage") && !saved.Contains("ShowStructures =") && saved.Contains("ShowTreeShapes = true"),
                  "a test build's file keeps its style key and old-drawing switches under the new names, and the old lines leave the file");

            File.Delete(path);
            File.Delete(path + ".bak");
            Settings.Bind(new ConfigFile(path, false)); // later tests expect the defaults
            File.Delete(path);
        }
    }
}
