using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap
{
    /// <summary>How a hole's map is drawn.</summary>
    internal struct MapStyle
    {
        internal float WaterHeight;
        internal OutOfBoundsHazard WaterType;
        internal bool Hillshade;
        internal bool Outlines;
        internal bool Boundary;
        internal bool Night;
    }

    /// <summary>
    /// A hole's ground as a grid (row 0 = south edge, column 0 = west edge, matching a Unity texture's
    /// bottom-left origin) and the compositor that turns it into colours. Pure: no engine calls.
    /// </summary>
    internal sealed class MapRaster
    {
        internal const byte NoTerrain = 255;

        internal readonly int Width;
        internal readonly int Rows;
        internal readonly float MetresPerPixel;
        /// <summary>World x/z of the south-west corner of pixel (0, 0).</summary>
        internal readonly Vector2 OriginWorld;

        /// <summary>The ground type per pixel, as (byte)TerrainLayer, or <see cref="NoTerrain"/>.</summary>
        internal readonly byte[] Layer;
        internal readonly float[] Height;
        internal readonly bool[] Sampled;

        private readonly bool[] _boundary;
        private readonly List<Vector2[]> _polygons = new List<Vector2[]>();
        private readonly List<float> _crossings = new List<float>();

        // Light from the north-west, 45 degrees up (x = east, y = up, z = north).
        private const float LightX = -0.5f, LightY = 0.70710678f, LightZ = 0.5f;
        private const float OutlineBlend = 0.35f;

        internal MapRaster(int width, int rows, float metresPerPixel, Vector2 originWorld)
        {
            Width = width;
            Rows = rows;
            MetresPerPixel = metresPerPixel;
            OriginWorld = originWorld;
            Layer = new byte[width * rows];
            Height = new float[width * rows];
            Sampled = new bool[width * rows];
            _boundary = new bool[width * rows];
        }

        /// <summary>The world x/z at the centre of pixel (x, y).</summary>
        internal Vector2 PixelCentreWorld(int x, int y) =>
            OriginWorld + new Vector2((x + 0.5f) * MetresPerPixel, (y + 0.5f) * MetresPerPixel);

        /// <summary>
        /// Adds one closed boundary polygon (world x/z). Its outline is marked for drawing, and every pixel
        /// outside all polygons (even-odd rule) is drawn as out of bounds.
        /// </summary>
        internal void DrawBoundary(IReadOnlyList<Vector2> polylineWorld)
        {
            if (polylineWorld == null || polylineWorld.Count < 2)
                return;
            var px = new Vector2[polylineWorld.Count];
            for (int i = 0; i < px.Length; i++)
                px[i] = (polylineWorld[i] - OriginWorld) / MetresPerPixel;
            _polygons.Add(px);
            for (int i = 0; i + 1 < px.Length; i++)
                MarkLine(px[i], px[i + 1]);
            if (px[0] != px[px.Length - 1])
                MarkLine(px[px.Length - 1], px[0]);
        }

        /// <summary>Forgets the boundary polygons, so they can be drawn again for a new composition.</summary>
        internal void ClearBoundary()
        {
            _polygons.Clear();
            System.Array.Clear(_boundary, 0, _boundary.Length);
        }

        private void MarkLine(Vector2 a, Vector2 b)
        {
            int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) * 2f));
            for (int s = 0; s <= steps; s++)
            {
                Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
                if (x >= 0 && y >= 0 && x < Width && y < Rows)
                    _boundary[y * Width + x] = true;
            }
        }

        /// <summary>Composes the map into <paramref name="output"/> (length Width x Rows), yielding after each batch of rows.</summary>
        internal IEnumerable<bool> ComposeSteps(MapStyle style, Color32[] output, int rowsPerStep)
        {
            if (rowsPerStep < 1)
                rowsPerStep = 1;
            var inside = new bool[Width];
            Color32 waterColour = Palette.Water(style.WaterType, style.Night);
            Color32 shoreColour = Lighten(waterColour, 0.35f);
            Color32 boundaryColour = Palette.Boundary;
            Color32 oobColour = Palette.OutOfBounds;

            int done = 0;
            for (int y = 0; y < Rows; y++)
            {
                FillInside(y, inside);
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x;
                    output[i] = Pixel(x, y, i, style, inside[x], waterColour, shoreColour, boundaryColour, oobColour);
                }
                if (++done == rowsPerStep)
                {
                    done = 0;
                    yield return true;
                }
            }
            if (done > 0)
                yield return true;
        }

        private Color32 Pixel(int x, int y, int i, MapStyle style, bool insideBounds,
                              Color32 waterColour, Color32 shoreColour, Color32 boundaryColour, Color32 oobColour)
        {
            if (style.Boundary && _boundary[i])
                return boundaryColour;
            if (!insideBounds || !Sampled[i] || Layer[i] == NoTerrain)
                return oobColour;

            if (IsWater(i, style))
                return IsShore(x, y, style) ? shoreColour : waterColour;

            Color32 c = Palette.ForLayer((TerrainLayer)Layer[i], style.Night);
            if (style.Hillshade)
                c = Scale(c, Shade(x, y));
            if (style.Outlines && LayerChanges(x, y, i))
                c = Blend(c, boundaryColour, OutlineBlend);
            return c;
        }

        private bool IsWater(int i, MapStyle style) => Sampled[i] && Layer[i] != NoTerrain && Height[i] < style.WaterHeight;

        private bool IsShore(int x, int y, MapStyle style)
        {
            return (x > 0 && !IsWaterAt(x - 1, y, style)) || (x + 1 < Width && !IsWaterAt(x + 1, y, style)) ||
                   (y > 0 && !IsWaterAt(x, y - 1, style)) || (y + 1 < Rows && !IsWaterAt(x, y + 1, style));
        }

        private bool IsWaterAt(int x, int y, MapStyle style)
        {
            int i = y * Width + x;
            return !Sampled[i] || Layer[i] == NoTerrain || IsWater(i, style);
        }

        private bool LayerChanges(int x, int y, int i)
        {
            byte l = Layer[i];
            return (x > 0 && Differs(i - 1, l)) || (x + 1 < Width && Differs(i + 1, l)) ||
                   (y > 0 && Differs(i - Width, l)) || (y + 1 < Rows && Differs(i + Width, l));
        }

        private bool Differs(int j, byte layer) => Sampled[j] && Layer[j] != NoTerrain && Layer[j] != layer;

        /// <summary>clamp(1 + 0.6 n.L - 0.6 L.y, 0.75, 1.15) with n from central differences.</summary>
        private float Shade(int x, int y)
        {
            float hw = HeightAt(x - 1, y), he = HeightAt(x + 1, y);
            float hs = HeightAt(x, y - 1), hn = HeightAt(x, y + 1);
            float span = 2f * MetresPerPixel;
            float nx = -(he - hw) / span, ny = 1f, nz = -(hn - hs) / span;
            float len = Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
            float dot = (nx * LightX + ny * LightY + nz * LightZ) / len;
            return Mathf.Clamp(1f + 0.6f * dot - 0.6f * LightY, 0.75f, 1.15f);
        }

        private float HeightAt(int x, int y)
        {
            x = Mathf.Clamp(x, 0, Width - 1);
            y = Mathf.Clamp(y, 0, Rows - 1);
            return Height[y * Width + x];
        }

        /// <summary>Marks which pixels of row <paramref name="y"/> are inside the boundary polygons (even-odd).</summary>
        private void FillInside(int y, bool[] inside)
        {
            if (_polygons.Count == 0)
            {
                for (int x = 0; x < Width; x++) inside[x] = true;
                return;
            }
            float py = y + 0.5f;
            _crossings.Clear();
            foreach (Vector2[] poly in _polygons)
            {
                int n = poly.Length;
                for (int k = 0; k < n; k++)
                {
                    Vector2 a = poly[k], b = poly[(k + 1) % n];
                    if ((a.y > py) == (b.y > py))
                        continue;
                    _crossings.Add(a.x + (py - a.y) / (b.y - a.y) * (b.x - a.x));
                }
            }
            _crossings.Sort();
            int c = 0;
            bool isInside = false;
            for (int x = 0; x < Width; x++)
            {
                float px = x + 0.5f;
                while (c < _crossings.Count && _crossings[c] <= px)
                {
                    isInside = !isInside;
                    c++;
                }
                inside[x] = isInside;
            }
        }

        private static Color32 Scale(Color32 c, float f) =>
            new Color32(ToByte(c.r * f), ToByte(c.g * f), ToByte(c.b * f), c.a);

        private static Color32 Blend(Color32 a, Color32 b, float t) =>
            new Color32(ToByte(a.r + (b.r - a.r) * t), ToByte(a.g + (b.g - a.g) * t), ToByte(a.b + (b.b - a.b) * t), a.a);

        private static Color32 Lighten(Color32 c, float t) => Blend(c, new Color32(255, 255, 255, 255), t);

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v), 0, 255);
    }
}
