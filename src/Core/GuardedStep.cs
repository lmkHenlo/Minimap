using System;

namespace HenlosMinimap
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

        internal GuardedStep(string name, Action body, Action onFail = null)
        {
            Name = name;
            _body = body;
            _onFail = onFail;
        }

        /// <summary>Runs the step (timed by Hitches); false when it is off or has just failed.</summary>
        internal bool Run(Action<string> report)
        {
            if (Off)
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
