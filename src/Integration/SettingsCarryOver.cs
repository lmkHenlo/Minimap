using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace Minimap
{
    /// <summary>
    /// Moves settings saved by 0.1.0 to the sections and names 0.1.1 uses, so nobody loses them on updating.
    /// BepInEx keeps lines it doesn't recognise in a private list (its "orphaned entries"); this renames them there
    /// before the settings are bound, so BepInEx reads them as if they had always had the new names.
    /// </summary>
    internal static class SettingsCarryOver
    {
        internal struct Move
        {
            internal string OldSection, OldKey, NewSection, NewKey;
            internal bool Colour;
        }

        private static Move M(string oldSection, string oldKey, string newSection, string newKey = null, bool colour = false) =>
            new Move { OldSection = oldSection, OldKey = oldKey, NewSection = newSection, NewKey = newKey ?? oldKey, Colour = colour };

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
            M("InfoStrip", "Units", Settings.SectionInfoStrip),

            M("Advanced", "MapDetailOverride", Settings.SectionMapBuilding),
            M("Advanced", "MapBudgetMs", Settings.SectionMapBuilding),
            M("Advanced", "WaterStepMetres", Settings.SectionMapBuilding),
            M("Advanced", "ClearMapCache", Settings.SectionTroubleshooting),
            M("Advanced", "DebugDumpKey", Settings.SectionTroubleshooting),
            M("Advanced", "LogTimings", Settings.SectionTroubleshooting),
        };

        /// <summary>The section names 0.1.0 used.</summary>
        internal static readonly HashSet<string> OldSections = new HashSet<string>(Moves.Select(m => m.OldSection));

        /// <summary>
        /// Renames the 0.1.0 lines in <paramref name="orphans"/> to their new names and returns how many moved.
        /// A new name already present wins (the old line is dropped). Colours become BepInEx's RRGGBBAA form;
        /// an empty colour is dropped so the new default applies, and an invalid one is dropped with a warning.
        /// </summary>
        internal static int Apply(Dictionary<ConfigDefinition, string> orphans, List<string> warnings)
        {
            int moved = 0;
            foreach (Move m in Moves)
            {
                var oldDef = new ConfigDefinition(m.OldSection, m.OldKey);
                if (!orphans.TryGetValue(oldDef, out string value))
                    continue;
                orphans.Remove(oldDef);

                var newDef = new ConfigDefinition(m.NewSection, m.NewKey);
                if (orphans.ContainsKey(newDef))
                    continue;
                if (m.Colour)
                {
                    value = CarryColour(value, m.NewKey, warnings);
                    if (value == null)
                        continue;
                }
                orphans[newDef] = value;
                moved++;
            }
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
        /// Returns whether anything moved (the caller then saves the file so the old lines go).
        /// </summary>
        internal static bool Run(ConfigFile cfg)
        {
            string path = cfg.ConfigFilePath;
            string text;
            try
            {
                text = File.Exists(path) ? File.ReadAllText(path) : "";
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"Couldn't read the settings file to check for Minimap 0.1.0 settings ({e.Message}).");
                return false;
            }
            if (!HasOldSections(text))
                return false;

            string backup = path + ".bak";
            try
            {
                if (!File.Exists(backup))
                    File.Copy(path, backup);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogWarning($"Couldn't save a copy of the Minimap 0.1.0 settings as {Path.GetFileName(backup)} ({e.Message}).");
            }

            Dictionary<ConfigDefinition, string> orphans = null;
            try
            {
                orphans = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    ?.GetValue(cfg) as Dictionary<ConfigDefinition, string>;
            }
            catch (Exception)
            {
            }
            if (orphans == null)
            {
                Plugin.Log?.LogWarning("Couldn't carry over the settings from Minimap 0.1.0 (this BepInEx keeps them differently), so they are back to their defaults. " +
                                       $"The old settings are in {Path.GetFileName(backup)} next to the settings file.");
                return false;
            }

            var warnings = new List<string>();
            int moved = Apply(orphans, warnings);
            foreach (string w in warnings)
                Plugin.Log?.LogWarning(w);
            Plugin.Log?.LogInfo($"Moved {moved} settings from Minimap 0.1.0 to their new sections and names. The old file is kept as {Path.GetFileName(backup)}.");
            return true;
        }
    }
}
