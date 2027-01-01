using System;

namespace Minimap.Dev
{
    /// <summary>Per-frame steps: one that throws is turned off for the session, reported once, and the rest still run.</summary>
    internal static partial class Tests
    {
        private static void GuardedStepTests()
        {
            int reports = 0, resets = 0, runs = 0;
            string reported = null;
            Action<string> report = m => { reports++; reported = m; };
            bool fail = true;
            var bad = new GuardedStep("drawing the minimap", () => { runs++; if (fail) throw new InvalidOperationException("boom"); }, () => resets++);
            var good = new GuardedStep("tracking players", () => runs++);

            Check(!bad.Run(report) && bad.Off, "a step that throws is turned off");
            Check(reports == 1 && reported.Contains("drawing the minimap") && reported.Contains("boom"), "and reported once with its name and the error");
            Check(resets == 1, "and its clean-up runs");
            fail = false;
            int before = runs;
            Check(!bad.Run(report) && runs == before && reports == 1 && resets == 1, "an off step never runs or reports again");
            Check(good.Run(report) && good.Run(report) && !good.Off, "a step that works keeps running");

            // A list runs every step it holds, in order (Dec 21: steps picked by number left new ones out).
            string order = "";
            bool ready = false;
            var list = new[] { new GuardedStep("a", () => order += "a"), new GuardedStep("b", () => order += "b").When(() => ready),
                               new GuardedStep("c", () => { order += "c"; throw new Exception("c"); }), new GuardedStep("d", () => order += "d") };
            GuardedStep.RunAll(list, _ => { });
            ready = true;
            GuardedStep.RunAll(list, _ => { });
            Check(order == "acdabd", "steps: all of a list run, those with a condition while it holds, a failed one no more");

            var badReset = new GuardedStep("layout editing", () => throw new Exception("a"), () => throw new Exception("b"));
            Check(!badReset.Run(report) && badReset.Off && reports == 3, "a clean-up that also throws is reported, not thrown");
        }
    }
}
