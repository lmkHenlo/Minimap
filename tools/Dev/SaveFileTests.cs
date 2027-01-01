using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>
    /// Saved maps survive a quit mid-save (written to a temp file, then moved into place), and a damaged saved map
    /// is rebuilt without moving every later load of the session onto the main thread.
    /// </summary>
    internal static partial class Tests
    {
        private static void SaveFileTests()
        {
            string dir = Path.Combine(Path.GetTempPath(), "hm_atomic_" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(dir, "sub", "map.png");
            MapCache.WriteAtomic(path, new byte[] { 1, 2, 3 });
            Check(File.Exists(path) && File.ReadAllBytes(path).Length == 3, "a save creates its folder and file");
            MapCache.WriteAtomic(path, new byte[] { 9, 9 });
            Check(File.ReadAllBytes(path).Length == 2 && File.ReadAllBytes(path)[0] == 9, "a save replaces the old file");
            Check(Directory.GetFiles(Path.GetDirectoryName(path)).Length == 1, "no temp file is left behind");
            Directory.Delete(dir, true);

            Check(MapLoad.IsRuntimeError(new TypeLoadException()) && MapLoad.IsRuntimeError(new MissingMethodException())
                  && MapLoad.IsRuntimeError(new DllNotFoundException()) && MapLoad.IsRuntimeError(new EntryPointNotFoundException())
                  && MapLoad.IsRuntimeError(new NotSupportedException()) && MapLoad.IsRuntimeError(new TypeInitializationException("t", null)),
                  "a missing type, method, library or feature means this runtime can't decode on a worker");
            Check(!MapLoad.IsRuntimeError(new InvalidDataException()) && !MapLoad.IsRuntimeError(new EndOfStreamException())
                  && !MapLoad.IsRuntimeError(new IOException()), "bad data or a file error is about that file, not the runtime");

            const int w = 7, h = 5;
            BigArray<Color32> src = new Color32[w * h];
            byte[] cut = TestPng(src, w, h, 0, true);
            Array.Resize(ref cut, cut.Length - 30);
            string damaged = Path.Combine(Path.GetTempPath(), "hm_damaged_" + Guid.NewGuid().ToString("N") + ".png");
            File.WriteAllBytes(damaged, cut);
            MapLoad load = MapLoad.Start(damaged, w, h);
            var wait = Stopwatch.StartNew();
            while (!load.Done && wait.ElapsedMilliseconds < 5000) System.Threading.Thread.Sleep(1);
            Check(load.Done && load.Pixels == null && !load.Missing && load.Error != null && !load.RuntimeFailure,
                  "a cut-off saved map is refused as damaged, not as a runtime that can't decode");
            File.Delete(damaged);
        }
    }
}
