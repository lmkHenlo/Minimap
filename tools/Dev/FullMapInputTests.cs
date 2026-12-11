using UnityEngine.InputSystem.LowLevel;

namespace HenlosMinimap.Dev
{
    /// <summary>The full map's key and gamepad button: held, or tapped to open and close.</summary>
    internal static partial class Tests
    {
        private static void FullMapInputTests()
        {
            Check(Keys.ParseButton("LeftStickPress", out GamepadButton b) && b == GamepadButton.LeftStick, "LeftStickPress is L3");
            Check(Keys.ParseButton("rightstickpress", out b) && b == GamepadButton.RightStick, "RightStickPress is R3, any case");
            Check(Keys.ParseButton("Select", out b) && b == GamepadButton.Select, "the Input System's button names work");
            Check(Keys.ParseButton(" DpadUp ", out b) && b == GamepadButton.DpadUp, "spaces around the name are ignored");
            Check(!Keys.ParseButton("", out _) && !Keys.ParseButton("L3Button", out _), "empty or unknown names give no button");

            var hold = new FullMapInput();
            Check(!hold.Update(true, false, false, FullMapMode.Hold), "hold: closed until held");
            Check(hold.Update(true, true, true, FullMapMode.Hold) && hold.Update(true, true, false, FullMapMode.Hold), "hold: open while held");
            Check(!hold.Update(true, false, false, FullMapMode.Hold), "hold: closes on release");
            Check(!hold.Update(false, true, false, FullMapMode.Hold), "hold: never open when not allowed (editing, no hole, disabled)");

            var tap = new FullMapInput();
            Check(tap.Update(true, true, true, FullMapMode.Toggle), "toggle: a press opens");
            Check(tap.Update(true, true, false, FullMapMode.Toggle) && tap.Update(true, false, false, FullMapMode.Toggle), "toggle: stays open after release");
            Check(!tap.Update(true, true, true, FullMapMode.Toggle), "toggle: the next press closes");
            Check(!tap.Update(true, false, false, FullMapMode.Toggle), "toggle: stays closed");
            tap.Update(true, true, true, FullMapMode.Toggle);
            Check(!tap.Update(false, false, false, FullMapMode.Toggle), "toggle: closes when no longer allowed");
            Check(!tap.Update(true, false, false, FullMapMode.Toggle), "toggle: stays closed when allowed again, until pressed");
            Check(!tap.Update(false, true, true, FullMapMode.Toggle) && !tap.Update(true, false, false, FullMapMode.Toggle),
                  "toggle: a press while not allowed doesn't open it later");
            tap.Update(true, true, true, FullMapMode.Toggle);
            Check(!tap.Update(true, false, false, FullMapMode.Hold), "switching to hold mode follows the key from then on");
        }
    }
}
