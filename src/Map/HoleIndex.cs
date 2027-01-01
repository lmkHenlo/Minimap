using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Minimap
{
    /// <summary>The files kept of one hole (names only; all but the map may be null).</summary>
    internal sealed class HoleFiles
    {
        internal readonly string Map, Samples, Render;
        /// <summary>The view without its lava, and the lava alone.</summary>
        internal readonly string Dry, Lava;

        internal HoleFiles(string map, string samples, string render, string dry = null, string lava = null)
        {
            Dry = dry;
            Lava = lava;
            Map = map;
            Samples = samples;
            Render = render;
        }

        /// <summary>Whether all of them are still there.</summary>
        internal bool Exist(string folder, string renderFolder, Func<string, bool> exists) =>
            exists(Path.Combine(folder, Map)) && (Samples == null || exists(Path.Combine(folder, Samples))) &&
            (Render == null || exists(Path.Combine(renderFolder, Render))) &&
            (Dry == null || exists(Path.Combine(renderFolder, Dry))) && (Lava == null || exists(Path.Combine(renderFolder, Lava)));

        internal bool Same(HoleFiles other) =>
            Map == other.Map && Samples == other.Samples && Render == other.Render && Dry == other.Dry && Lava == other.Lava;
    }

    /// <summary>
    /// Which holes are saved, and in which files, so a run through every hole (<see cref="CacheRun"/>) can skip them: a
    /// hole's own file names can't be worked out before it is loaded. Kept as holes.txt beside the maps, one line a hole
    /// and look (game version, map style and detail), tab-separated. A lost or damaged list only means visiting holes again.
    /// </summary>
    internal sealed class HoleIndex
    {
        internal const string FileName = "holes.txt";
        private readonly Dictionary<string, HoleFiles> _holes = new Dictionary<string, HoleFiles>();
        private readonly object _writing = new object();

        private static string KeyOf(string look, string hole) => Clean(look) + "\t" + Clean(hole);

        private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        internal int Count => _holes.Count;

        /// <summary>Notes a saved hole; false when that is already known.</summary>
        internal bool Add(string look, string hole, HoleFiles files)
        {
            string key = KeyOf(look, hole);
            if (_holes.TryGetValue(key, out HoleFiles known) && known.Same(files))
                return false;
            _holes[key] = files;
            return true;
        }

        /// <param name="render">Whether its overhead render must be there too (not where renders can't be made).</param>
        internal bool IsSaved(string look, string hole, string folder, string renderFolder, Func<string, bool> exists, bool render) =>
            _holes.TryGetValue(KeyOf(look, hole), out HoleFiles files) && (files.Render != null || !render) && files.Exist(folder, renderFolder, exists);

        internal string Write()
        {
            var text = new StringBuilder();
            foreach (KeyValuePair<string, HoleFiles> hole in _holes)
                text.Append(hole.Key).Append('\t').Append(hole.Value.Map).Append('\t').Append(hole.Value.Samples ?? "-").Append('\t')
                    .Append(hole.Value.Render ?? "-").Append('\t').Append(hole.Value.Dry ?? "-").Append('\t').Append(hole.Value.Lava ?? "-").Append('\n');
            return text.ToString();
        }

        internal static HoleIndex Read(string text)
        {
            var index = new HoleIndex();
            foreach (string line in (text ?? "").Split('\n'))
            {
                string[] p = line.TrimEnd('\r').Split('\t');
                if (p.Length == 7 && p[2].Length > 0)
                    index._holes[p[0] + "\t" + p[1]] = new HoleFiles(p[2], Name(p[3]), Name(p[4]), Name(p[5]), Name(p[6]));
            }
            return index;
        }

        private static string Name(string file) => file == "-" ? null : file;

        internal static HoleIndex Load(string folder)
        {
            try
            {
                string path = Path.Combine(folder, FileName);
                return Read(File.Exists(path) ? File.ReadAllText(path) : null);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogInfo($"The list of saved holes could not be read ({e.Message}); it starts afresh.");
                return new HoleIndex();
            }
        }

        /// <summary>Writes the list on a worker (the last one asked for is what ends up in the file).</summary>
        internal void SaveInBackground(string folder)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(Write());
            int number = Interlocked.Increment(ref _asked);
            Workers.Run(() =>
            {
                try
                {
                    lock (_writing)
                        if (number == Volatile.Read(ref _asked)) // a newer list is on its way otherwise
                            MapCache.WriteAtomic(Path.Combine(folder, FileName), bytes);
                }
                catch (Exception e)
                {
                    Plugin.Log?.LogInfo($"The list of saved holes could not be written: {e.Message}");
                }
            });
        }

        private int _asked;
    }
}
