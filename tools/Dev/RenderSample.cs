using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>Dev aid: composes a synthetic hole (curves, speckle, water, slanted boundary) to raw RGB for eyeballing and timing.</summary>
    internal static partial class Tests
    {
        internal static int Render(string outPath, int size)
        {
            var r = new MapRaster(size, size, 1f, Vector2.zero);
            var rng = new System.Random(7);
            float s = size / 256f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = y * size + x;
                float u = x / s, v = y / s;
                TerrainLayer l = TerrainLayer.Rough;
                if (Mathf.Abs(u - 128 - 30 * Mathf.Sin(v / 40f)) < 28) l = TerrainLayer.Fairway;
                if ((u - 140) * (u - 140) + (v - 200) * (v - 200) < 22 * 22) l = TerrainLayer.Green;
                if ((u - 95) * (u - 95) / 400f + (v - 120) * (v - 120) / 120f < 1) l = TerrainLayer.Sand;
                if (rng.NextDouble() < 0.02) l = TerrainLayer.Sand; // single-pixel speckle, as the game's sampler gives
                r.Layer[i] = (byte)l;
                r.Height[i] = 5f + 3f * Mathf.Sin(u / 23f) * Mathf.Cos(v / 31f) + (u > 190 ? (190 - u) * 0.3f : 0f);
                r.Sampled[i] = true;
            }
            var poly = new List<Vector2> { new Vector2(20, 10), new Vector2(236, 40), new Vector2(246, 240), new Vector2(60, 230), new Vector2(10, 120), new Vector2(20, 10) };
            for (int k = 0; k < poly.Count; k++) poly[k] *= s;
            r.DrawBoundary(poly);
            var style = new MapStyle { WaterHeight = 3f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Outlines = true, Boundary = true, Night = false };
            var output = new Color32[size * size];
            var sw = Stopwatch.StartNew();
            int steps = 0, firstPhase = (size + 63) / 64;
            long phase1 = 0;
            foreach (bool _ in r.ComposeSteps(style, output, 64))
                if (++steps == firstPhase) phase1 = sw.ElapsedMilliseconds;
            sw.Stop();
            Console.WriteLine($"composed {size}x{size} in {sw.ElapsedMilliseconds} ms (first {firstPhase} steps: {phase1} ms)");
            var bytes = new byte[size * size * 3];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Color32 c = output[(size - 1 - y) * size + x]; // north up
                int o = (y * size + x) * 3;
                bytes[o] = c.r; bytes[o + 1] = c.g; bytes[o + 2] = c.b;
            }
            File.WriteAllBytes(outPath, bytes);
            return 0;
        }
    }
}
