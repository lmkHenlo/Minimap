using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace Minimap
{
    /// <summary>
    /// Moves settings saved by 0.1.0 to the sections and names 0.2.0 uses, so nobody loses them on updating.
    /// BepInEx keeps lines it doesn't recognise in a private list (its "orphaned entries"); this renames them there
    /// before the settings are bound, so BepInEx reads them as if they had always had the new names.
    /// </summary>
    internal static class SettingsCarryOver
    {
        internal struct Move
        {
            internal string OldSection, OldKey, NewSection, NewKey;
            internal bool Colour;
            /// <summary>An old default that is better left behind: the new one applies instead.</summary>
            internal string OldDefault;
        }

        private static Move M(string oldSection, string oldKey, string newSection, string newKey = null, bool colour = false, string oldDefault = null) =>
            new Move { OldSection = oldSection, OldKey = oldKey, NewSection = newSection, NewKey = newKey ?? oldKey, Colour = colour, OldDefault = oldDefault };

        /// <summary>Every 0.1.0 setting and where it lives now.</summary>
        internal static readonly Move[] Moves =
        {
            M("General", "Enabled", Settings.SectionGeneral),
            M("General", "ToggleKey", Settings.SectionGeneral),
            M("General", "EditLayoutKey", Settings.SectionGeneral),
            M("General", "FullMapKey", Settings.SectionFullMap),
            M("General", "FullMapButton", Settings.SectionFullMap),
            M("General", "FullMapMode", Settings.SectionFullMap),
            M("General", "FullMapPosition", Settings.SectionFullMap),

            M("Layout", "AnchorX", Settings.SectionLayout),
            M("Layout", "AnchorY", Settings.SectionLayout),
            M("Layout", "HeightPercent", Settings.SectionLayout),
            M("Layout", "Aspect", Settings.SectionLayout),
            M("Layout", "Opacity", Settings.SectionLayout),
            M("Layout", "ResetLayout", Settings.SectionLayout),

            M("Map", "RotateWithCamera", Settings.SectionMap),
            M("Map", "ZoomMeters", Settings.SectionMap, "ZoomMetres"),
            M("Map", "AutoZoomWhileAiming", Settings.SectionMap),
            M("Map", "Hillshade", Settings.SectionMap),
            M("Map", "ShowBoundary", Settings.SectionMap),

            M("Markers", "ShowOwnBall", Settings.SectionMarkers),
            M("Markers", "ShowOtherPlayers", Settings.SectionMarkers),
            M("Markers", "TeammatesOnly", Settings.SectionMarkers),
            M("Markers", "ShowOtherBalls", Settings.SectionMarkers),
            M("Markers", "EdgePointers", Settings.SectionMarkers),
            M("Markers", "ShowItemBoxes", Settings.SectionMarkers),
            M("Markers", "ShowCheckpoints", Settings.SectionMarkers),
            M("Markers", "ShowJumpPads", Settings.SectionMarkers),
            M("Markers", "RedTeamColour", Settings.SectionMarkers, colour: true),
            M("Markers", "BlueTeamColour", Settings.SectionMarkers, colour: true),

            M("ShotRange", "ShowRibbon", Settings.SectionShotLine, "ShowShotLine"),
            M("ShotRange", "ShowFlagTick", Settings.SectionShotLine),
            M("ShotRange", "ShowReachFan", Settings.SectionShotLine, "ShowReachArea"),
            M("ShotRange", "FanDirections", Settings.SectionShotLine, "ReachAreaDirections"),

            M("InfoStrip", "ShowDistanceToPin", Settings.SectionInfoStrip),
            M("InfoStrip", "ShowWind", Settings.SectionInfoStrip),
            M("InfoStrip", "ShowCarry", Settings.SectionInfoStrip),
            M("InfoStrip", "Units", Settings.SectionInfoStrip, oldDefault: "Metres"),

            M("Advanced", "MapDetailOverride", Settings.SectionMapBuilding),
            M("Advanced", "MapBudgetMs", Settings.SectionMapBuilding),
            M("Advanced", "WaterStepMetres", Settings.SectionMapBuilding),
            M("Advanced", "ClearMapCache", Settings.SectionTroubleshooting),
            M("Advanced", "DebugDumpKey", Settings.SectionTroubleshooting),
            M("Advanced", "LogTimings", Settings.SectionTroubleshooting),
        };

        /// <summary>
        /// Settings saved by 0.2.0 test builds, before their final names and sections. These are moved the same way as
        /// <see cref="Moves"/> but are not 0.1.0 settings, so they leave no old section behind.
        /// </summary>
        internal static readonly Move[] TestBuildMoves =
        {
            M(Settings.SectionGeneral, "MapStyleKey", Settings.SectionMap),
            M(Settings.SectionMap, "ShowFoliage", Settings.SectionMap, "ShowTreeShapes"),
            M(Settings.SectionMap, "ShowStructures", Settings.SectionMap, "ShowStructureShapes"),
        };

        /// <summary>The section names 0.1.0 used.</summary>
        internal static readonly HashSet<string> OldSections = new HashSet<string>(Moves.Select(m => m.OldSection));

        /// <summary>
        /// Renames the 0.1.0 lines in <paramref name="orphans"/> to their new names and returns how many moved.
        /// A new name already present wins (the old line is dropped, with a warning when its value differed). Colours become
        /// BepInEx's RRGGBBAA form; an empty colour is dropped so the new default applies, and an invalid one is dropped with a
        /// warning. Any other line left under a 0.1.0 section (a typo, say) is dropped too, so the old sections leave the file.
        /// </summary>
        internal static int Apply(Dictionary<ConfigDefinition, string> orphans, List<string> warnings)
        {
            int moved = 0;
            foreach (Move m in Moves.Concat(TestBuildMoves))
            {
                var oldDef = new ConfigDefinition(m.OldSection, m.OldKey);
                if (!orphans.TryGetValue(oldDef, out string value))
                    continue;
                orphans.Remove(oldDef);
                if (m.OldDefault != null && string.Equals(value?.Trim(), m.OldDefault, StringComparison.OrdinalIgnoreCase))
                    continue;

                var newDef = new ConfigDefinition(m.NewSection, m.NewKey);
                if (orphans.TryGetValue(newDef, out string kept))
                {
                    if (kept != value)
                        warnings.Add($"{m.NewKey} = {value} under [{m.OldSection}] was ignored: [{m.NewSection}] already has {m.NewKey} = {kept}.");
                    continue;
                }
                if (m.Colour)
                {
                    value = CarryColour(value, m.NewKey, warnings);
                    if (value == null)
                        continue;
                }
                orphans[newDef] = value;
                moved++;
            }
            foreach (ConfigDefinition stray in orphans.Keys.Where(k => OldSections.Contains(k.Section)).ToList())
                orphans.Remove(stray);
            return moved;
        }

        /// <summary>A 0.1.0 hex colour as BepInEx writes colours, or null when the new default should apply.</summary>
        private static string CarryColour(string value, string settingName, List<string> warnings)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;
            if (TeamColours.TryParse(value, out UnityEngine.Color32 c))
                return $"{c.r:X2}{c.g:X2}{c.b:X2}FF";
            warnings.Add($"{settingName} '{value.Trim()}' from Minimap 0.1.0 is not a hex colour like #E8483E, so it is back to its default.");
            return null;
        }

        /// <summary>Whether BepInEx found any 0.1.0 (or test build) setting under its old name.</summary>
        internal static bool HasOldSettings(Dictionary<ConfigDefinition, string> orphans) =>
            Moves.Concat(TestBuildMoves).Any(m => orphans.ContainsKey(new ConfigDefinition(m.OldSection, m.OldKey)));

        /// <summary>Whether a settings file still has any of 0.1.0's section headers.</summary>
        internal static bool HasOldSections(string text)
        {
            foreach (string line in text.Split('\n'))
            {
                string t = line.Trim();
                if (t.Length > 2 && t[0] == '[' && t[t.Length - 1] == ']' && OldSections.Contains(t.Substring(1, t.Length - 2)))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Carries 0.1.0 settings over before <see cref="Settings.Bind"/> binds them, keeping the old file as a .bak copy.
        /// Returns whether anything changed (the caller then saves the file so the old lines go).
        /// </summary>
        internal static bool Run(ConfigFile cfg)
        {
            Dictionary<ConfigDefinition, string> orphans = null;
            try
            {
                orphans = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?.GetValue(cfg) as Dictionary<ConfigDefinition, string>;
            }
            catch (Exception)
            {
            }

            string path = cfg.ConfigFilePath;
            string backup = path + ".bak";
            if (orphans == null)
            {
                // Without BepInEx's list, the file's section headers are the only way to tell a 0.1.0 file.
                if (!ReadsAsOld(path))
                    return false;
                string kept = Backup(path, backup);
                Plugin.Log?.LogWarning("Couldn't carry over the settings from Minimap 0.1.0 (this BepInEx keeps them differently), so they are back to their defaults. " +
                                       $"The old settings are {kept}.");
                return false;
            }
            if (!HasOldSettings(orphans))
                return false;

            string where = Backup(path, backup);
            var warnings = new List<string>();
            int moved = Apply(orphans, warnings);
            foreach (string w in warnings)
                Plugin.Log?.LogWarning(w);
            Plugin.Log?.LogInfo($"Moved {moved} {(moved == 1 ? "setting" : "settings")} from an earlier Minimap version to their new sections and names. The old settings are {where}.");
            return true;
        }

        private static bool ReadsAsOld(string path)
        {
            try
            {
                return File.Exists(path) && HasOldSections(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"Couldn't read the settings file to check for Minimap 0.1.0 settings ({e.Message}).");
                return false;
            }
        }

        /// <summary>Copies the settings file to <paramref name="backup"/> unless one is there already; says where the old settings are.</summary>
        private static string Backup(string path, string backup)
        {
            string name = Path.GetFileName(backup);
            try
            {
                if (File.Exists(backup))
                    return $"in the earlier copy, {name}, next to the settings file (it was not replaced)";
                File.Copy(path, backup);
                return $"kept in {name} next to the settings file";
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"Couldn't save a copy of the Minimap 0.1.0 settings as {name} ({e.Message}).");
                return "not kept (the copy failed)";
            }
        }
    }
}
