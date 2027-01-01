using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Minimap
{
    /// <summary>How a hole's map is drawn.</summary>
    internal struct MapStyle
    {
        internal float WaterHeight;
        internal OutOfBoundsHazard WaterType;
        /// <summary>Separate pools with their own levels; inside a pool's area only its level counts.</summary>
        internal IReadOnlyList<WaterPool> Pools;
        internal bool Hillshade;
        /// <summary>Shade the ground just inside the playable area's edge.</summary>
        internal bool Boundary;
        internal bool Night;
        /// <summary>Draw trees, bushes and plants.</summary>
        internal bool Foliage;
        /// <summary>Draw structures, trunks, poles and raised pieces.</summary>
        internal bool Structures;
    }

    /// <summary>
    /// A hole's ground as a grid (row 0 = south edge, column 0 = west edge, matching a Unity texture's
    /// bottom-left origin) and the compositor that turns it into colours. Pure: no engine calls.
    /// <para>
    /// The look is set in metres, not pixels, so the whole-hole map and the sharper detail tiles match: ground types
    /// and shorelines blend over about <see cref="BlendMetres"/>, hill shading measures slopes over
    /// <see cref="ShadeSpanMetres"/> either side, and the playable edge gets a soft shadow
    /// <see cref="ShadowMetres"/> wide, and canopies are softened over <see cref="CanopySoftMetres"/>. There are no outlines.
    /// </para>
    /// </summary>
    internal sealed class MapRaster
    {
        internal const byte NoTerrain = 255;

        /// <summary>Width (metres) over which neighbouring ground types, and land and water, blend.</summary>
        internal const float BlendMetres = 1f;
        /// <summary>Slopes for hill shading are measured this far (metres) either side of a point.</summary>
        internal const float ShadeSpanMetres = 1f;
        /// <summary>Width (metres) of the shadow just inside the playable edge.</summary>
        internal const float ShadowMetres = 2f;
        private const float ShadowStrength = 0.25f;
        /// <summary>
        /// Width (metres) over which a canopy's outline is softened (two box blurs of about this radius, re-thresholded), so
        /// corners round off and trees closer than about this merge into one patch.
        /// </summary>
        internal const float CanopySoftMetres = 1.5f;
        /// <summary>How strongly a full canopy tints its ground.</summary>
        private const float CanopyStrength = 0.6f;
        /// <summary>A canopy's lit rim is this much lighter, its shaded rim this much darker.</summary>
        private const float CanopyShading = 0.12f;
        // Structures: the ground half desaturated, then this much darker; shading from the tops; edge darker again.
        private const float StructureDesaturate = 0.5f, StructureDarken = 0.62f, StructureShading = 0.15f, StructureEdgeDarken = 0.7f;
        /// <summary>Trunk dots are drawn only at this many metres per pixel or finer (zoomed in close), unless leaves are off.</summary>
        internal const float TrunkDetailMetresPerPixel = 0.3f;

        /// <summary>Trunks and thin poles drawn as themselves: the ground this much darker.</summary>
        private const float TrunkDarken = 0.45f;
        /// <summary>What a canopy multiplies its ground's red, green and blue by: darker and a little greener.</summary>
        private const float CanopyTintR = 0.62f, CanopyTintG = 0.74f, CanopyTintB = 0.62f;
        /// <summary>
        /// The furthest (metres) composing a pixel looks at its neighbours' ground samples (blends and shading). With
        /// leaves shown the canopy's softening reaches further: 2R + 1 pixels, R being <see cref="CanopySoftMetres"/>
        /// rounded to whole pixels, so about twice <see cref="CanopySoftMetres"/>; <see cref="ReachPixels"/> has both.
        /// </summary>
        internal const float ReachMetres = ShadeSpanMetres > BlendMetres / 2f ? ShadeSpanMetres : BlendMetres / 2f;

        internal readonly int Width;
        internal readonly int Rows;
        internal readonly float MetresPerPixel;
        /// <summary>World x/z of the south-west corner of pixel (0, 0).</summary>
        internal readonly Vector2 OriginWorld;

        /// <summary>The ground type per pixel, as (byte)TerrainLayer, or <see cref="NoTerrain"/>.</summary>
        internal BigArray<byte> Layer { get { EnsureSamples(); return _layer; } }
        internal BigArray<float> Height { get { EnsureSamples(); return _height; } }
        internal BigArray<bool> Sampled { get { EnsureSamples(); return _sampled; } }
        private BigArray<byte> _layer;
        private BigArray<float> _height;
        private BigArray<bool> _sampled;

        /// <summary>What stands on each pixel's ground, as (byte)<see cref="CoverKind"/>; null until <see cref="EnsureCover"/>.</summary>
        internal BigArray<byte> Cover => _cover;
        /// <summary>How far the cover's top stands above the ground per pixel (<see cref="CoverRules.EncodeTop"/>); null until <see cref="EnsureCover"/>.</summary>
        internal BigArray<byte> CoverTop => _coverTop;
        internal bool HasCover => _cover != null;
        private BigArray<byte> _cover;
        private BigArray<byte> _coverTop;
        // How the last drawing showed each pixel's cover or canopy (CoverHidden, CoverDrawn, CoverAsCanopy or CoverOverCanopy); made by composing.
        private BigArray<byte> _coverUp;
        /// <summary>Not drawn: its setting is off, its top is under the water, or there is none.</summary>
        private const byte CoverHidden = 0;
        /// <summary>Drawn as itself: its setting is on and its top is above the water.</summary>
        private const byte CoverDrawn = 1;
        /// <summary>
        /// Drawn as the soft canopy there (leaves shown, the canopy's top above the water): leaves, the soft rim round
        /// them, a trunk or pole well under them, or other cover under the rim that is not drawn itself.
        /// </summary>
        private const byte CoverAsCanopy = 2;
        /// <summary>A raised piece drawn as itself under the canopy's soft rim: its light tint over the canopy colour.</summary>
        private const byte CoverOverCanopy = 3;

        // The soft canopy, rebuilt by composing when the cover changed since (_canopyStale). Only foliage counts.
        private bool _canopyStale = true;
        // Small structures are dropped (CoverFilter) once per cover change, before the canopy is built.
        private bool _filterStale = true;
        /// <summary>Whether the last build found any leaves (otherwise the canopy arrays are not used).</summary>
        private bool _hasCanopy;
        /// <summary>The leaves' coverage blurred twice over the canopy radius (0..<see cref="FieldOne"/>); shading reads its slope.</summary>
        private BigArray<ushort> _canopyField;
        /// <summary>How much canopy each pixel shows (0..255): the blurred coverage, re-thresholded.</summary>
        private BigArray<byte> _canopy;
        /// <summary>
        /// The highest leaves' top (as <see cref="CoverRules.EncodeTop"/>) within twice the canopy radius (as far as the
        /// blur reaches, so every pixel with canopy has leaves to go by): the canopy goes under with it.
        /// </summary>
        private BigArray<byte> _canopyTop;
        // Scratch for the canopy passes: a strip of lines in and out, and one padded line for the max filter.
        private int[] _stripIn, _stripOut, _lineMax, _lineFrom, _lineTo;
        /// <summary>Columns the canopy passes take at a time.</summary>
        private const int CanopyStrip = 32;
        private const int FieldOne = 65535;
        /// <summary>The canopy radius in pixels.</summary>
        private readonly int _canopyRadius;
        private int _busy;
        // What the last full composition drew, so a later level change can patch it in place (RecolourInPlace).
        private bool _composed;
        private BigArray<Color32> _composedInto;
        private BigArray<byte> _edgeShadeBuffer;
        private bool _composedHillshade, _composedBoundary, _composedNight, _composedFoliage, _composedStructures;
        private BigArray<byte> _dirty;
        private bool[] _dirtyRows;
        private readonly BigList<int> _changed = new BigList<int>();

        /// <summary>
        /// The darkening the drawn picture applies in its soft shadow just inside the playable area, as a factor x 255
        /// (255 = none), one byte per pixel (Width x Rows); null when the last composition drew no boundary shadow.
        /// Kept equal to the picture by both a full composition and an in-place recolour.
        /// </summary>
        internal BigArray<byte> EdgeShade { get; private set; }

        /// <summary>The 32 px blocks the last in-place recolour changed (for patching mipmaps); cleared by the patch.</summary>
        internal bool[] DirtyBlocks { get; private set; }

        /// <summary>How many pixels the last in-place recolour looked at.</summary>
        internal int LastScanned { get; private set; }

        /// <summary>Distance in pixels from each pixel centre to the nearest boundary line (capped).</summary>
        private BigArray<float> _lineDist;
        /// <summary>The ground types after removing single-pixel speckle.</summary>
        private BigArray<byte> _clean;
        /// <summary>What each pixel shows after clean-up: its ground type, or <see cref="WaterClass"/> + the water type.</summary>
        private BigArray<short> _class;
        /// <summary>1 where a pixel's row neighbours within the blend radius all show the same as it.</summary>
        private BigArray<byte> _rowSame;
        private const short WaterClass = 256;
        private readonly List<Vector2[]> _polygons = new List<Vector2[]>();
        private readonly List<float> _crossings = new List<float>();

        // Light from the north-west, 45 degrees up (x = east, y = up, z = north).
        private const float LightX = -0.5f, LightY = 0.70710678f, LightZ = 0.5f;
        /// <summary>The length of the light's direction across the ground (its x and z).</summary>
        private const float LightFlat = 0.70710678f;
        private const float FarFromLine = 1e6f;

        /// <summary>Blend half-width in pixels (never under one pixel, so edges are always anti-aliased).</summary>
        private readonly float _blendRadius;
        /// <summary>Pixels either side that the blend can reach (weights are zero beyond).</summary>
        private readonly int _blendReach;
        /// <summary>Blend weight by pixel offset 0.._blendReach: a box of <see cref="_blendRadius"/> with soft ends.</summary>
        private readonly float[] _blendWeight;

        internal MapRaster(int width, int rows, float metresPerPixel, Vector2 originWorld)
            : this(width, rows, metresPerPixel, originWorld, null, null, null, null)
        {
        }

        /// <summary>A raster over samples taken earlier (for redrawing them at a new water level).</summary>
        internal MapRaster(int width, int rows, float metresPerPixel, Vector2 originWorld, BigArray<byte> layer, BigArray<float> height)
            : this(width, rows, metresPerPixel, originWorld, layer, height, null, null)
        {
        }

        /// <summary>A raster over samples and cover taken earlier (no cover when <paramref name="cover"/> is null).</summary>
        internal MapRaster(int width, int rows, float metresPerPixel, Vector2 originWorld, BigArray<byte> layer, BigArray<float> height,
            BigArray<byte> cover, BigArray<byte> coverTop)
        {
            if ((cover == null) != (coverTop == null))
                throw new ArgumentException("cover and coverTop must both be given or both be null");
            if (cover != null && (cover.Length != width * rows || coverTop.Length != width * rows))
                throw new ArgumentException("cover and coverTop must hold one byte per pixel");
            Width = width;
            Rows = rows;
            MetresPerPixel = metresPerPixel;
            OriginWorld = originWorld;
            _layer = layer;
            _height = height;
            _cover = cover;
            _coverTop = coverTop;
            // Every big array is made later (EnsureSamples, EnsureComposeBuffers), on a worker in game.

            _blendRadius = BlendRadiusPixels(metresPerPixel);
            _blendReach = Mathf.CeilToInt(_blendRadius + 0.5f) - 1;
            _blendWeight = new float[_blendReach + 1];
            for (int d = 0; d <= _blendReach; d++)
                _blendWeight[d] = Mathf.Clamp01(_blendRadius + 0.5f - d);
            _canopyRadius = CanopyRadiusPixels(metresPerPixel);
        }

        /// <summary>Whether the sample arrays exist yet (a new raster makes them on first use).</summary>
        internal bool SamplesReady => _sampled != null;

        /// <summary>Whether it has samples at all: its own, or ones taken earlier (see <see cref="SamplesReady"/>, which those only have once used).</summary>
        internal bool HasSamples => _layer != null && _height != null;

        /// <summary>A worker is composing with this raster: don't start another job on it until it lets go.</summary>
        internal bool Busy => Volatile.Read(ref _busy) != 0;

        internal void SetBusy(bool busy) => Interlocked.Exchange(ref _busy, busy ? 1 : 0);

        /// <summary>Makes the sample arrays (and works out which pixels are sampled) if not done yet.</summary>
        internal void EnsureSamples()
        {
            if (_sampled != null)
                return;
            int n = Width * Rows;
            if (_layer == null) _layer = new BigArray<byte>(n);
            if (_height == null) _height = new BigArray<float>(n);
            var sampled = new BigArray<bool>(n);
            for (int i = 0; i < n; i++)
                sampled[i] = _layer[i] != NoTerrain;
            _sampled = sampled;
        }

        /// <summary>Makes the cover arrays (all <see cref="CoverKind.None"/>) if not done yet.</summary>
        internal void EnsureCover()
        {
            if (_cover != null)
                return;
            int n = Width * Rows;
            _coverTop = new BigArray<byte>(n);
            _cover = new BigArray<byte>(n);
            CoverChanged();
        }

        /// <summary>
        /// Marks every pixel whose centre is within <paramref name="radiusMetres"/> (never under one pixel, so a stamp
        /// always marks at least one pixel) of <paramref name="centreWorld"/> as this cover with this top. A pole
        /// marks only pixels it shows over (<see cref="CoverRules.PoleShowsOver"/>).
        /// </summary>
        internal void StampCover(Vector2 centreWorld, float radiusMetres, CoverKind kind, byte top)
        {
            EnsureCover();
            float r = Mathf.Max(radiusMetres, MetresPerPixel) / MetresPerPixel;
            Vector2 c = (centreWorld - OriginWorld) / MetresPerPixel;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(c.x - r)), x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(c.x + r));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(c.y - r)), y1 = Mathf.Min(Rows - 1, Mathf.CeilToInt(c.y + r));
            float r2 = r * r;
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - c.y;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - c.x;
                    if (dx * dx + dy * dy >= r2)
                        continue;
                    int i = y * Width + x;
                    if (kind == CoverKind.Pole && !CoverRules.PoleShowsOver((CoverKind)_cover[i], _coverTop[i], top))
                        continue;
                    _cover[i] = (byte)kind;
                    _coverTop[i] = top;
                }
            }
            CoverChanged();
        }

        /// <summary>Marks the pixel at <paramref name="index"/> (y x Width + x) as this cover with this top.</summary>
        internal void SetCover(int index, CoverKind kind, byte top)
        {
            EnsureCover();
            _cover[index] = (byte)kind;
            _coverTop[index] = top;
            CoverChanged();
        }

        /// <summary>
        /// Removes the cover from every pixel whose centre lies in <paramref name="world"/> (world x/z) and whose cover
        /// top (ground plus stored top, world height) lies between <paramref name="minY"/> and <paramref name="maxY"/>.
        /// </summary>
        internal void ClearCover(Rect world, float minY, float maxY)
        {
            if (_cover == null)
                return;
            int x0 = Mathf.Max(0, Mathf.FloorToInt((world.xMin - OriginWorld.x) / MetresPerPixel - 0.5f));
            int x1 = Mathf.Min(Width - 1, Mathf.CeilToInt((world.xMax - OriginWorld.x) / MetresPerPixel - 0.5f));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((world.yMin - OriginWorld.y) / MetresPerPixel - 0.5f));
            int y1 = Mathf.Min(Rows - 1, Mathf.CeilToInt((world.yMax - OriginWorld.y) / MetresPerPixel - 0.5f));
            BigArray<float> heights = Height;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (!world.Contains(PixelCentreWorld(x, y)))
                    continue;
                int i = y * Width + x;
                if (_cover[i] == 0)
                    continue;
                float top = heights[i] + CoverRules.DecodeTop(_coverTop[i]);
                if (!(top >= minY && top <= maxY))
                    continue;
                _cover[i] = (byte)CoverKind.None;
                _coverTop[i] = 0;
            }
            CoverChanged();
        }

        /// <summary>The shown picture and the canopy no longer match the cover, and the block height ranges may have grown.</summary>
        private void CoverChanged()
        {
            _composed = false;
            _blockStatsValid = false;
            _canopyStale = true;
            _filterStale = true;
        }

        /// <summary>
        /// Drops small structures from the cover (pebbles, rubble, short posts) when the cover changed since last time.
        /// Runs on the compose worker; marks the block ranges and canopy stale like any cover change (the picture is already unset by the compose prologue), but not
        /// itself, so it doesn't run again until the cover is next changed.
        /// </summary>
        private void FilterCover()
        {
            _filterStale = false;
            if (_cover == null)
                return;
            if (CoverFilter.DropSmallStructures(_cover, _coverTop, Width, Rows, MetresPerPixel) == 0)
                return;
            _blockStatsValid = false;
            _canopyStale = true;
        }

        /// <summary>How much soft canopy pixel <paramref name="i"/> showed when last composed with cover on (0..255).</summary>
        internal byte CanopyAlphaAt(int i) => _hasCanopy ? _canopy[i] : (byte)0;

        /// <summary>Whether pixel <paramref name="i"/> has canopy (built for the current cover, and not nothing there).</summary>
        private bool CanopyHere(int i) => _hasCanopy && !_canopyStale && _canopy[i] != 0;

        /// <summary>The canopy radius in pixels: <see cref="CanopySoftMetres"/>, never under one pixel.</summary>
        private static int CanopyRadiusPixels(float mpp) => Mathf.Max(1, Mathf.RoundToInt(CanopySoftMetres / mpp));

        /// <summary>
        /// Works out the soft canopy from the leaves: their coverage blurred by two box passes of the canopy radius and
        /// re-thresholded (smoothstep 0.3..0.7), and the highest leaves' top within twice the radius. Whole-raster passes,
        /// run only when leaves are shown and the cover changed; the arrays are kept for the next time.
        /// </summary>
        private void BuildCanopy()
        {
            _canopyStale = false;
            _blockStatsValid = false; // the block height ranges include the canopy's top
            int n = Width * Rows;
            _hasCanopy = false;
            for (int i = 0; i < n; i++)
                if (_cover[i] == (byte)CoverKind.Foliage && _layer[i] != NoTerrain)
                {
                    _hasCanopy = true;
                    break;
                }
            if (!_hasCanopy)
                return;
            if (_canopy == null || _canopy.Length != n)
            {
                _canopy = new BigArray<byte>(n);
                _canopyTop = new BigArray<byte>(n);
                _canopyField = new BigArray<ushort>(n);
            }
            int line = Mathf.Max(Width, Rows), padded = line + 4 * _canopyRadius;
            if (_stripIn == null || _stripIn.Length < CanopyStrip * line || _lineMax.Length < padded)
            {
                _stripIn = new int[CanopyStrip * line];
                _stripOut = new int[CanopyStrip * line];
                _lineMax = new int[padded];
                _lineFrom = new int[padded];
                _lineTo = new int[padded];
            }
            for (int i = 0; i < n; i++)
            {
                bool leaves = _cover[i] == (byte)CoverKind.Foliage && _layer[i] != NoTerrain;
                _canopyField[i] = leaves ? (ushort)FieldOne : (ushort)0;
                _canopyTop[i] = leaves ? _coverTop[i] : (byte)0;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                CanopyPass(true, false);
                CanopyPass(false, false);
            }
            CanopyPass(true, true);
            CanopyPass(false, true);
            byte[] alpha = CanopyAlpha;
            for (int i = 0; i < n; i++)
                _canopy[i] = alpha[_canopyField[i]];
        }

        /// <summary>Canopy strength (0..255) by blurred coverage (0..<see cref="FieldOne"/>): smoothstep from 0.3 to 0.7.</summary>
        private static readonly byte[] CanopyAlpha = MakeCanopyAlpha();

        private static byte[] MakeCanopyAlpha()
        {
            var table = new byte[FieldOne + 1];
            for (int v = 0; v <= FieldOne; v++)
            {
                float t = Mathf.Clamp01((v / (float)FieldOne - 0.3f) / 0.4f);
                table[v] = ToByte(t * t * (3f - 2f * t) * 255f);
            }
            return table;
        }

        /// <summary>
        /// One pass along every row (or column) of the canopy field (a box blur) or of the canopy tops (a max filter).
        /// Columns are done a strip of <see cref="CanopyStrip"/> at a time, read and written a row at a time, so a big
        /// raster is walked in memory order.
        /// </summary>
        private void CanopyPass(bool alongRows, bool max)
        {
            int len = alongRows ? Width : Rows, lines = alongRows ? Rows : Width, strip = alongRows ? 1 : CanopyStrip;
            int[] src = _stripIn, dst = _stripOut;
            BigArray<ushort> field = _canopyField;
            BigArray<byte> top = _canopyTop;
            for (int k0 = 0; k0 < lines; k0 += strip)
            {
                int count = Math.Min(strip, lines - k0);
                if (alongRows)
                {
                    int row = k0 * Width;
                    for (int x = 0; x < len; x++)
                        src[x] = max ? top[row + x] : field[row + x];
                }
                else
                    for (int y = 0; y < len; y++)
                    {
                        int at = y * Width + k0;
                        for (int j = 0; j < count; j++)
                            src[j * len + y] = max ? top[at + j] : field[at + j];
                    }
                for (int j = 0; j < count; j++)
                {
                    if (max)
                        MaxLine(src, dst, j * len, len, 2 * _canopyRadius);
                    else
                        BlurLine(src, dst, j * len, len);
                }
                if (alongRows)
                {
                    int row = k0 * Width;
                    for (int x = 0; x < len; x++)
                    {
                        if (max) top[row + x] = (byte)dst[x];
                        else field[row + x] = (ushort)dst[x];
                    }
                }
                else
                    for (int y = 0; y < len; y++)
                    {
                        int at = y * Width + k0;
                        for (int j = 0; j < count; j++)
                        {
                            if (max) top[at + j] = (byte)dst[j * len + y];
                            else field[at + j] = (ushort)dst[j * len + y];
                        }
                    }
            }
        }

        /// <summary>A box blur of the canopy radius along one line, its end values repeated beyond it.</summary>
        private void BlurLine(int[] src, int[] dst, int off, int len)
        {
            int r = _canopyRadius, w = 2 * r + 1, half = w / 2, last = len - 1;
            // Dividing by w as a multiply (sums stay under w x 2^16): exact while w is under 256, a radius under 128 px.
            long inverse = ((1L << 32) + w - 1) / w;
            int sum = 0;
            for (int d = -r; d <= r; d++)
                sum += src[off + (d < 0 ? 0 : d > last ? last : d)];
            for (int x = 0; x < len; x++)
            {
                dst[off + x] = (int)((sum + half) * inverse >> 32);
                int add = x + r + 1, drop = x - r;
                sum += src[off + (add > last ? last : add)] - src[off + (drop < 0 ? 0 : drop)];
            }
        }

        /// <summary>
        /// The highest value within <paramref name="r"/> pixels along one line, in time independent of the radius (van
        /// Herk / Gil-Werman: running maxima within blocks of the window's width).
        /// </summary>
        private void MaxLine(int[] src, int[] dst, int off, int len, int r)
        {
            int w = 2 * r + 1, padded = len + 2 * r;
            int[] buf = _lineMax, from = _lineFrom, to = _lineTo;
            // Tops are never negative, so zeros beyond the ends leave the maxima alone.
            for (int p = 0; p < padded; p++)
                buf[p] = p >= r && p < r + len ? src[off + p - r] : 0;
            for (int p = 0, k = 0; p < padded; p++, k = k == w - 1 ? 0 : k + 1)
                to[p] = k == 0 || buf[p] > to[p - 1] ? buf[p] : to[p - 1];
            for (int p = padded - 1, k = (padded - 1) % w; p >= 0; p--, k = k == 0 ? w - 1 : k - 1)
                from[p] = p == padded - 1 || k == w - 1 || buf[p] > from[p + 1] ? buf[p] : from[p + 1];
            for (int x = 0; x < len; x++)
            {
                int a = from[x], b = to[x + 2 * r];
                dst[off + x] = a > b ? a : b;
            }
        }

        /// <summary>
        /// Replaces heights that are not numbers (the game returns a few, e.g. on Seaside Cliff by the green) with
        /// the average of their good neighbours, so shading and water around them come out as on the ground nearby.
        /// </summary>
        private void RepairHeights()
        {
            BigArray<float> h = _height;
            for (int i = 0; i < h.Length; i++)
            {
                if (!float.IsNaN(h[i]) && !float.IsInfinity(h[i]))
                    continue;
                int x = i % Width, y = i / Width;
                float sum = 0f;
                int count = 0;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if ((dx == 0 && dy == 0) || nx < 0 || ny < 0 || nx >= Width || ny >= Rows)
                        continue;
                    float v = h[ny * Width + nx];
                    if (float.IsNaN(v) || float.IsInfinity(v))
                        continue;
                    sum += v;
                    count++;
                }
                h[i] = count > 0 ? sum / count : 0f;
            }
        }

        /// <summary>Makes the arrays only composing needs, if not done yet.</summary>
        private void EnsureComposeBuffers()
        {
            EnsureLineDist();
            if (_rowSame != null)
                return;
            int n = Width * Rows;
            _clean = new BigArray<byte>(n);
            _class = new BigArray<short>(n);
            _rowSame = new BigArray<byte>(n);
        }

        /// <summary>Makes the boundary line distances, if not done yet (all the boundary needs on its own).</summary>
        private void EnsureLineDist()
        {
            if (_lineDist != null)
                return;
            int n = Width * Rows;
            _lineDist = new BigArray<float>(n);
            for (int i = 0; i < n; i++) _lineDist[i] = FarFromLine;
        }

        /// <summary>
        /// The boundary shade a composition with <see cref="MapStyle.Boundary"/> gives (as <see cref="EdgeShade"/>), worked
        /// out from the boundary polygons alone, without samples: for a saved map read without its samples. Only the
        /// line distances are made on the way (4 bytes a pixel, dropped after).
        /// </summary>
        internal static BigArray<byte> BoundaryShadeFor(int width, int rows, float metresPerPixel, Vector2 originWorld,
            IReadOnlyList<IReadOnlyList<Vector2>> polygons)
        {
            var shade = new BigArray<byte>(width * rows);
            for (int i = 0; i < shade.Length; i++) shade[i] = 255;
            var r = new MapRaster(width, rows, metresPerPixel, originWorld);
            if (polygons != null)
                foreach (IReadOnlyList<Vector2> polygon in polygons)
                    r.DrawBoundary(polygon);
            if (r._polygons.Count == 0)
                return shade;
            var inside = new bool[width];
            for (int y = 0; y < rows; y++)
            {
                r.FillInside(y, inside);
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    float lineMetres = r._lineDist[i] * metresPerPixel;
                    if (inside[x] && lineMetres < ShadowMetres)
                        shade[i] = ToByte(EdgeShadowFactor(lineMetres) * 255f);
                }
            }
            return shade;
        }

        /// <summary>How much the soft shadow just inside the boundary keeps of a colour, this far inside it.</summary>
        private static float EdgeShadowFactor(float lineMetres)
        {
            float t = lineMetres / ShadowMetres;
            float fade = t * t * (3f - 2f * t);
            return 1f - ShadowStrength * (1f - fade);
        }

        private static float BlendRadiusPixels(float mpp) => Mathf.Max(BlendMetres / 2f / mpp, 1f);

        /// <summary>
        /// Pixels round an area that composing it reads (speckle clean-up, blending, shading and, with
        /// <paramref name="canopy"/> for leaves shown, canopy softening): a tile built with this much border comes out
        /// exactly as the same area of one big map.
        /// </summary>
        internal static int ReachPixels(float mpp, bool canopy)
        {
            int blend = Mathf.CeilToInt(BlendRadiusPixels(mpp) + 0.5f) - 1 + 1; // + the clean-up's own neighbour
            int shade = Mathf.CeilToInt(ShadeSpanMetres / mpp) + 1;               // + bilinear's next sample
            int reach = Mathf.Max(blend, shade);
            // Two blur passes (and the tops' filter) reach 2R; the canopy shading reads the next pixel.
            if (canopy)
                reach = Mathf.Max(reach, 2 * CanopyRadiusPixels(mpp) + 1);
            return reach + 1;
        }

        /// <summary>The world x/z at the centre of pixel (x, y).</summary>
        internal Vector2 PixelCentreWorld(int x, int y) =>
            OriginWorld + new Vector2((x + 0.5f) * MetresPerPixel, (y + 0.5f) * MetresPerPixel);

        /// <summary>
        /// Adds one closed boundary polygon (world x/z). Pixels outside all polygons (even-odd rule) are out of
        /// bounds, with a soft edge; with <see cref="MapStyle.Boundary"/> the ground just inside is shaded.
        /// </summary>
        internal void DrawBoundary(IReadOnlyList<Vector2> polylineWorld)
        {
            if (polylineWorld == null || polylineWorld.Count < 2)
                return;
            EnsureLineDist();
            var px = new Vector2[polylineWorld.Count];
            for (int i = 0; i < px.Length; i++)
                px[i] = (polylineWorld[i] - OriginWorld) / MetresPerPixel;
            _polygons.Add(px);
            int reach = Mathf.CeilToInt(Mathf.Max(ShadowMetres, BlendMetres) / MetresPerPixel) + 1;
            for (int i = 0; i + 1 < px.Length; i++)
                MarkLine(px[i], px[i + 1], reach);
            if (px[0] != px[px.Length - 1])
                MarkLine(px[px.Length - 1], px[0], reach);
        }

        /// <summary>Forgets the boundary polygons, so they can be drawn again for a new composition.</summary>
        internal void ClearBoundary()
        {
            EnsureLineDist();
            _polygons.Clear();
            for (int i = 0; i < _lineDist.Length; i++) _lineDist[i] = FarFromLine;
        }

        /// <summary>Records, for pixels within <paramref name="reach"/> pixels of the segment, their distance to it.</summary>
        private void MarkLine(Vector2 a, Vector2 b, int reach)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x)) - reach);
            int x1 = Mathf.Min(Width - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x)) + reach);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y)) - reach);
            int y1 = Mathf.Min(Rows - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y)) + reach);
            if (x0 > x1 || y0 > y1)
                return;
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            // Long diagonal segments would make the box large; walk along them in short pieces instead.
            float pieceLength = Mathf.Max(8f, reach);
            if ((x1 - x0) * (y1 - y0) > 4 * (2 * reach + pieceLength) * (2 * reach + pieceLength) && len2 > pieceLength * pieceLength)
            {
                int pieces = Mathf.CeilToInt(Mathf.Sqrt(len2) / pieceLength);
                for (int k = 0; k < pieces; k++)
                    MarkLine(Vector2.Lerp(a, b, k / (float)pieces), Vector2.Lerp(a, b, (k + 1) / (float)pieces), reach);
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
        /// first a clean-up of single-pixel speckle, then a pass that finds where ground types meet, then the colours.
        /// </summary>
        internal IEnumerable<bool> ComposeSteps(MapStyle style, BigArray<Color32> output, int rowsPerStep)
        {
            if (rowsPerStep < 1)
                rowsPerStep = 1;
            EnsureSamples();
            EnsureComposeBuffers();
            RepairHeights();
            PreparePools(style.Pools);
            _composed = false;
            if (style.Boundary)
            {
                if (_edgeShadeBuffer == null || _edgeShadeBuffer.Length != Width * Rows)
                    _edgeShadeBuffer = new BigArray<byte>(Width * Rows);
                EdgeShade = _edgeShadeBuffer;
            }
            else
                EdgeShade = null;
            bool coverOn = CoverOn(style);
            if (_filterStale && coverOn)
                FilterCover(); // before the canopy and the block ranges, so they see the filtered cover
            if (coverOn && (_coverUp == null || _coverUp.Length != Width * Rows))
                _coverUp = new BigArray<byte>(Width * Rows);
            if (coverOn && style.Foliage && _canopyStale)
                BuildCanopy(); // whole-raster passes, on the worker, only after the cover changed
            int done = 0;
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x;
                    byte l = Majority(x, y);
                    _clean[i] = l;
                    _class[i] = l == NoTerrain ? l : WaterAt(x, y, _height[i], style, l);
                    if (coverOn)
                        _coverUp[i] = l == NoTerrain || (_cover[i] == 0 && !CanopyHere(i)) ? (byte)0 : CoverUpAt(x, y, i, style);
                }
                if (++done == rowsPerStep)
                {
                    done = 0;
                    yield return true;
                }
            }

            for (int y = 0; y < Rows; y++)
            {
                MarkRowSame(y);
                if (++done == rowsPerStep)
                {
                    done = 0;
                    yield return true;
                }
            }

            var inside = new bool[Width];
            var ctx = new Context(style, coverOn);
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
            _composed = true;
            RememberDrawn(style);
            _composedInto = output;
            _composedHillshade = style.Hillshade;
            _composedBoundary = style.Boundary;
            _composedNight = style.Night;
            _composedFoliage = style.Foliage;
            _composedStructures = style.Structures;
            if (done > 0)
                yield return true;
        }

        private struct Context
        {
            internal readonly MapStyle Style;
            internal readonly Color32 Oob;
            /// <summary>Colour per water type (water, fog, lava), by <see cref="OutOfBoundsHazard"/> value.</summary>
            internal readonly Color32[] Waters;
            /// <summary>Colour per ground type (night applied), looked up once.</summary>
            internal readonly Color32[] Layers;
            /// <summary>Whether any cover is drawn (the raster has cover and a cover setting is on).</summary>
            internal readonly bool Cover;
            internal readonly Color32 Raised;

            internal Context(MapStyle style, bool cover)
            {
                Style = style;
                Cover = cover;
                Raised = Palette.Raised(style.Night);
                Waters = new Color32[3];
                for (int t = 0; t < Waters.Length; t++)
                    Waters[t] = Palette.Water((OutOfBoundsHazard)t, style.Night);
                Oob = Palette.OutOfBounds;
                Layers = new Color32[256];
                for (int l = 0; l < 256; l++)
                    Layers[l] = Palette.ForLayer((TerrainLayer)l, style.Night);
            }
        }

        /// <summary>
        /// What covers a pixel's ground: the first pool whose area holds it decides (its type at or below its level,
        /// else dry ground), as in the game; outside every pool, the main water level.
        /// </summary>
        // Which pool (1-based, 0 for none) each pixel lies in, for the pools' outlines in _poolShapes. A pixel's pool
        // depends only on where it is (and its fixed height), so it is worked out once per outline set; only levels move.
        private BigArray<byte> _poolOf;
        private WaterPool[] _poolShapes;
        private float[] _poolLevel;
        private short[] _poolClass;

        /// <summary>
        /// Readies the per-pixel pool lookup for these pools: kept while their outlines stay the same, rebuilt when
        /// they change. Levels and types are refreshed every time. Without the lookup (no pools, or too many to number
        /// in a byte) <see cref="WaterAt"/> checks each pool directly, with the same result.
        /// </summary>
        private void PreparePools(IReadOnlyList<WaterPool> pools)
        {
            int count = pools?.Count ?? 0;
            if (count == 0 || count > 254)
            {
                if (_poolOf != null || count > 254)
                {
                    _poolsChangedSinceDrawn = true;
                    _blockStatsValid = false;
                }
                _poolOf = null;
                _poolShapes = null;
                return;
            }
            if (_poolLevel == null || _poolLevel.Length != count)
            {
                _poolLevel = new float[count];
                _poolClass = new short[count];
            }
            for (int k = 0; k < count; k++)
            {
                _poolLevel[k] = pools[k].Height;
                _poolClass[k] = (short)(WaterClass + (int)pools[k].Type);
            }
            if (_poolOf != null && SameShapes(pools))
                return;

            var shapes = new WaterPool[count];
            for (int k = 0; k < count; k++)
                shapes[k] = pools[k];
            BigArray<byte> of = _poolOf != null && _poolOf.Length == Width * Rows ? _poolOf : new BigArray<byte>(Width * Rows);
            for (int y = 0; y < Rows; y++)
            {
                int row = y * Width;
                for (int x = 0; x < Width; x++)
                {
                    Vector2 w = PixelCentreWorld(x, y);
                    var p = new Vector3(w.x, _height[row + x], w.y);
                    byte found = 0;
                    for (int k = 0; k < count; k++)
                        if (shapes[k].Contains(p))
                        {
                            found = (byte)(k + 1);
                            break;
                        }
                    of[row + x] = found;
                }
            }
            _poolOf = of;
            _poolShapes = shapes;
            _poolsChangedSinceDrawn = true;
            _blockStatsValid = false;
        }

        // What the shown picture was drawn with, so an in-place recolour knows which height bands can have turned.
        private const int BlockShift = 5, BlockSize = 1 << BlockShift;
        private bool _drawnValid, _poolsChangedSinceDrawn;
        private float _drawnWater;
        private OutOfBoundsHazard _drawnWaterType;
        private int _drawnPoolCount;
        private float[] _drawnPoolLevel = new float[0];
        private short[] _drawnPoolClass = new short[0];
        // Lowest ground and highest ground or cover top per 32 x 32 block, for pixels outside any pool (main level)
        // and inside one.
        private BigArray<float> _blockMainMin, _blockMainMax, _blockPoolMin, _blockPoolMax;
        private bool _blockStatsValid;

        private static int BlocksAcross(int size) => (size + BlockSize - 1) >> BlockShift;

        private void RememberDrawn(MapStyle style)
        {
            _drawnValid = !(style.Pools != null && style.Pools.Count > 254);
            _drawnWater = style.WaterHeight;
            _drawnWaterType = style.WaterType;
            _poolsChangedSinceDrawn = false;
            _drawnPoolCount = _poolOf == null ? 0 : _poolLevel.Length;
            if (_drawnPoolLevel.Length != _drawnPoolCount)
            {
                _drawnPoolLevel = new float[_drawnPoolCount];
                _drawnPoolClass = new short[_drawnPoolCount];
            }
            for (int k = 0; k < _drawnPoolCount; k++)
            {
                _drawnPoolLevel[k] = _poolLevel[k];
                _drawnPoolClass[k] = _poolClass[k];
            }
        }

        /// <summary>
        /// Each block's height range, from its lowest ground to its highest ground or cover top (heights never change;
        /// pool membership only with the outlines, cover only before composing).
        /// </summary>
        private void EnsureBlockStats()
        {
            int w = Width, h = Rows, across = BlocksAcross(w), down = BlocksAcross(h), n = across * down;
            if (_blockStatsValid && _blockMainMin != null && _blockMainMin.Length == n)
                return;
            if (_blockMainMin == null || _blockMainMin.Length != n)
            {
                _blockMainMin = new BigArray<float>(n);
                _blockMainMax = new BigArray<float>(n);
                _blockPoolMin = new BigArray<float>(n);
                _blockPoolMax = new BigArray<float>(n);
            }
            bool canopy = _hasCanopy && !_canopyStale;
            for (int b = 0; b < n; b++)
            {
                _blockMainMin[b] = _blockPoolMin[b] = float.MaxValue;
                _blockMainMax[b] = _blockPoolMax[b] = float.MinValue;
            }
            for (int y = 0; y < h; y++)
            {
                int row = y * w, brow = (y >> BlockShift) * across;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x;
                    if (_clean[i] == NoTerrain)
                        continue;
                    float v = _height[i];
                    // Cover can go under or come up when the water passes its top, so its top counts too, and so
                    // does the top of the canopy over it.
                    float top = _cover != null && _cover[i] != 0 ? v + CoverRules.DecodeTop(_coverTop[i]) : v;
                    if (canopy && _canopy[i] != 0)
                        top = Mathf.Max(top, v + CoverRules.DecodeTop(_canopyTop[i]));
                    int b = brow + (x >> BlockShift);
                    if (_poolOf != null && _poolOf[i] != 0)
                    {
                        if (v < _blockPoolMin[b]) _blockPoolMin[b] = v;
                        if (top > _blockPoolMax[b]) _blockPoolMax[b] = top;
                    }
                    else
                    {
                        if (v < _blockMainMin[b]) _blockMainMin[b] = v;
                        if (top > _blockMainMax[b]) _blockMainMax[b] = top;
                    }
                }
            }
            _blockStatsValid = true;
        }

        private bool SameShapes(IReadOnlyList<WaterPool> pools)
        {
            if (_poolShapes == null || _poolShapes.Length != pools.Count)
                return false;
            for (int k = 0; k < pools.Count; k++)
            {
                WaterPool a = _poolShapes[k], b = pools[k];
                if (!a.WorldToLocal.Equals(b.WorldToLocal) || !a.Min.Equals(b.Min) || !a.Max.Equals(b.Max))
                    return false;
            }
            return true;
        }

        private short WaterAt(int x, int y, float height, MapStyle style, byte layer)
        {
            if (_poolOf != null)
            {
                int k = _poolOf[y * Width + x];
                if (k > 0)
                    return height <= _poolLevel[k - 1] ? _poolClass[k - 1] : layer;
                return height < style.WaterHeight ? (short)(WaterClass + (int)style.WaterType) : layer;
            }
            IReadOnlyList<WaterPool> pools = style.Pools;
            if (pools != null && pools.Count > 0)
            {
                Vector2 w = PixelCentreWorld(x, y);
                var p = new Vector3(w.x, height, w.y);
                for (int k = 0; k < pools.Count; k++)
                    if (pools[k].Contains(p))
                        return height <= pools[k].Height ? (short)(WaterClass + (int)pools[k].Type) : layer;
            }
            return height < style.WaterHeight ? (short)(WaterClass + (int)style.WaterType) : layer;
        }

        /// <summary>The water level over a pixel, found as in <see cref="WaterAt"/>: its pool's, else the main level.</summary>
        private float WaterLevelAt(int x, int y, float height, MapStyle style)
        {
            if (_poolOf != null)
            {
                int k = _poolOf[y * Width + x];
                return k > 0 ? _poolLevel[k - 1] : style.WaterHeight;
            }
            IReadOnlyList<WaterPool> pools = style.Pools;
            if (pools != null && pools.Count > 0)
            {
                Vector2 w = PixelCentreWorld(x, y);
                var p = new Vector3(w.x, height, w.y);
                for (int k = 0; k < pools.Count; k++)
                    if (pools[k].Contains(p))
                        return pools[k].Height;
            }
            return style.WaterHeight;
        }

        /// <summary>Whether any cover is drawn in this style: the raster has cover and one of its settings is on.</summary>
        private bool CoverOn(MapStyle style) => _cover != null && (style.Foliage || style.Structures);

        /// <summary>
        /// How a pixel with cover or canopy is drawn. The canopy shows when leaves are on and the highest leaves'
        /// top within the canopy radius is above the water; leaves are only ever drawn as the canopy, and a trunk or
        /// pole well under it (canopy over half strength) is too, so trees show no trunk dots. With leaves on, a
        /// trunk is otherwise drawn only when zoomed in close (<see cref="TrunkDetailMetresPerPixel"/>); farther out
        /// it is ground or canopy. Other cover is drawn as itself when its setting is on and its top is above the
        /// water (a raised piece's light tint then goes over the canopy there, if any), else the canopy over it
        /// (if any) shows.
        /// Depends on nothing but the pixel itself, so an in-place recolour need not look at neighbours.
        /// </summary>
        private byte CoverUpAt(int x, int y, int i, MapStyle style)
        {
            var kind = (CoverKind)_cover[i];
            float ground = _height[i];
            float level = WaterLevelAt(x, y, ground, style);
            bool canopy = style.Foliage && CanopyHere(i) && !CoverRules.Submerged(ground, _canopyTop[i], level);
            if (kind == CoverKind.Foliage)
                return canopy ? CoverAsCanopy : CoverHidden;
            if (canopy && (kind == CoverKind.Trunk || kind == CoverKind.Pole) && _canopy[i] > 127)
                return CoverAsCanopy;
            bool farTrunk = kind == CoverKind.Trunk && style.Foliage && MetresPerPixel > TrunkDetailMetresPerPixel;
            if (!farTrunk && kind != CoverKind.None && CoverRules.Shown(kind, style.Foliage, style.Structures) &&
                !CoverRules.Submerged(ground, _coverTop[i], level))
                return canopy && kind == CoverKind.Raised ? CoverOverCanopy : CoverDrawn;
            return canopy ? CoverAsCanopy : CoverHidden;
        }

        /// <summary>The most common ground type in the 3 x 3 around a pixel; a tie keeps the pixel's own.</summary>
        private byte Majority(int x, int y)
        {
            byte own = _layer[y * Width + x];
            if (own == NoTerrain)
                return own; // unsampled ground stays out of bounds; it is not speckle
            int x0 = Mathf.Max(0, x - 1), x1 = Mathf.Min(Width - 1, x + 1);
            int y0 = Mathf.Max(0, y - 1), y1 = Mathf.Min(Rows - 1, y + 1);
            int ownCount = 0, cells = 0;
            for (int ny = y0; ny <= y1; ny++)
            for (int nx = x0; nx <= x1; nx++)
            {
                byte l = _layer[ny * Width + nx];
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
                byte l = _layer[ny * Width + nx];
                if (l == NoTerrain || l == own || l == best) continue;
                int count = 0;
                for (int my = y0; my <= y1; my++)
                for (int mx = x0; mx <= x1; mx++)
                    if (_layer[my * Width + mx] == l) count++;
                if (count > bestCount) { bestCount = count; best = l; }
            }
            return best;
        }

        /// <summary>Marks the pixels of row <paramref name="y"/> whose row neighbours within the blend reach match them.</summary>
        private void MarkRowSame(int y)
        {
            int row = y * Width;
            for (int x = 0; x < Width; x++)
                _rowSame[row + x] = RowSameAt(x, row);
        }

        private byte RowSameAt(int x, int row)
        {
            int r = _blendReach;
            short key = _class[row + x];
            for (int d = -r; d <= r; d++)
                if (_class[row + Mathf.Clamp(x + d, 0, Width - 1)] != key)
                    return 0;
            return 1;
        }

        /// <summary>
        /// Whether a new water level can be drawn by patching <paramref name="output"/>: it is the picture this raster
        /// last composed in full, with the same look (shading, edge shadow, night, cover settings).
        /// </summary>
        internal bool CanRecolourInPlace(MapStyle style, BigArray<Color32> output) =>
            _composed && output != null && ReferenceEquals(output, _composedInto) && style.Hillshade == _composedHillshade &&
            style.Boundary == _composedBoundary && style.Night == _composedNight &&
            style.Foliage == _composedFoliage && style.Structures == _composedStructures;

        /// <summary>
        /// Draws a new water level by patching the shown picture: only pixels that turn to or from water, or whose cover
        /// or canopy goes under or comes up, change, and the pixels within the blend reach of them (a pixel's colour
        /// depends on nothing further; hill shading only on heights; the canopy's softness and shading only on the
        /// cover; a structure's edge on its four neighbours). Marks the changed
        /// 32 px blocks in <see cref="DirtyBlocks"/>. Returns how many pixels turned, or -1 if cancelled (then the next
        /// recolour must be a full one).
        /// </summary>
        internal int RecolourInPlace(MapStyle style, BigArray<Color32> output, Func<bool> cancelled)
        {
            int w = Width, h = Rows, r = _blendReach;
            _composed = false; // until this finishes, the picture and the raster don't agree
            bool coverOn = CoverOn(style); // the same as when composed (CanRecolourInPlace), so _coverUp is current
            PreparePools(style.Pools);
            _changed.Clear();
            EnsureBlockStats();
            // Which levels moved since the shown picture, and between which heights: only ground in those bands
            // can turn. Anything else that changed (water type, pool outlines or types) means looking everywhere.
            bool everything = !_drawnValid || style.WaterType != _drawnWaterType || _poolsChangedSinceDrawn ||
                              (_poolOf == null ? 0 : _poolLevel.Length) != _drawnPoolCount;
            bool mainMoved = style.WaterHeight != _drawnWater;
            float mainLo = Mathf.Min(style.WaterHeight, _drawnWater), mainHi = Mathf.Max(style.WaterHeight, _drawnWater);
            bool poolMoved = false;
            float poolLo = float.MaxValue, poolHi = float.MinValue;
            if (!everything && _poolOf != null)
                for (int k = 0; k < _poolLevel.Length; k++)
                {
                    if (_poolClass[k] != _drawnPoolClass[k])
                        everything = true;
                    if (_poolLevel[k] != _drawnPoolLevel[k])
                    {
                        poolMoved = true;
                        poolLo = Mathf.Min(poolLo, Mathf.Min(_poolLevel[k], _drawnPoolLevel[k]));
                        poolHi = Mathf.Max(poolHi, Mathf.Max(_poolLevel[k], _drawnPoolLevel[k]));
                    }
                }

            int across = BlocksAcross(w), down = BlocksAcross(h), scanned = 0;
            for (int by = 0; by < down; by++)
            {
                if (cancelled != null && cancelled())
                    return -1;
                for (int bx = 0; bx < across; bx++)
                {
                    int b = by * across + bx;
                    bool look = everything ||
                                (mainMoved && _blockMainMin[b] <= mainHi && _blockMainMax[b] >= mainLo) ||
                                (poolMoved && _blockPoolMin[b] <= poolHi && _blockPoolMax[b] >= poolLo);
                    if (!look)
                        continue;
                    int x0 = bx << BlockShift, x1 = Math.Min(w, x0 + BlockSize);
                    int y0 = by << BlockShift, y1 = Math.Min(h, y0 + BlockSize);
                    scanned += (x1 - x0) * (y1 - y0);
                    for (int y = y0; y < y1; y++)
                    {
                        int row = y * w;
                        for (int x = x0; x < x1; x++)
                        {
                            int i = row + x;
                            byte l = _clean[i];
                            if (l == NoTerrain)
                                continue;
                            short c = WaterAt(x, y, _height[i], style, l);
                            bool turned = c != _class[i];
                            if (turned)
                                _class[i] = c;
                            if (coverOn && (_cover[i] != 0 || CanopyHere(i)))
                            {
                                byte up = CoverUpAt(x, y, i, style);
                                if (up != _coverUp[i])
                                {
                                    _coverUp[i] = up;
                                    turned = true;
                                }
                            }
                            if (turned)
                                _changed.Add(i);
                        }
                    }
                }
            }
            if (_dirty == null || _dirty.Length != w * h)
            {
                _dirty = new BigArray<byte>(w * h);
                _dirtyRows = new bool[h];
            }
            int blocks = MipChain.BlocksAcross(w) * MipChain.BlocksAcross(h);
            if (DirtyBlocks == null || DirtyBlocks.Length != blocks)
                DirtyBlocks = new bool[blocks];
            for (int at = 0; at < _changed.Count; at++)
            {
                int i = _changed[at], y = i / w, x = i - y * w, row = y * w;
                for (int d = -r; d <= r; d++)
                {
                    int xx = x + d;
                    if (xx >= 0 && xx < w)
                        _rowSame[row + xx] = RowSameAt(xx, row);
                }
                int x0 = Math.Max(0, x - r), x1 = Math.Min(w - 1, x + r), y0 = Math.Max(0, y - r), y1 = Math.Min(h - 1, y + r);
                for (int yy = y0; yy <= y1; yy++)
                {
                    _dirtyRows[yy] = true;
                    int rr = yy * w;
                    for (int xx = x0; xx <= x1; xx++)
                        _dirty[rr + xx] = 1;
                }
                MipChain.MarkDirty(DirtyBlocks, w, x0, y0, x1, y1);
            }

            var inside = new bool[w];
            var ctx = new Context(style, coverOn);
            for (int y = 0; y < h; y++)
            {
                if (!_dirtyRows[y])
                    continue;
                _dirtyRows[y] = false;
                FillInside(y, inside);
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    if (_dirty[row + x] == 0)
                        continue;
                    _dirty[row + x] = 0;
                    output[row + x] = Pixel(x, y, inside[x], ref ctx);
                }
            }
            _composed = true;
            RememberDrawn(style);
            LastScanned = scanned;
            return _changed.Count;
        }

        /// <summary>True when everything within the blend reach shows the same as this pixel: no blending needed.</summary>
        private bool Uniform(int x, int y)
        {
            int i = y * Width + x;
            short key = _class[i];
            for (int d = -_blendReach; d <= _blendReach; d++)
            {
                int j = Mathf.Clamp(y + d, 0, Rows - 1) * Width + x;
                if (_rowSame[j] == 0 || _class[j] != key)
                    return false;
            }
            return true;
        }

        private Color32 Pixel(int x, int y, bool centreInside, ref Context c)
        {
            int i = y * Width + x;
            float lineMetres = _lineDist[i] * MetresPerPixel;
            bool bounded = _polygons.Count > 0;
            float edgeHalf = Mathf.Max(BlendMetres / 2f, MetresPerPixel);
            BigArray<byte> edgeShade = EdgeShade;
            if (edgeShade != null)
                edgeShade[i] = 255;
            Color32 colour;
            if (bounded && !centreInside && lineMetres >= edgeHalf)
                colour = c.Oob; // wholly outside: no need to work out the ground
            else
            {
                // A pixel with no ground data is always out of bounds; only its sampled neighbours soften towards it.
                if (_clean[i] == NoTerrain)
                    colour = c.Oob;
                else
                {
                    float shade = c.Style.Hillshade ? Shade(x, y) : 1f;
                    colour = Uniform(x, y) ? Solid(i, shade, ref c) : Blended(x, y, shade, ref c);
                    // What stands on the ground, only inside the playable area and above the water.
                    if (c.Cover && centreInside && _coverUp[i] != CoverHidden)
                        colour = CoverColour(x, y, i, colour, shade != 1f ? Scale(c.Layers[_clean[i]], shade) : c.Layers[_clean[i]], ref c);
                }
                // The edge of the playable area: out of bounds blends in over the same width as ground types.
                if (bounded && lineMetres < edgeHalf)
                    colour = Blend(c.Oob, colour, Mathf.Clamp01(0.5f + (centreInside ? lineMetres : -lineMetres) / (2f * edgeHalf)));
                // A soft shadow just inside it, instead of a line.
                if (bounded && c.Style.Boundary && centreInside && lineMetres < ShadowMetres)
                {
                    float factor = EdgeShadowFactor(lineMetres);
                    colour = Scale(colour, factor);
                    if (edgeShade != null)
                        edgeShade[i] = ToByte(factor * 255f);
                }
            }
            return colour;
        }

        /// <summary>
        /// A drawn cover pixel over its ground colour: the canopy darkens and greens the ground (<see cref="CanopyColour"/>),
        /// structures and trunks take the pixel's own dry ground type (shaded, never blended or water), structures with a dark edge where they end, trunks and poles are solid, raised pieces tint the
        /// shaded ground lightly.
        /// </summary>
        private Color32 CoverColour(int x, int y, int i, Color32 ground, Color32 dry, ref Context c)
        {
            if (_coverUp[i] == CoverAsCanopy)
                return CanopyColour(x, y, i, ground);
            if (_coverUp[i] == CoverOverCanopy)
                return Blend(CanopyColour(x, y, i, ground), c.Raised, 0.35f);
            switch ((CoverKind)_cover[i])
            {
                case CoverKind.Structure:
                    // The raster's own edge counts as more structure, so tiles cut through one draw no edge there.
                    bool inner = (x == 0 || SolidAt(i - 1)) && (x == Width - 1 || SolidAt(i + 1)) &&
                                 (y == 0 || SolidAt(i - Width)) && (y == Rows - 1 || SolidAt(i + Width));
                    return StructureColour(x, y, i, dry, inner);
                case CoverKind.Trunk:
                case CoverKind.Pole:
                    return Scale(dry, TrunkDarken);
                case CoverKind.Raised:
                    return Blend(ground, c.Raised, 0.35f);
                default:
                    return ground;
            }
        }

        /// <summary>
        /// The soft canopy over a ground colour: the ground darkened and greened, shaded from the blurred canopy's own
        /// slope against the north-west light (lit rim north-west, shaded rim south-east), blended in by the canopy's
        /// strength there.
        /// </summary>
        private Color32 CanopyColour(int x, int y, int i, Color32 ground)
        {
            BigArray<ushort> f = _canopyField;
            int west = x > 0 ? i - 1 : i, east = x < Width - 1 ? i + 1 : i;
            int south = y > 0 ? i - Width : i, north = y < Rows - 1 ? i + Width : i;
            // Slope per pixel (0..1 coverage); the canopy is a low bump, so its surface faces against the slope.
            float gx = (f[east] - f[west]) * (0.5f / FieldOne), gy = (f[north] - f[south]) * (0.5f / FieldOne);
            // The light's direction across the map (x east, y north), as in Shade.
            float lx = LightX / LightFlat, ly = LightZ / LightFlat;
            // The steepest slope of the softened edge is about one over the blur's width: scale it to -1..1.
            float facing = Mathf.Clamp(-(gx * lx + gy * ly) * (2 * _canopyRadius + 1), -1f, 1f);
            float shade = 1f + CanopyShading * facing;
            var tint = new Color32(ToByte(ground.r * CanopyTintR * shade), ToByte(ground.g * CanopyTintG * shade),
                ToByte(ground.b * CanopyTintB * shade), ground.a);
            return Blend(ground, tint, CanopyStrength * _canopy[i] / 255f);
        }

        /// <summary>
        /// A structure pixel from the ground it stands on: the ground half desaturated and darkened, shaded from the
        /// slope of the structure's tops against the north-west light (as the canopy is), and darker again at its edge.
        /// A neighbour that is not structure counts as the pixel's own height, so an edge shows no false slope.
        /// </summary>
        private Color32 StructureColour(int x, int y, int i, Color32 ground, bool inner)
        {
            float own = _height[i] + CoverRules.DecodeTop(_coverTop[i]);
            int west = x > 0 ? i - 1 : i, east = x < Width - 1 ? i + 1 : i;
            int south = y > 0 ? i - Width : i, north = y < Rows - 1 ? i + Width : i;
            float hw = StructureTop(west, own), he = StructureTop(east, own);
            float hs = StructureTop(south, own), hn = StructureTop(north, own);
            // Slope in metres per metre; a surface rising towards the south-east faces the north-west light.
            float gx = (he - hw) * (0.5f / MetresPerPixel), gy = (hn - hs) * (0.5f / MetresPerPixel);
            float lx = LightX / LightFlat, ly = LightZ / LightFlat;
            float facing = Mathf.Clamp(-(gx * lx + gy * ly), -1f, 1f);
            if (float.IsNaN(facing))
                facing = 0f;
            float lum = 0.299f * ground.r + 0.587f * ground.g + 0.114f * ground.b;
            float k = StructureDarken * (1f + StructureShading * facing) * (inner ? 1f : StructureEdgeDarken);
            float keep = 1f - StructureDesaturate;
            return new Color32(ToByte((ground.r * keep + lum * StructureDesaturate) * k),
                ToByte((ground.g * keep + lum * StructureDesaturate) * k),
                ToByte((ground.b * keep + lum * StructureDesaturate) * k), ground.a);
        }

        /// <summary>A neighbour's roof height (ground plus top) if it shows a structure, else <paramref name="own"/>.</summary>
        private float StructureTop(int j, float own) =>
            _coverUp[j] == CoverDrawn && (CoverKind)_cover[j] == CoverKind.Structure
                ? _height[j] + CoverRules.DecodeTop(_coverTop[j])
                : own;

        /// <summary>Whether a pixel shows a structure, trunk or pole (drawn as itself: setting on, above the water).</summary>
        private bool SolidAt(int j)
        {
            if (_coverUp[j] != CoverDrawn)
                return false;
            var k = (CoverKind)_cover[j];
            return k == CoverKind.Structure || k == CoverKind.Trunk || k == CoverKind.Pole;
        }

        private Color32 Solid(int i, float shade, ref Context c)
        {
            if (_class[i] >= WaterClass)
                return c.Waters[Mathf.Clamp(_class[i] - WaterClass, 0, c.Waters.Length - 1)];
            Color32 colour = c.Layers[_clean[i]];
            return shade != 1f ? Scale(colour, shade) : colour;
        }

        /// <summary>
        /// A pixel near where ground types (or land and water) meet: the weighted average of the colours around it
        /// within the blend radius, so neighbouring ground fades into each other over about a metre.
        /// </summary>
        private Color32 Blended(int x, int y, float shade, ref Context c)
        {
            float r = 0f, g = 0f, b = 0f, total = 0f;
            int reach = _blendReach;
            for (int dy = -reach; dy <= reach; dy++)
            {
                float wy = _blendWeight[dy < 0 ? -dy : dy];
                int row = Mathf.Clamp(y + dy, 0, Rows - 1) * Width;
                for (int dx = -reach; dx <= reach; dx++)
                {
                    float w = wy * _blendWeight[dx < 0 ? -dx : dx];
                    int j = row + Mathf.Clamp(x + dx, 0, Width - 1);
                    Color32 s;
                    float f = 1f;
                    if (_clean[j] == NoTerrain)
                        s = c.Oob;
                    else if (_class[j] >= WaterClass)
                        s = c.Waters[Mathf.Clamp(_class[j] - WaterClass, 0, c.Waters.Length - 1)];
                    else
                    {
                        s = c.Layers[_clean[j]];
                        f = shade;
                    }
                    r += w * s.r * f;
                    g += w * s.g * f;
                    b += w * s.b * f;
                    total += w;
                }
            }
            return new Color32(ToByte(r / total), ToByte(g / total), ToByte(b / total), 255);
        }

        /// <summary>clamp(1 + 0.6 n.L - 0.6 L.y, 0.75, 1.15), with the slope measured over a fixed ground distance.</summary>
        private float Shade(int x, int y)
        {
            float s = ShadeSpanMetres / MetresPerPixel;
            float hw = HeightAt(x - s, y), he = HeightAt(x + s, y);
            float hs = HeightAt(x, y - s), hn = HeightAt(x, y + s);
            float span = 2f * ShadeSpanMetres;
            float nx = -(he - hw) / span, ny = 1f, nz = -(hn - hs) / span;
            float len = Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
            float dot = (nx * LightX + ny * LightY + nz * LightZ) / len;
            float shade = 1f + 0.6f * dot - 0.6f * LightY;
            // A height that is not a number (the game returns a few) would turn this pixel black; draw it flat.
            if (float.IsNaN(shade) || float.IsInfinity(shade))
                return 1f;
            return Mathf.Clamp(shade, 0.75f, 1.15f);
        }

        /// <summary>Height at a fractional pixel position (pixel centres at whole numbers), bilinear, edges clamped.</summary>
        private float HeightAt(float fx, float fy)
        {
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            float h00 = HeightAtPixel(x0, y0), h10 = HeightAtPixel(x0 + 1, y0);
            float h01 = HeightAtPixel(x0, y0 + 1), h11 = HeightAtPixel(x0 + 1, y0 + 1);
            return Mathf.Lerp(Mathf.Lerp(h00, h10, tx), Mathf.Lerp(h01, h11, tx), ty);
        }

        private float HeightAtPixel(int x, int y)
        {
            x = Mathf.Clamp(x, 0, Width - 1);
            y = Mathf.Clamp(y, 0, Rows - 1);
            return _height[y * Width + x];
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

        private static byte ToByte(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v), 0, 255);
    }
}
