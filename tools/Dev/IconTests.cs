using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>
    /// The icon set from the chosen sheet: each icon checked in the sheet's units (x right, y down, the sprite spans
    /// -1.2..1.2), and the colours and sprites each marker gets.
    /// </summary>
    internal static partial class Tests
    {
        private static void IconTests()
        {
            Ink("you: white body", Icon.You, 0f, 0f, 'w');
            Ink("you: notch is cut out", Icon.You, 0f, 0.62f, ' ');
            Ink("you: tip is outlined", Icon.You, 0f, -0.92f, 'k');
            Ink("you: nothing beside the arrow", Icon.You, 0.9f, 0f, ' ');

            Ink("player: white body", Icon.Player, 0f, 0.1f, 'w');
            Ink("player: tip is outlined", Icon.Player, 0f, -0.85f, 'k');
            Ink("player: nothing beside the tip", Icon.Player, 0.7f, -0.7f, ' ');

            Ink("flag: white disc", Icon.Flag, 0.4f, 0.4f, 'w');
            Ink("flag: black pole", Icon.Flag, -0.26f, 0.3f, 'k');
            Ink("flag: black pennant", Icon.Flag, 0.1f, -0.32f, 'k');
            Ink("flag: black rim", Icon.Flag, 0.95f, 0f, 'k');
            Ink("flag: nothing outside the disc", Icon.Flag, 1.1f, 0f, ' ');

            Ink("tee: white top", Icon.Tee, 0.6f, -0.6f, 'w');
            Ink("tee: white stem", Icon.Tee, 0f, 0.3f, 'w');
            Ink("tee: nothing beside the stem", Icon.Tee, 0.5f, 0.5f, ' ');
            Ink("tee: outlined foot", Icon.Tee, 0f, 0.98f, 'k');

            Ink("crate: white top", Icon.Crate, 0f, -0.5f, 'w');
            Ink("crate: white left face", Icon.Crate, -0.4f, 0.2f, 'w');
            Ink("crate: black middle edge", Icon.Crate, 0f, 0.4f, 'k');
            Ink("crate: outlined right side", Icon.Crate, 0.88f, 0f, 'k');
            Ink("crate: nothing outside", Icon.Crate, 1f, 0f, ' ');
            Color32 face = Sprites.IconPixel(Icon.Crate, 0.4f, 0.2f);
            Check(face.a == 255 && face.r == face.g && face.g == face.b && face.r > 170 && face.r < 200,
                  $"crate: right face is a 72% grey, so it shades whatever the tint is ({face})");

            Ink("jump pad: plate", Icon.JumpPad, 0f, 0.5f, 'w');
            Ink("jump pad: black chevron tip", Icon.JumpPad, 0f, -0.15f, 'k');
            Ink("jump pad: chevron as thin as the rim", Icon.JumpPad, 0f, -0.25f, 'w');
            Ink("jump pad: black rim", Icon.JumpPad, 0.7f, 0.3f, 'k');
            Ink("jump pad: square back corner, like the game's pad", Icon.JumpPad, 0.7f, 0.7f, 'k');
            Ink("jump pad: pointed front (empty beside the point)", Icon.JumpPad, 0.6f, -0.7f, ' ');
            Ink("jump pad: nothing outside", Icon.JumpPad, 0.85f, 0f, ' ');

            Ink("straight-up pad: plate centre", Icon.JumpPadUp, 0f, 0f, 'w');
            Ink("straight-up pad: black ring", Icon.JumpPadUp, 0.24f, 0f, 'k');
            Ink("straight-up pad: plate between ring and rim", Icon.JumpPadUp, 0.45f, 0f, 'w');
            Ink("straight-up pad: black rim", Icon.JumpPadUp, 0.7f, 0f, 'k');
            Ink("straight-up pad: a rounded square, no point", Icon.JumpPadUp, 0.7f, 0.7f, 'k');
            Ink("straight-up pad: nothing outside", Icon.JumpPadUp, 0.9f, 0f, ' ');

            // Colours: the flag black and white; boxes and pads matched to the game.
            Colour("flag is white", MarkerKind.Flag, 0, 255, 255, 255);
            Colour("jump pad is the game's amber", MarkerKind.JumpPad, 0, 255, 188, 28);
            Colour("straight-up pad is the game's amber", MarkerKind.JumpPadUp, 0, 255, 188, 28);
            Colour("regular box is blue-violet", MarkerKind.ItemBox, 0, 166, 130, 250);
            Colour("mobility box is salmon orange", MarkerKind.ItemBox, 1, 242, 146, 108);
            Colour("jump box is yellow-orange", MarkerKind.ItemBox, 2, 255, 198, 70);

            // Sprites: you, other players and the tee each get their own shape.
            int you = MarkerLayer.SpriteId(MarkerKind.LocalArrow), mate = MarkerLayer.SpriteId(MarkerKind.Teammate);
            Check(you != mate, "other players are triangles, not your arrow");
            Check(MarkerLayer.SpriteId(MarkerKind.Opponent) == mate, "opponents use the same triangle as teammates");
            int tee = MarkerLayer.SpriteId(MarkerKind.Tee);
            Check(tee != MarkerLayer.SpriteId(MarkerKind.OtherBall) && tee != you && tee != mate, "the tee is a tee peg of its own");
        }

        private static void Ink(string name, Icon icon, float x, float y, char want)
        {
            Color32 c = Sprites.IconPixel(icon, x, y);
            char got = c.a == 0 ? ' ' : c.r > 240 && c.g > 240 && c.b > 240 ? 'w' : c.r < 40 && c.g < 40 && c.b < 40 ? 'k' : '?';
            Check(got == want, $"{name} (wanted '{want}', got '{got}' {c})");
        }

        private static void Colour(string name, MarkerKind kind, byte variant, byte r, byte g, byte b)
        {
            Color32 c = MarkerLayer.ColourOf(new MarkerState { Kind = kind, Variant = variant });
            Check(c.r == r && c.g == g && c.b == b, $"{name} ({c})");
        }
    }
}
