using System;
using System.Threading;

namespace Minimap
{
    /// <summary>
    /// Runs the mod's work off the main thread, on threads that give way to the game's own: on a processor with few cores
    /// they would otherwise take turns with it.
    /// </summary>
    internal static class Workers
    {
        internal static void Run(Action work) => ThreadPool.QueueUserWorkItem(_ =>
        {
            Thread me = Thread.CurrentThread;
            ThreadPriority before = ThreadPriority.Normal;
            bool lowered = false;
            try
            {
                before = me.Priority;
                me.Priority = ThreadPriority.BelowNormal;
                lowered = true;
            }
            catch (Exception) { /* not possible here: it runs as it is */ }
            try
            {
                work();
            }
            finally
            {
                if (lowered)
                    me.Priority = before; // the thread goes back to the pool, which others use too
            }
        });
    }
}
