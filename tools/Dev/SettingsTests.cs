using System.IO;
using BepInEx.Configuration;

namespace HenlosMinimap.Dev
{
    /// <summary>Every setting exists with the default the design gives it.</summary>
    internal static partial class Tests
    {
        private static void SettingsTests()
        {
            string path = Path.Combine(Path.GetTempPath(), "henlosminimap-test-" + System.Guid.NewGuid().ToString("N") + ".cfg");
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
            Check(Near(Settings.ZoomMeters.Value, 160f), "zoom 160 m across");
            Check(Settings.AutoZoomWhileAiming.Value, "auto zoom on");
            Check(Settings.Hillshade.Value, "hillshade on");
            Check(Settings.ShowBoundary.Value, "boundary on");
            Check(Settings.ShowOtherPlayers.Value, "other players on");
            Check(!Settings.TeammatesOnly.Value, "teammates-only off");
            Check(!Settings.ShowOtherBalls.Value, "other balls off");
            Check(Settings.ShowOwnBall.Value, "own ball on");
            Check(Settings.ShowItemBoxes.Value && Settings.ShowCheckpoints.Value, "item boxes and checkpoints show by default");
            Check(Settings.ShowJumpPads.Value, "jump pads show by default");
            Check(Settings.EdgePointers.Value, "edge pointers on");
            Check(Settings.RedTeamColour.Value == "" && Settings.BlueTeamColour.Value == "", "team colours empty (the usual red and blue) by default");
            Check(!Settings.ShowRibbon.Value, "shot line off by default");
            Check(!Settings.ShowReachFan.Value, "reach fan off by default");
            Check(Settings.ShowFlagTick.Value, "flag tick on");
            Check(Settings.FanDirections.Value == 32, "32 fan directions");
            Check(Settings.ShowDistanceToPin.Value && Settings.ShowWind.Value && Settings.ShowCarry.Value, "info strip fields on");
            Check(Settings.Units.Value == DistanceUnit.Metres, "metres by default");
            Check(Near(Settings.MapDetailOverride.Value, 0f), "map detail is automatic (0) by default");
            Check(Near(Settings.MapBudgetMs.Value, 2f), "2 ms bake budget");
            Check(!Settings.ClearMapCache.Value, "clear-cache trigger off");
            Check(Settings.DebugDumpKey.Value == "", "no debug key by default");
            Check(!Settings.LogTimings.Value, "timing lines stay out of the log by default");

            Settings.HeightPercent.Value = 90f;
            Check(Near(Settings.HeightPercent.Value, 60f), "height is clamped to 60%");
            Settings.FanDirections.Value = 2;
            Check(Settings.FanDirections.Value == 8, "fan directions clamped to 8");

            File.Delete(path);
        }
    }
}
