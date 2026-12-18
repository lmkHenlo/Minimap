using System;
using System.Runtime.CompilerServices;

namespace Minimap
{
    /// <summary>
    /// Whether this game is hosting the lobby: it runs the server and plays on it (solo play counts). Only reads
    /// local state. If the game's networking library ever stops offering the flag, reads as not hosting.
    /// </summary>
    internal static class HostCheck
    {
        private static bool _broken;

        internal static bool Hosting
        {
            get
            {
                if (_broken)
                    return false;
                try
                {
                    return ActiveHost();
                }
                catch (Exception e)
                {
                    _broken = true;
                    Plugin.Log?.LogWarning($"Can't tell whether you are hosting ({e.GetType().Name}: {e.Message}), " +
                                           "so the shot line's charge dot stays hidden for this session.");
                    return false;
                }
            }
        }

        // Kept in its own method so a missing member fails here, inside the try, not when Hosting is compiled.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ActiveHost() => Mirror.NetworkServer.activeHost;
    }
}
