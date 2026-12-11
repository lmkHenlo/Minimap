using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>On a fresh install the minimap sits where the game's own HUD never is.</summary>
    internal static partial class Tests
    {
        /// <summary>
        /// The game's HUD at 16:9 (measured from 2560x1440 screenshots, 1.5.0-850), as screen fractions from the
        /// bottom-left: x, y, width, height.
        /// </summary>
        private static readonly (string name, Rect area)[] GameHud =
        {
            ("progress bar, speed and strokes (top-left)", new Rect(0f, 0.86f, 0.24f, 0.14f)),
            ("hole card and kill feed (top-right)", new Rect(0.73f, 0.78f, 0.27f, 0.22f)),
            ("control prompts like Swing Stance [HOLD] (bottom-left, room for two lines)", new Rect(0f, 0f, 0.20f, 0.10f)),
            ("speed and wind while in swing stance", new Rect(0.21f, 0.06f, 0.13f, 0.07f)),
            ("swing power meter", new Rect(0.25f, 0.13f, 0.04f, 0.41f)),
            ("item slots and angle (bottom-right)", new Rect(0.78f, 0f, 0.22f, 0.25f)),
            ("spectating Previous / Next (bottom-centre)", new Rect(0.36f, 0.05f, 0.25f, 0.07f)),
            ("score pop-up and join notices (middle-right)", new Rect(0.62f, 0.40f, 0.38f, 0.18f)),
        };

        private static void DefaultLayoutTests()
        {
            var screen = new Vector2(1920f, 1080f); // the canvas at 16:9
            Rect map = LayoutMath.ToScreen(LayoutMath.Reset(), LayoutMath.DefaultHeightPercent, 1.3333f, screen);
            // The info strip hangs under the map (or sits above it at the screen's bottom edge).
            var withStrip = new Rect(map.xMin, map.yMin - 24f, map.width, map.height + 24f);
            var fraction = new Rect(withStrip.xMin / screen.x, withStrip.yMin / screen.y, withStrip.width / screen.x, withStrip.height / screen.y);
            string clashes = "";
            foreach ((string name, Rect area) in GameHud)
                if (fraction.Overlaps(area))
                    clashes += " " + name + ";";
            Check(clashes.Length == 0, "the default spot clears the game's HUD" + clashes);
            Check(Near(Settings.AnchorX.Value, LayoutMath.Reset().x) && Near(Settings.AnchorY.Value, LayoutMath.Reset().y),
                "a fresh install starts at the same spot Reset puts it");
        }
    }
}
