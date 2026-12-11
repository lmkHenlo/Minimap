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

            Check(Keys.ParseKey("F7", out UnityEngine.InputSystem.Key k) && k == UnityEngine.InputSystem.Key.F7, "F7 is a key");
            Check(Keys.ParseKey(" m ", out k) && k == UnityEngine.InputSystem.Key.M, "key names ignore case and spaces");
            Check(Keys.ParseKey("Digit1", out k) && k == UnityEngine.InputSystem.Key.Digit1, "the 1 key is Digit1");
            Check(!Keys.ParseKey("1", out _), "a bare number is not a key (it would be the enum value 1, Space)");
            Check(!Keys.ParseKey("200", out _) && !Keys.ParseKey("-3", out _), "out-of-range numbers are not keys");
            Check(!Keys.ParseKey("None", out _) && !Keys.ParseKey("", out _) && !Keys.ParseKey("Banana", out _), "None, empty and unknown names give no key");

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
