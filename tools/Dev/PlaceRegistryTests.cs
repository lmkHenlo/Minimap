using System.Collections.Generic;

namespace HenlosMinimap.Dev
{
    /// <summary>The lists the game's own Awake and OnDestroy keep for item boxes, checkpoints and jump pads.</summary>
    internal static partial class Tests
    {
        private sealed class Thing { }

        private static void PlaceRegistryTests()
        {
            var r = new PlaceRegistry<Thing>();
            var a = new Thing();
            var b = new Thing();
            int v0 = r.Version;
            r.Add(a);
            r.Add(b);
            r.Add(a);
            var copy = new List<Thing>();
            r.CopyTo(copy);
            Check(copy.Count == 2 && copy.Contains(a) && copy.Contains(b), "each object is listed once");
            Check(r.Version != v0, "adding changes the version");

            int v1 = r.Version;
            r.Add(a);
            Check(r.Version == v1, "adding one already listed changes nothing");
            r.Remove(a);
            r.CopyTo(copy);
            Check(copy.Count == 1 && copy[0] == b && r.Version != v1, "removing drops it and changes the version");
            int v2 = r.Version;
            r.Remove(a);
            r.Add(null);
            Check(r.Version == v2, "removing one not listed, or adding nothing, changes nothing");

            copy.Add(a);
            r.CopyTo(copy);
            Check(copy.Count == 1, "copying replaces what the list held");
        }
    }
}
