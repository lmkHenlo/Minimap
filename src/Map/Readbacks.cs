using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;

namespace Minimap
{
    /// <summary>
    /// Brings finished renders back from the graphics card a few MB a frame, each piece written straight to its place in
    /// memory of the mod's own, so that no frame has a whole picture to copy. The textures they are rendered into are few
    /// and used again and again. Main thread only.
    /// </summary>
    internal static class Readbacks
    {
        /// <summary>How many textures may hold a render still to be asked for: the next one waits.</summary>
        private const int MostTargets = 2;
        private const float IdleSeconds = 2f, CheckSeconds = 3f;

        private sealed class Reading
        {
            internal RenderTexture From;
            internal int Width, Height, NextRow, Open;
            internal bool Failed;
            internal BigArray<Color32> Into;
            internal Func<bool> Wanted;
            internal Action<bool> Landed;
        }

        private static readonly List<Reading> Waiting = new List<Reading>();
        private static readonly List<(RenderTexture texture, float since)> Idle = new List<(RenderTexture, float)>();
        private static int _open;

        /// <summary>No more renders for now: those made are still to be asked for.</summary>
        internal static bool Full => Waiting.Count >= MostTargets;
        /// <summary>Something is still to come.</summary>
        internal static bool Busy => Waiting.Count > 0 || _open > 0;

        /// <summary>A texture to render into (handed back by <see cref="Read"/>, or with <see cref="GiveBack"/>).</summary>
        internal static RenderTexture Target(int width, int height)
        {
            for (int k = Idle.Count - 1; k >= 0; k--)
            {
                RenderTexture t = Idle[k].texture;
                if (t == null || !t.IsCreated())
                {
                    Idle.RemoveAt(k);
                    OverheadCamera.Release(t);
                }
                else if (t.width == width && t.height == height)
                {
                    Idle.RemoveAt(k);
                    return t;
                }
            }
            // Those of another size make room: each is as big as a hole's whole map, twice over.
            if (Idle.Count >= MostTargets)
            {
                OverheadCamera.Release(Idle[0].texture);
                Idle.RemoveAt(0);
            }
            using (Hitches.Measure("making a texture for renders"))
                return OverheadCamera.NewTarget(width, height);
        }

        internal static void GiveBack(RenderTexture texture)
        {
            if (texture != null)
                Idle.Add((texture, Time.unscaledTime));
        }

        /// <summary>
        /// Reads a render back into <paramref name="into"/>, row 0 first. <paramref name="landed"/> is called once nothing more will be
        /// written there: with false if it could not be read or was no longer <paramref name="wanted"/>.
        /// </summary>
        internal static void Read(RenderTexture from, int width, int height, BigArray<Color32> into, Func<bool> wanted, Action<bool> landed)
        {
            if (into.Length < (long)width * height)
                throw new ArgumentException("The picture doesn't fit.");
            Waiting.Add(new Reading { From = from, Width = width, Height = height, Into = into, Wanted = wanted, Landed = landed });
        }

        /// <summary>Asks for the next pieces (once a frame).</summary>
        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (Waiting.Count == 0)
            {
                for (int k = Idle.Count - 1; k >= 0; k--)
                    if (now - Idle[k].since > IdleSeconds)
                    {
                        OverheadCamera.Release(Idle[k].texture);
                        Idle.RemoveAt(k);
                    }
                return;
            }
            if (_rows == Rows.Unknown)
            {
                if (!_checking)
                    Check();
                else if (now - _checkedAt > CheckSeconds)
                    Settle(Rows.OnlyAll);
                if (_rows == Rows.Unknown)
                    return;
            }
            using (Hitches.Measure(Hitches.CopyingRenders))
            {
                long left = HoleCaching.Hurrying ? HurryBytes : BytesFor(Time.unscaledDeltaTime * 1000f);
                while (Waiting.Count > 0 && left > 0)
                {
                    Reading r = Waiting[0];
                    bool wanted = !r.Failed && r.Wanted();
                    int rows = !wanted ? 0 : _rows == Rows.OnlyAll ? r.Height : RowsFor(left, r.Width, r.Height - r.NextRow);
                    if (rows > 0)
                    {
                        Ask(r, r.NextRow, rows);
                        r.NextRow += rows;
                        left -= rows * (long)r.Width * 4;
                    }
                    else
                        r.Failed = true;
                    if (r.NextRow < r.Height && !r.Failed)
                        continue;
                    // What was asked for is copied before anything rendered from now on, so the texture is free again.
                    Waiting.RemoveAt(0);
                    GiveBack(r.From);
                    r.From = null;
                    if (r.Open == 0)
                        r.Landed(!r.Failed);
                }
            }
        }

        private const long HurryBytes = 64L << 20;

        /// <summary>How much to ask for in a frame: little enough not to be noticed in it, more in longer ones, where there are fewer.</summary>
        internal static long BytesFor(float frameMs) => (long)(Mathf.Clamp(frameMs * 0.25f, 2f, 6f) * (1 << 20));

        internal static int RowsFor(long bytes, int width, int left) => (int)Math.Min(left, Math.Max(1L, bytes / (width * 4L)));

        private static void Ask(Reading r, int row, int rows)
        {
            r.Open++;
            _open++;
            Request(r.From, r.Width, _rows == Rows.FromTop ? r.Height - row - rows : row, rows, r.Into, row * r.Width, request =>
            {
                _open--;
                r.Open--;
                r.Failed |= request.hasError;
                if (r.From == null && r.Open == 0)
                    r.Landed(!r.Failed);
            });
        }

        private static unsafe void Request(RenderTexture from, int width, int y, int rows, BigArray<Color32> into, int at, Action<AsyncGPUReadbackRequest> done)
        {
            if (at < 0 || at + (long)width * rows > into.Length)
                throw new ArgumentException("The piece doesn't fit.");
            NativeArray<Color32> piece = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<Color32>(into.Pointer + at, width * rows, Allocator.None);
            AsyncGPUReadback.RequestIntoNativeArray(ref piece, from, 0, 0, width, y, rows, 0, 1, TextureFormat.RGBA32, request =>
            {
                GC.KeepAlive(into); // it is written to until now
                done(request);
            });
        }

        /// <summary>Which rows a piece of a texture holds: as asked, counted from the other end, or not to be relied on.</summary>
        internal enum Rows { Unknown, AsAsked, FromTop, OnlyAll }
        private static Rows _rows;
        private static bool _checking;
        private static float _checkedAt;
        private const int TestWidth = 4, TestHeight = 16, TestRow = 3, TestRows = 5;

        /// <summary>Reads a small picture whole and in part, to see what this graphics card gives for a part.</summary>
        internal static void Check()
        {
            if (_checking || _rows != Rows.Unknown)
                return;
            _checking = true;
            _checkedAt = Time.unscaledTime;
            RenderTexture target = null;
            Texture2D marked = null;
            try
            {
                marked = new Texture2D(TestWidth, TestHeight, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point };
                var rows = new Color32[TestWidth * TestHeight];
                for (int i = 0; i < rows.Length; i++)
                    rows[i] = new Color32((byte)(i / TestWidth * 15), (byte)(255 - i / TestWidth * 15), 0, 255);
                marked.SetPixels32(rows);
                marked.Apply(false, false);
                target = OverheadCamera.NewTarget(TestWidth, TestHeight);
                RenderTexture before = RenderTexture.active;
                Graphics.Blit(marked, target);
                RenderTexture.active = before;
                var whole = new BigArray<Color32>(TestWidth * TestHeight);
                var part = new BigArray<Color32>(TestWidth * TestRows);
                int open = 2;
                bool failed = false;
                void Landed(AsyncGPUReadbackRequest request)
                {
                    failed |= request.hasError;
                    if (--open == 0)
                        Settle(failed ? Rows.OnlyAll : Compare(whole, part, TestWidth, TestHeight, TestRow, TestRows));
                }
                Request(target, TestWidth, 0, TestHeight, whole, 0, Landed);
                Request(target, TestWidth, TestRow, TestRows, part, 0, Landed);
            }
            catch (Exception e)
            {
                Plugin.Log?.LogInfo($"Overhead renders are read back whole: reading a part failed ({e.GetType().Name}: {e.Message}).");
                Settle(Rows.OnlyAll);
            }
            finally
            {
                OverheadCamera.Release(target);
                if (marked != null)
                    UnityEngine.Object.Destroy(marked);
            }
        }

        private static void Settle(Rows rows)
        {
            if (_rows != Rows.Unknown)
                return;
            _rows = rows;
            if (rows == Rows.OnlyAll)
                Plugin.Log?.LogInfo("Overhead renders are read back whole on this graphics card, which can cause short hitches while a hole's map is made.");
        }

        internal static Rows Compare(BigArray<Color32> whole, BigArray<Color32> part, int width, int height, int row, int rows)
        {
            bool Same(int first)
            {
                for (int i = 0; i < width * rows; i++)
                {
                    Color32 a = part[i], b = whole[first * width + i];
                    if (a.r != b.r || a.g != b.g || a.b != b.b)
                        return false;
                }
                return true;
            }
            return Same(row) ? Rows.AsAsked : Same(height - row - rows) ? Rows.FromTop : Rows.OnlyAll;
        }

        /// <summary>Frees the textures (when the plugin is unloaded). Pieces still landing are seen out.</summary>
        internal static void Shutdown()
        {
            foreach (Reading r in Waiting)
                OverheadCamera.Release(r.From);
            Waiting.Clear();
            foreach ((RenderTexture texture, float _) in Idle)
                OverheadCamera.Release(texture);
            Idle.Clear();
        }
    }
}
