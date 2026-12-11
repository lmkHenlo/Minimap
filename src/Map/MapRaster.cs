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

        /// <summary>Distance in pixels from each pixel centre to the nearest boundary line (capped).</summary>
        private readonly float[] _lineDist;
        /// <summary>The ground types after removing single-pixel speckle.</summary>
        private readonly byte[] _clean;
        /// <summary>What each pixel shows after clean-up: its ground type, or <see cref="WaterClass"/>.</summary>
        private readonly short[] _class;
        private const short WaterClass = 256;
        private readonly List<Vector2[]> _polygons = new List<Vector2[]>();
        private readonly List<float> _crossings = new List<float>();

        // Light from the north-west, 45 degrees up (x = east, y = up, z = north).
        private const float LightX = -0.5f, LightY = 0.70710678f, LightZ = 0.5f;
        private const float OutlineBlend = 0.35f;
        /// <summary>Half the boundary line's solid width, in pixels; it fades over the next pixel.</summary>
        private const float LineHalfWidth = 0.6f;
        private const float FarFromLine = 1000f;
        /// <summary>Sub-samples per pixel side on edges (4 x 4 = 16 per edge pixel).</summary>
        private const int Sub = 4;
        /// <summary>A sub-sample is on an outline where the two strongest ground types are this close.</summary>
        private const float OutlineMargin = 0.3f;

        internal MapRaster(int width, int rows, float metresPerPixel, Vector2 originWorld)
        {
            Width = width;
            Rows = rows;
            MetresPerPixel = metresPerPixel;
            OriginWorld = originWorld;
            Layer = new byte[width * rows];
            Height = new float[width * rows];
            Sampled = new bool[width * rows];
            _lineDist = new float[width * rows];
            _clean = new byte[width * rows];
            _class = new short[width * rows];
            for (int i = 0; i < _lineDist.Length; i++) _lineDist[i] = FarFromLine;
        }

        /// <summary>The world x/z at the centre of pixel (x, y).</summary>
        internal Vector2 PixelCentreWorld(int x, int y) =>
            OriginWorld + new Vector2((x + 0.5f) * MetresPerPixel, (y + 0.5f) * MetresPerPixel);

        /// <summary>
        /// Adds one closed boundary polygon (world x/z). Its outline is drawn as a soft line, and every pixel
        /// outside all polygons (even-odd rule) is drawn as out of bounds, with a soft edge.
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
            for (int i = 0; i < _lineDist.Length; i++) _lineDist[i] = FarFromLine;
        }

        /// <summary>Records, for pixels within two pixels of the segment, their distance to it.</summary>
        private void MarkLine(Vector2 a, Vector2 b)
        {
            const int reach = 2;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x)) - reach);
            int x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x)) + reach);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y)) - reach);
            int y1 = Mathf.Min(Rows - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y)) + reach);
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            // Long diagonal segments would make the box large; walk along them in short pieces instead.
            if ((x1 - x0) * (y1 - y0) > 400 && len2 > 64f)
            {
                int pieces = Mathf.CeilToInt(Mathf.Sqrt(len2) / 8f);
                for (int k = 0; k < pieces; k++)
                    MarkLine(Vector2.Lerp(a, b, k / (float)pieces), Vector2.Lerp(a, b, (k + 1) / (float)pieces));
                return;
            }
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float t = len2 > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
                float d = Vector2.Distance(p, a + ab * t);
                int i = y * Width + x;
                if (d < _lineDist[i]) _lineDist[i] = d;
            }
        }

        /// <summary>
        /// Composes the map into <paramref name="output"/> (length Width x Rows), yielding after each batch of rows:
        /// first a clean-up of single-pixel speckle, then the colours. Pixels on an edge (ground type, water line)
        /// are worked out from 4 x 4 sub-samples, so edges come out smooth instead of stepped.
        /// </summary>
        internal IEnumerable<bool> ComposeSteps(MapStyle style, Color32[] output, int rowsPerStep)
        {
            if (rowsPerStep < 1)
                rowsPerStep = 1;
            int done = 0;
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x;
                    byte l = Majority(x, y);
                    _clean[i] = l;
                    _class[i] = l != NoTerrain && Height[i] < style.WaterHeight ? WaterClass : l;
                }
                if (++done == rowsPerStep)
                {
                    done = 0;
                    yield return true;
                }
            }

            var inside = new bool[Width];
            var ctx = new Context(style);
            for (int y = 0; y < Rows; y++)
            {
                FillInside(y, inside);
                for (int x = 0; x < Width; x++)
                    output[y * Width + x] = Pixel(x, y, inside[x], ref ctx);
                if (++done == rowsPerStep)
                {
                    done = 0;
                    yield return true;
                }
            }
            if (done > 0)
                yield return true;
        }

        private struct Context
        {
            internal readonly MapStyle Style;
            internal readonly Color32 Water, Shore, Line, Oob;

            internal Context(MapStyle style)
            {
                Style = style;
                Water = Palette.Water(style.WaterType, style.Night);
                Shore = Lighten(Water, 0.35f);
                Line = Palette.Boundary;
                Oob = Palette.OutOfBounds;
            }
        }

        /// <summary>The most common ground type in the 3 x 3 around a pixel; a tie keeps the pixel's own.</summary>
        private byte Majority(int x, int y)
        {
            byte own = Layer[y * Width + x];
            if (own == NoTerrain)
                return own; // unsampled ground stays out of bounds; it is not speckle
            int x0 = Mathf.Max(0, x - 1), x1 = Mathf.Min(Width - 1, x + 1);
            int y0 = Mathf.Max(0, y - 1), y1 = Mathf.Min(Rows - 1, y + 1);
            int ownCount = 0, cells = 0;
            for (int ny = y0; ny <= y1; ny++)
            for (int nx = x0; nx <= x1; nx++)
            {
                byte l = Layer[ny * Width + nx];
                if (l == NoTerrain) continue;
                cells++;
                if (l == own) ownCount++;
            }
            if (ownCount * 2 > cells)
                return own; // already the majority: the common case, decided in one pass

            byte best = own;
            int bestCount = ownCount;
            for (int ny = y0; ny <= y1; ny++)
            for (int nx = x0; nx <= x1; nx++)
            {
                byte l = Layer[ny * Width + nx];
                if (l == NoTerrain || l == own || l == best) continue;
                int count = 0;
                for (int my = y0; my <= y1; my++)
                for (int mx = x0; mx <= x1; mx++)
                    if (Layer[my * Width + mx] == l) count++;
                if (count > bestCount) { bestCount = count; best = l; }
            }
            return best;
        }

        private Color32 Pixel(int x, int y, bool centreInside, ref Context c)
        {
            int i = y * Width + x;
            float lineDist = _lineDist[i];
            bool bounded = _polygons.Count > 0;
            Color32 colour;
            if (bounded && !centreInside && lineDist >= 0.5f)
                colour = c.Oob; // wholly outside: no need to work out the ground
            else
            {
                // A pixel with no ground data is always out of bounds; only its sampled neighbours soften towards it.
                colour = _clean[i] == NoTerrain ? c.Oob
                    : Uniform(x, y) ? Solid(i, x, y, ref c) : Blended(x, y, ref c);
                // Where the outline passes through the pixel, the outside part is out of bounds.
                if (bounded && lineDist < 0.5f)
                    colour = Blend(c.Oob, colour, 0.5f + (centreInside ? lineDist : -lineDist));
            }
            if (c.Style.Boundary && lineDist < LineHalfWidth + 0.5f)
                colour = Blend(colour, c.Line, Mathf.Clamp01(LineHalfWidth + 0.5f - lineDist));
            return colour;
        }

        /// <summary>
        /// True when the pixel and its 8 neighbours all look the same: all one ground type, or all under water
        /// (whatever the ground beneath).
        /// </summary>
        private bool Uniform(int x, int y)
        {
            int i = y * Width + x;
            short key = _class[i];
            if (x > 0 && y > 0 && x < Width - 1 && y < Rows - 1)
            {
                int up = i + Width, down = i - Width;
                return _class[i - 1] == key && _class[i + 1] == key
                    && _class[up - 1] == key && _class[up] == key && _class[up + 1] == key
                    && _class[down - 1] == key && _class[down] == key && _class[down + 1] == key;
            }
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nx = Mathf.Clamp(x + dx, 0, Width - 1), ny = Mathf.Clamp(y + dy, 0, Rows - 1);
                if (_class[ny * Width + nx] != key)
                    return false;
            }
            return true;
        }

        private Color32 Solid(int i, int x, int y, ref Context c)
        {
            byte l = _clean[i];
            if (l == NoTerrain)
                return c.Oob;
            if (_class[i] == WaterClass)
                return c.Water;
            Color32 colour = Palette.ForLayer((TerrainLayer)l, c.Style.Night);
            return c.Style.Hillshade ? Scale(colour, Shade(x, y)) : colour;
        }

        // Per sub-sample column (or row) inside a pixel: which neighbour pair it falls between (0 = left/below and
        // centre, 1 = centre and right/above) and its weight towards the second of the pair. Sub-sample k sits at
        // (k + 0.5) / 4 across the pixel; the pixel centres either side are half a pixel out.
        private static readonly int[] SubPair = { 0, 0, 1, 1 };
        private static readonly float[] SubT = { 0.625f, 0.875f, 0.125f, 0.375f };

        // Scratch for one edge pixel's 3 x 3 neighbourhood (index 0..8, row-major from the south-west).
        private readonly byte[] _nLayer = new byte[9];
        private readonly float[] _nHeight = new float[9];
        private readonly Color32[] _nColour = new Color32[9];

        /// <summary>An edge pixel: the average of 4 x 4 sub-samples, each judged from the four nearest pixel centres.</summary>
        private Color32 Blended(int x, int y, ref Context c)
        {
            MapStyle style = c.Style;
            float shade = style.Hillshade ? Shade(x, y) : 1f;
            for (int dy = 0; dy < 3; dy++)
            for (int dx = 0; dx < 3; dx++)
            {
                int j = Mathf.Clamp(y + dy - 1, 0, Rows - 1) * Width + Mathf.Clamp(x + dx - 1, 0, Width - 1);
                int k = dy * 3 + dx;
                byte l = _clean[j];
                _nLayer[k] = l;
                _nHeight[k] = Height[j];
                Color32 colour = l == NoTerrain ? c.Oob : Palette.ForLayer((TerrainLayer)l, style.Night);
                _nColour[k] = shade != 1f && l != NoTerrain ? Scale(colour, shade) : colour;
            }

            float r = 0f, g = 0f, b = 0f;
            int outlined = 0;
            for (int sy = 0; sy < Sub; sy++)
            for (int sx = 0; sx < Sub; sx++)
            {
                int bx = SubPair[sx], by = SubPair[sy];
                float tx = SubT[sx], ty = SubT[sy];
                Color32 sample = SubSample(by * 3 + bx, tx, ty, style, ref c, out bool onOutline);
                if (onOutline) outlined++;
                r += sample.r; g += sample.g; b += sample.b;
            }
            const float n = Sub * Sub;
            var result = new Color32((byte)(r / n + 0.5f), (byte)(g / n + 0.5f), (byte)(b / n + 0.5f), 255);
            if (style.Outlines && outlined > 0)
                result = Blend(result, c.Line, OutlineBlend * Mathf.Clamp01(outlined * 2f / n));
            return result;
        }

        /// <summary>
        /// One sub-sample between four neighbourhood cells (<paramref name="corner"/> is the south-west one): the
        /// ground type with the most bilinear weight wins; below the water line it is shore. Where the top two
        /// ground types weigh about the same, the sub-sample is on an outline.
        /// </summary>
        private Color32 SubSample(int corner, float tx, float ty, MapStyle style, ref Context c, out bool onOutline)
        {
            onOutline = false;
            int k0 = corner, k1 = corner + 1, k2 = corner + 3, k3 = corner + 4;
            float w0 = (1f - tx) * (1f - ty), w1 = tx * (1f - ty), w2 = (1f - tx) * ty, w3 = tx * ty;

            float height = 0f, heightWeight = 0f;
            if (_nLayer[k0] != NoTerrain) { height += _nHeight[k0] * w0; heightWeight += w0; }
            if (_nLayer[k1] != NoTerrain) { height += _nHeight[k1] * w1; heightWeight += w1; }
            if (_nLayer[k2] != NoTerrain) { height += _nHeight[k2] * w2; heightWeight += w2; }
            if (_nLayer[k3] != NoTerrain) { height += _nHeight[k3] * w3; heightWeight += w3; }

            // Total weight per distinct ground type among the four (merging equal types).
            float s0 = w0, s1 = 0f, s2 = 0f, s3 = 0f;
            if (_nLayer[k1] == _nLayer[k0]) s0 += w1; else s1 = w1;
            if (_nLayer[k2] == _nLayer[k0]) s0 += w2; else if (_nLayer[k2] == _nLayer[k1]) s1 += w2; else s2 = w2;
            if (_nLayer[k3] == _nLayer[k0]) s0 += w3;
            else if (_nLayer[k3] == _nLayer[k1]) s1 += w3;
            else if (_nLayer[k3] == _nLayer[k2]) s2 += w3;
            else s3 = w3;

            int best = k0; float top = s0, second = 0f;
            Take(k1, s1, ref best, ref top, ref second);
            Take(k2, s2, ref best, ref top, ref second);
            Take(k3, s3, ref best, ref top, ref second);

            if (_nLayer[best] == NoTerrain)
                return c.Oob;
            if (heightWeight > 0f && height / heightWeight < style.WaterHeight)
                return c.Shore;
            onOutline = second > 0f && top - second < OutlineMargin;
            return _nColour[best];
        }

        private static void Take(int k, float w, ref int best, ref float top, ref float second)
        {
            if (w > top) { second = top; top = w; best = k; }
            else if (w > second) second = w;
        }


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
            int ci = 0;
            bool isInside = false;
            for (int x = 0; x < Width; x++)
            {
                float px = x + 0.5f;
                while (ci < _crossings.Count && _crossings[ci] <= px)
                {
                    isInside = !isInside;
                    ci++;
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
