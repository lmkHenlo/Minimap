using System.Linq;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>The info strip in the game's HUD style: badge layout, fallback badge shapes, wind text, game members.</summary>
    internal static partial class Tests
    {
        private static void HudStyleTests()
        {
            // The game's parts are measured against its badge background and scaled into ours.
            var bg = new Rect(-50f, -50f, 100f, 100f);
            BadgeLayout.Fit(new Rect(-40f, -35f, 80f, 60f), bg, 20f, out Vector2 size, out Vector2 offset);
            Check(Mathf.Approximately(size.x, 16f) && Mathf.Approximately(size.y, 12f), $"part size scales with the badge ({size})");
            Check(Mathf.Approximately(offset.x, 0f) && Mathf.Approximately(offset.y, -1f), $"part keeps its place in the badge ({offset})");
            BadgeLayout.Fit(new Rect(-40f, -35f, 80f, 60f), new Rect(0f, 0f, 0f, 0f), 20f, out size, out _);
            Check(Mathf.Approximately(size.x, 20f) && Mathf.Approximately(size.y, 20f), $"an empty background falls back to the whole badge ({size})");

            // Fallback badge, in the icon sheet's units (y down).
            Ink("wind disc: filled middle", Icon.WindDisc, 0f, 0f, 'w');
            Ink("wind disc: filled near the edge", Icon.WindDisc, 1.05f, 0f, 'w');
            Ink("wind disc: round (corner empty)", Icon.WindDisc, 1.1f, 1.1f, ' ');
            Ink("wind arrow: head", Icon.WindArrow, 0f, -0.5f, 'w');
            Ink("wind arrow: shaft", Icon.WindArrow, 0f, 0.5f, 'w');
            Ink("wind arrow: beside the shaft is empty", Icon.WindArrow, 0.45f, 0.5f, ' ');
            Ink("wind arrow: beside the tip is empty", Icon.WindArrow, 0.4f, -0.75f, ' ');
            Ink("wind arrow outline: covers the arrow", Icon.WindArrowOutline, 0f, 0.5f, 'w');
            Ink("wind arrow outline: reaches past the shaft", Icon.WindArrowOutline, 0.34f, 0.5f, 'w');
            Ink("wind arrow outline: still an arrow", Icon.WindArrowOutline, 0.6f, 0.6f, ' ');

            Check(InfoStrip.WindText(0, DistanceUnit.Metres) == "CALM", "no wind reads CALM");
            Check(InfoStrip.WindText(29, DistanceUnit.Metres) == Units.FormatWind(29, DistanceUnit.Metres),
                  $"wind text has no padding for the old arrow ('{InfoStrip.WindText(29, DistanceUnit.Metres)}')");

            foreach (string member in new[] { "windSpeedLabel", "background", "arrow", "arrowOutline" })
                Check(GameAccess.Needs.Any(n => n.Type == "WindInfoUi" && n.Member == member && n.Feature == GameAccess.HudStyleFeature),
                      $"WindInfoUi.{member} is checked at startup");
        }
    }
}
