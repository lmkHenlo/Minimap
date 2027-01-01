using System;
using System.Runtime.CompilerServices;

namespace Minimap
{
    /// <summary>The physics layers the cover sampler casts against: tree leaves, solid scenery and raised terrain pieces.</summary>
    internal readonly struct CoverMasks
    {
        internal readonly int Foliage, Solid, Raised;

        internal CoverMasks(int foliage, int solid, int raised)
        {
            Foliage = foliage;
            Solid = solid;
            Raised = raised;
        }
    }

    /// <summary>Reads the game's layer settings for trees and structures; if they can't be read the feature is off for the session.</summary>
    internal static class CoverLayers
    {
        private static bool _broken;
        /// <summary>The game's layers couldn't be read: <see cref="Current"/> stays empty for the session.</summary>
        private static bool _readFailed;
        private static bool _reportedMissing;
        private static bool _hasCache;
        private static int _cacheGeneration;
        private static CoverMasks _cache;

        /// <summary>Test hook: stands in for the game read; returning null means the game isn't loaded.</summary>
        internal static Func<CoverMasks?> TestReader;

        /// <summary>Whether trees and structures can be drawn: no missing game member, no earlier failure, and all three layers exist.</summary>
        internal static bool Works
        {
            get
            {
                if (_broken || !GameAccess.FeatureWorks(GameAccess.CoverFeature))
                    return false;
                CoverMasks m = Current;
                return !_broken && m.Solid != 0 && m.Foliage != 0 && m.Raised != 0;
            }
        }

        /// <summary>
        /// The masks for this hole; read from the game once per hole, since it is asked once per map or tile build. Still
        /// read after the sampled trees and structures are turned off by a failure of their own (the overhead renders use
        /// the masks too); empty for the session once reading them has failed.
        /// </summary>
        internal static CoverMasks Current
        {
            get
            {
                if (_hasCache && _cacheGeneration == HoleContext.Generation)
                    return _cache;
                CoverMasks masks = default;
                if (!_readFailed)
                {
                    try
                    {
                        CoverMasks? read = TestReader != null ? TestReader() : ReadGame();
                        if (read == null)
                            return default; // the game isn't loaded yet: not a failure, and not cached, so the next call retries
                        masks = read.Value;
                    }
                    catch (Exception e)
                    {
                        _readFailed = true;
                        Disable($"Can't read the game's layers ({e.GetType().Name}: {e.Message}), so trees and structures are not drawn on the map.");
                        return default;
                    }
                }
                _cache = masks;
                _cacheGeneration = HoleContext.Generation;
                _hasCache = true;
                return masks;
            }
        }

        /// <summary>
        /// Called when a hole's map starts to be built: if trees or structures are wanted but the game's layers are
        /// unavailable or missing, says so once per session. Returns whether it said so.
        /// </summary>
        internal static bool ReportMissingLayers(bool wanted)
        {
            // A failure or a missing game member has already been reported in its own words.
            if (!wanted || _reportedMissing || _broken || !GameAccess.FeatureWorks(GameAccess.CoverFeature))
                return false;
            CoverMasks m = Current;
            if (_broken || (m.Solid != 0 && m.Foliage != 0 && m.Raised != 0))
                return false;
            _reportedMissing = true;
            Plugin.Log?.LogWarning("Trees and structures are off: the game's layers couldn't be found.");
            return true;
        }

        /// <summary>The solid scenery is whatever blocks explosions except the terrain and its additions; the additions are the raised pieces.</summary>
        internal static CoverMasks From(int foliageMask, int explosionOccludersMask, int terrainMask, int terrainAdditionLayer)
        {
            if (terrainAdditionLayer < 0 || terrainAdditionLayer > 31)
                return default;
            int raised = 1 << terrainAdditionLayer;
            return new CoverMasks(foliageMask, explosionOccludersMask & ~terrainMask & ~raised, raised);
        }

        /// <summary>Turns trees and structures off until the game restarts, and says why once.</summary>
        internal static void Disable(string reason)
        {
            if (_broken)
                return;
            _broken = true;
            Plugin.Log?.LogWarning(reason);
        }

        /// <summary>Test hook: forgets any failure and cached masks.</summary>
        internal static void ResetForTests()
        {
            _broken = false;
            _readFailed = false;
            _reportedMissing = false;
            _hasCache = false;
            TestReader = null;
        }

        /// <summary>Test hook: pretends the game gave these masks for the current hole.</summary>
        internal static void SetForTests(CoverMasks masks)
        {
            _cache = masks;
            _cacheGeneration = HoleContext.Generation;
            _hasCache = true;
        }

        // Kept in its own method so a missing member fails here, inside the try, not when Current is compiled.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CoverMasks? ReadGame()
        {
            LayerSettings s = GameManager.LayerSettings;
            if (s == null)
                return null;
            return From(s.FoliageMask.value, s.ExplosionOccludersMask.value, s.TerrainMask.value, s.TerrainAdditionLayer);
        }
    }
}
