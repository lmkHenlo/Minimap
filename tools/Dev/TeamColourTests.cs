using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Team marker colours: red and blue by default, each replaceable in the settings.</summary>
    internal static partial class Tests
    {
        private static void TeamColourTests()
        {
            Check(TeamColours.TryParse("#FF8000", out Color32 c) && Same(c, new Color32(255, 128, 0, 255)), "#RRGGBB parses");
            Check(TeamColours.TryParse("00ff7f", out c) && Same(c, new Color32(0, 255, 127, 255)), "RRGGBB without # parses, any case");
            Check(TeamColours.TryParse("  #102030 ", out c) && Same(c, new Color32(16, 32, 48, 255)), "spaces around the code are ignored");
            Check(!TeamColours.TryParse("#12345", out _) && !TeamColours.TryParse("#GG0000", out _) && !TeamColours.TryParse("red", out _),
                  "wrong length or non-hex characters are rejected");

            TeamColours.Apply(TeamColours.DefaultRed, TeamColours.DefaultBlue);
            Check(Same(TeamColours.Red, TeamColours.DefaultRed) && Same(TeamColours.Blue, TeamColours.DefaultBlue), "defaults are the usual red and blue");
            Check(Same(TeamColours.DefaultRed, new Color32(0xE8, 0x48, 0x3E, 255)) && Same(TeamColours.DefaultBlue, new Color32(0x3E, 0x8E, 0xEC, 255)),
                  "default red E8483E, blue 3E8EEC");

            TeamColours.Apply(new Color(1f, 1f, 0f, 1f), new Color(0f, 1f, 1f, 0.2f));
            var teammate = new MarkerState { Kind = MarkerKind.Teammate, TeamColour = 1 };
            var ball = new MarkerState { Kind = MarkerKind.OtherBall, TeamColour = 2 };
            Check(Same(MarkerLayer.ColourOf(teammate), new Color32(255, 255, 0, 255)), "a red-team marker uses the red override");
            Check(Same(MarkerLayer.ColourOf(ball), new Color32(0, 255, 255, 255)), "a blue-team ball uses the blue override, fully opaque even when the setting is see-through");
            TeamColours.Apply(TeamColours.DefaultRed, TeamColours.DefaultBlue);
            Check(Same(MarkerLayer.ColourOf(teammate), TeamColours.DefaultRed), "setting the default back restores red");
        }
    }
}
