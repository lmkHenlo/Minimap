using System;

namespace Minimap
{
    /// <summary>
    /// One of the plugin's per-frame steps. If it throws (for example a game member it reads was renamed in an
    /// update), it is reported once with its name, its clean-up runs, and it is turned off for the session, so the
    /// error isn't logged every frame and the steps after it still run.
    /// </summary>
    internal sealed class GuardedStep
    {
        internal readonly string Name;
        private readonly Action _body;
        private readonly Action _onFail;

        internal bool Off { get; private set; }
        private Func<bool> _when;

        /// <summary>Runs only while this holds (for example the game members it needs are there). Returns itself.</summary>
        internal GuardedStep When(Func<bool> when)
        {
            _when = when;
            return this;
        }

        /// <summary>Runs every step of a list, in its order.</summary>
        internal static void RunAll(GuardedStep[] steps, Action<string> report)
        {
            foreach (GuardedStep step in steps)
                step.Run(report);
        }

        internal GuardedStep(string name, Action body, Action onFail = null)
        {
            Name = name;
            _body = body;
            _onFail = onFail;
        }

        /// <summary>Runs the step (timed by Hitches); false when it is off, not to run now, or has just failed.</summary>
        internal bool Run(Action<string> report)
        {
            if (Off || (_when != null && !_when()))
                return false;
            try
            {
                using (Hitches.Measure(Name)) _body();
                return true;
            }
            catch (Exception e)
            {
                Off = true;
                report($"Turned off for this session: {Name} failed ({e.GetType().Name}: {e.Message}).\n{e.StackTrace}");
                if (_onFail != null)
                {
                    try { _onFail(); }
                    catch (Exception cleanup) { report($"Cleaning up after {Name} also failed ({cleanup.GetType().Name}: {cleanup.Message})."); }
                }
                return false;
            }
        }
    }
}
