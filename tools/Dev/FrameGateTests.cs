namespace HenlosMinimap.Dev
{
    /// <summary>Gates the game's input patches read: on only while the code that sets them keeps running.</summary>
    internal static partial class Tests
    {
        private static void FrameGateTests()
        {
            var gate = new FrameGate();
            Check(!gate.On(0) && !gate.On(100), "a gate never set is off");
            gate.Set(true, 10);
            Check(gate.On(10) && gate.On(11), "set on frame 10: on that frame and the next (patches run before or after the setter)");
            Check(!gate.On(12), "not refreshed for two frames (the setter stopped, e.g. an earlier step failed): off");
            gate.Set(true, 12);
            Check(gate.On(12), "refreshed again: on");
            gate.Set(false, 13);
            Check(!gate.On(13) && !gate.On(14), "set off: off");
            gate.Set(true, 20);
            Check(!gate.On(19), "a frame before it was set does not count");
        }
    }
}
