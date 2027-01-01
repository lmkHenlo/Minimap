using System;
using System.Collections.Generic;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Where the overhead view is cut open so roofs, ceilings and overhangs don't hide the ground played on: for each
    /// cell of a coarse grid, the height (one of a few) everything above which is left out, or none. Never changed once made.
    /// </summary>
    internal sealed class RoofMap
    {
        internal readonly Vector2 Origin;
        internal readonly float Cell;
        internal readonly int Columns, Rows;
        /// <summary>Per cell: 0 for no cut, else 1 + an index into <see cref="Heights"/>.</summary>
        internal readonly BigArray<byte> Cut;
        /// <summary>The world heights the view is cut at.</summary>
        internal readonly float[] Heights;
        /// <summary>The play boundary: nothing outside it is cut open. Null when it isn't known.</summary>
        private readonly Vector2[][] _boundary;
        /// <summary>The cells each cut lies in (none: no width), and how many cells are cut: counted once, the grid can be big.</summary>
        private readonly RectInt[] _extents;
        internal readonly int CutCells;
        /// <summary>How bright the ground under an opened roof is shown (1 = as rendered, without shadows).</summary>
        internal readonly float Dim;
        /// <summary>From this index on the cuts are right under the leaves of giant trees, not under roofs.</summary>
        internal readonly int FirstTree;
        /// <summary>How many cells are cut under trees (<see cref="CutCells"/> counts only those under roofs).</summary>
        internal readonly int TreeCells;
        /// <summary>Which cells have only water or lava (or nothing) to show under a cut; null when not known.</summary>
        internal BigArray<bool> Wet;
        /// <summary>The whole view is made without shadows: giant trees would put most of the hole in the dark, but for where they are opened.</summary>
        internal bool NoShadows => TreeCells > 0;
        /// <summary>How bright the ground in this opening is shown: under trees always a little darker, so that they can be told.</summary>
        internal float DimOf(int index) => index >= FirstTree ? Mathf.Min(Dim, RoofPlan.PartlyOpenDim) : Dim;

        internal RoofMap(Vector2 origin, float cell, int columns, int rows, BigArray<byte> cut, float[] heights, Vector2[][] boundary = null, float dim = 1f, int firstTree = int.MaxValue)
        {
            Dim = dim;
            FirstTree = Mathf.Min(firstTree, heights.Length);
            _boundary = boundary != null && boundary.Length > 0 ? boundary : null;
            Origin = origin;
            Cell = cell;
            Columns = columns;
            Rows = rows;
            Cut = cut;
            Heights = heights;
            _extents = new RectInt[heights.Length];
            var left = new int[heights.Length];
            var right = new int[heights.Length];
            var bottom = new int[heights.Length];
            var top = new int[heights.Length];
            for (int k = 0; k < heights.Length; k++)
            {
                left[k] = bottom[k] = int.MaxValue;
                right[k] = top[k] = -1;
            }
            for (int y = 0, i = 0; y < rows; y++)
            for (int x = 0; x < columns; x++, i++)
            {
                int k = cut[i] - 1;
                if (k < 0) continue;
                if (k < FirstTree) CutCells++;
                else TreeCells++;
                if (x < left[k]) left[k] = x;
                if (x > right[k]) right[k] = x;
                if (y < bottom[k]) bottom[k] = y;
                top[k] = y;
            }
            for (int k = 0; k < heights.Length; k++)
                if (top[k] >= 0)
                    _extents[k] = new RectInt(left[k], bottom[k], right[k] - left[k] + 1, top[k] - bottom[k] + 1);
        }

        /// <summary>The cells from a height's extent that a rect of the world touches, as first and last (none: last before first).</summary>
        private (int x0, int y0, int x1, int y1) Touched(int index, Rect world)
        {
            RectInt e = _extents[index];
            if (e.width == 0)
                return (0, 0, -1, -1);
            return (Mathf.Max(e.xMin, Mathf.FloorToInt((world.xMin - Origin.x) / Cell)), Mathf.Max(e.yMin, Mathf.FloorToInt((world.yMin - Origin.y) / Cell)),
                    Mathf.Min(e.xMax - 1, Mathf.FloorToInt((world.xMax - Origin.x) / Cell)), Mathf.Min(e.yMax - 1, Mathf.FloorToInt((world.yMax - Origin.y) / Cell)));
        }

        private bool Whole(int index, (int x0, int y0, int x1, int y1) t) =>
            t.x0 == _extents[index].xMin && t.y0 == _extents[index].yMin && t.x1 == _extents[index].xMax - 1 && t.y1 == _extents[index].yMax - 1;

        internal Vector2[][] Boundary => _boundary;

        /// <summary>The cut of a cell; the nearest cell's outside the grid.</summary>
        internal byte At(int x, int y) => Cut[Mathf.Clamp(y, 0, Rows - 1) * Columns + Mathf.Clamp(x, 0, Columns - 1)];

        /// <summary>Marks which points of a row are in play (<see cref="Inside"/>): all of them when the boundary isn't known.</summary>
        internal void InPlay(float z, float x0, float step, bool[] inside, List<float> crossings)
        {
            if (_boundary != null)
                Inside(_boundary, z, x0, step, inside, crossings);
            else
                for (int x = 0; x < inside.Length; x++)
                    inside[x] = true;
        }

        /// <summary>The cut (as in <see cref="Cut"/>) of the cell holding a world point; none outside the grid.</summary>
        internal byte CutAt(float x, float z)
        {
            int cx = Mathf.FloorToInt((x - Origin.x) / Cell), cy = Mathf.FloorToInt((z - Origin.y) / Cell);
            return cx < 0 || cy < 0 || cx >= Columns || cy >= Rows ? (byte)0 : Cut[cy * Columns + cx];
        }

        /// <summary>The cuts (indices into <see cref="Heights"/>) any cell touching the rect uses, in order.</summary>
        internal List<int> UsedIn(Rect world)
        {
            var used = new List<int>();
            for (int k = 0; k < Heights.Length; k++)
            {
                (int x0, int y0, int x1, int y1) t = Touched(k, world);
                bool any = _extents[k].width > 0 && Whole(k, t);
                byte want = (byte)(k + 1);
                for (int y = t.y0; y <= t.y1 && !any; y++)
                    for (int x = t.x0; x <= t.x1 && !any; x++)
                        any = Cut[y * Columns + x] == want;
                if (any) used.Add(k);
            }
            return used;
        }

        /// <summary>
        /// The part of a w x h picture of <paramref name="world"/> that the cells cut at height <paramref name="index"/>
        /// lie in; empty when there are none. Only this much needs rendering for that cut.
        /// </summary>
        internal RectInt PixelArea(int index, Rect world, int w, int h)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            byte want = (byte)(index + 1);
            // Only the picture's own cells: a detail tile covers a few hundred of a hole's many thousands.
            (int x0, int y0, int x1, int y1) t = Touched(index, world);
            if (_extents[index].width > 0 && Whole(index, t))
                (x0, y0, x1, y1) = t;
            else
                for (int y = t.y0; y <= t.y1; y++)
                for (int x = t.x0; x <= t.x1; x++)
                    if (Cut[y * Columns + x] == want)
                    {
                        x0 = Math.Min(x0, x);
                        x1 = Math.Max(x1, x);
                        y0 = Math.Min(y0, y);
                        y1 = Math.Max(y1, y);
                    }
            if (x1 < 0)
                return default;
            int left = Mathf.Clamp(Mathf.FloorToInt((Origin.x + x0 * Cell - world.xMin) / world.width * w) - 1, 0, w);
            int right = Mathf.Clamp(Mathf.CeilToInt((Origin.x + (x1 + 1) * Cell - world.xMin) / world.width * w) + 1, 0, w);
            int bottom = Mathf.Clamp(Mathf.FloorToInt((Origin.y + y0 * Cell - world.yMin) / world.height * h) - 1, 0, h);
            int top = Mathf.Clamp(Mathf.CeilToInt((Origin.y + (y1 + 1) * Cell - world.yMin) / world.height * h) + 1, 0, h);
            return right <= left || top <= bottom ? default : new RectInt(left, bottom, right - left, top - bottom);
        }

        /// <summary>
        /// Puts the pixels cut at height <paramref name="index"/> from a render cut there into the w x h picture of
        /// <paramref name="world"/>, bottom row first. The render shows just the picture's <paramref name="area"/>. Its ground
        /// (<see cref="SceneImage.Nothing"/> where there is none: left as it was) has no shadows, so it is shown a little darker where only parts of the hole are covered (<see cref="DimOf"/>).
        /// </summary>
        internal void Blend(int index, Rect world, int w, int h, RectInt area, BigArray<Color32> cut, BigArray<Color32> into)
        {
            if (cut.Length < area.width * area.height || into.Length != w * h || area.xMin < 0 || area.yMin < 0 || area.xMax > w || area.yMax > h)
                throw new ArgumentException("The renders must fit together.");
            var column = new int[w];
            for (int x = 0; x < w; x++)
            {
                int c = Mathf.FloorToInt((world.xMin + (x + 0.5f) * world.width / w - Origin.x) / Cell);
                column[x] = c < 0 || c >= Columns ? -1 : c;
            }
            byte want = (byte)(index + 1);
            int dim = Mathf.RoundToInt(DimOf(index) * 256f);
            byte shade = (byte)Mathf.RoundToInt((1f - DimOf(index)) * 128f);
            var inside = new bool[w];
            var crossings = new List<float>();
            for (int y = area.yMin; y < area.yMax; y++)
            {
                int cy = Mathf.FloorToInt((world.yMin + (y + 0.5f) * world.height / h - Origin.y) / Cell);
                if (cy < 0 || cy >= Rows) continue;
                int row = y * w, from = (y - area.yMin) * area.width - area.xMin, crow = cy * Columns;
                if (_boundary != null)
                    Inside(_boundary, world.yMin + (y + 0.5f) * world.height / h, world.xMin, world.width / w, inside, crossings);
                for (int x = area.xMin; x < area.xMax; x++)
                    if ((_boundary == null || inside[x]) && column[x] >= 0 && Cut[crow + column[x]] == want)
                    {
                        Color32 c = cut[from + x];
                        if (SceneImage.IsNothing(c))
                            continue; // the cut is below everything there is here
                        if (dim != 256)
                            c = new Color32((byte)(c.r * dim >> 8), (byte)(c.g * dim >> 8), (byte)(c.b * dim >> 8), SceneImage.IsObject(c) ? c.a : shade);
                        into[row + x] = c;
                    }
            }
        }

        /// <summary>
        /// Marks which points of a row at height <paramref name="z"/> are inside the outlines (even-odd, as the drawn map
        /// has it): the middles of steps of <paramref name="step"/> from <paramref name="x0"/>.
        /// </summary>
        internal static void Inside(Vector2[][] outlines, float z, float x0, float step, bool[] inside, List<float> crossings)
        {
            crossings.Clear();
            foreach (Vector2[] line in outlines)
                for (int k = 0; k < line.Length; k++)
                {
                    Vector2 a = line[k], b = line[(k + 1) % line.Length];
                    if ((a.y > z) != (b.y > z))
                        crossings.Add(a.x + (z - a.y) / (b.y - a.y) * (b.x - a.x));
                }
            crossings.Sort();
            int next = 0;
            bool now = false;
            for (int x = 0; x < inside.Length; x++)
            {
                float at = x0 + (x + 0.5f) * step;
                for (; next < crossings.Count && crossings[next] <= at; next++)
                    now = !now;
                inside[x] = now;
            }
        }
    }

    /// <summary>
    /// The upward-facing surfaces found at each cell of a grid, highest first (up to <see cref="Layers"/>), and how high
    /// the open air over each goes.
    /// </summary>
    internal sealed class RoofColumns
    {
        internal const int Layers = 8;

        internal readonly Vector2 Origin;
        internal readonly float Cell;
        internal readonly int Columns, Rows;
        /// <summary>Surface heights, <see cref="Layers"/> per cell; not a number where there is none (the first also for a ceiling that is solid only from below).</summary>
        internal BigArray<float> Surface { get; private set; }
        /// <summary>The underside of whatever is over each surface; not a number for the highest one, or when it is inside something solid.</summary>
        internal BigArray<float> Under { get; private set; }
        /// <summary>The height of the terrain, or of the highest piece of ground laid over it; negative infinity where there is none.</summary>
        internal BigArray<float> Ground { get; private set; }
        /// <summary>The ground each cell shows, once <see cref="RoofPlan.Make"/> has chosen it; negative infinity where there is none.</summary>
        internal BigArray<float> Floor;
        /// <summary>Whether the cell's highest surface is the terrain itself.</summary>
        internal BigArray<bool> OpenTerrain { get; private set; }
        /// <summary>
        /// Between which surfaces of a cell and its neighbour to the east (first) and north (second) something solid stands:
        /// a bit for each two.
        /// </summary>
        private BigArray<ulong> _walls;

        /// <param name="later">Without its arrays, which <see cref="Make"/> then makes (on a worker: they are big).</param>
        internal RoofColumns(Vector2 origin, float cell, int columns, int rows, bool later = false)
        {
            Origin = origin;
            Cell = cell;
            Columns = columns;
            Rows = rows;
            if (!later)
                Make();
        }

        internal void Make()
        {
            int n = Columns * Rows;
            Surface = BigArray<float>.Unset(n * Layers);
            Under = BigArray<float>.Unset(n * Layers);
            Surface.Fill(float.NaN);
            Under.Fill(float.NaN);
            OpenTerrain = new BigArray<bool>(n);
            Ground = BigArray<float>.Unset(n);
            Ground.Fill(float.NegativeInfinity);
            _walls = new BigArray<ulong>(n * 2);
        }

        /// <summary>Frees all but the <see cref="Floor"/>, which is all that is needed once the roofs are planned (some 40 MB).</summary>
        internal void FreeSurfaces()
        {
            Surface.Dispose();
            Under.Dispose();
            OpenTerrain.Dispose();
            Ground.Dispose();
            _walls.Dispose();
        }

        /// <summary>
        /// The pairs of neighbouring surfaces a wall may stand between: those under different things (the sky and a shell, a
        /// ceiling and a shell). As surface, neighbour's surface and a height in the open air of both to look across at (not
        /// a number when they share none, so that nothing leads across).
        /// </summary>
        internal IEnumerable<(int from, int to, float at)> DoubtfulSteps()
        {
            for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                int i = y * Columns + x;
                for (int d = 0; d < 2; d++)
                {
                    int j = d == 0 ? (x + 1 < Columns ? i + 1 : -1) : (y + 1 < Rows ? i + Columns : -1);
                    if (j < 0 || (float.IsNaN(Surface[i * Layers + 1]) && float.IsNaN(Surface[j * Layers + 1])))
                        continue; // both open to the sky
                    for (int m = i * Layers; m < (i + 1) * Layers; m++)
                    {
                        if (!RoofPlan.Valid(this, m))
                            continue;
                        for (int k = j * Layers; k < (j + 1) * Layers; k++)
                        {
                            if (!RoofPlan.Valid(this, k))
                                continue;
                            float a = RoofPlan.Top(Under[m]), b = RoofPlan.Top(Under[k]);
                            if (Mathf.Abs(a - b) <= 2f || !RoofPlan.MayLead(this, m, k))
                                continue;
                            float low = Mathf.Max(Surface[m], Surface[k]), room = Mathf.Min(a, b) - low;
                            yield return (m, k, room < 0.3f ? float.NaN : low + Mathf.Min(1f, room * 0.5f));
                        }
                    }
                }
            }
        }

        /// <summary>Something solid stands between two neighbouring surfaces (see <see cref="DoubtfulSteps"/>).</summary>
        internal void SetWall(int a, int b)
        {
            (int at, int bit) = Wall(a, b);
            _walls[at] |= 1UL << bit;
        }

        internal bool Walled(int a, int b)
        {
            (int at, int bit) = Wall(a, b);
            return (_walls[at] & (1UL << bit)) != 0;
        }

        private (int at, int bit) Wall(int a, int b)
        {
            if (a > b)
                (a, b) = (b, a);
            int cell = a / Layers, other = b / Layers;
            return (cell * 2 + (other == cell + 1 && Columns > 1 ? 0 : 1), a % Layers * Layers + b % Layers);
        }

        /// <summary>Whether a surface at about this height is known at the cell.</summary>
        internal bool Has(int cell, float height)
        {
            for (int k = 0; k < Layers; k++)
                if (Mathf.Abs(Surface[cell * Layers + k] - height) < 0.2f) // false for an empty place
                    return true;
            return false;
        }

        /// <summary>Adds a surface below the highest one, in order; the lowest falls off a full cell.</summary>
        internal void Insert(int cell, float height, float under)
        {
            for (int k = 1; k < Layers; k++)
            {
                int m = cell * Layers + k;
                if (Surface[m] > height)
                    continue;
                float h = Surface[m], u = Under[m];
                Surface[m] = height;
                Under[m] = under;
                if (float.IsNaN(h))
                    return;
                height = h;
                under = u;
            }
        }
    }

    /// <summary>
    /// Decides which surface of each cell the map should show, and from that where to cut. What can be walked to from
    /// the tee, the cup or open terrain is ground: the highest such surface shows, so bridges and platforms stay. Covered
    /// cells nothing walks to take the surface level with the ground beside them, unless a wall is between: small shells
    /// closed off all round (domes, hollow rocks, towers) are things, not roofs, and stay whole.
    /// </summary>
    internal static class RoofPlan
    {
        /// <summary>Open air (metres) needed between ground and what is over it to count as covered, not touching.</summary>
        internal const float MinClearance = 2.5f;
        /// <summary>Steepest step between neighbouring cells that can be walked, in height per cell width.</summary>
        internal const float MaxStep = 1.2f;
        /// <summary>Smaller covered patches (square metres) are left as they are: awnings, signs, rock lips.</summary>
        internal const float MinArea = 60f;
        /// <summary>
        /// Least to open in one piece (square metres): less is a pillar's top, a tower's cap or a hut's roof, and looks
        /// better whole. In caves and under giant trees <see cref="MinArea"/> will do.
        /// </summary>
        internal const float LeastOpening = 600f;
        /// <summary>A place closed off all round is opened from this size (square metres): a hall, not a shell.</summary>
        internal const float HallArea = 900f;
        /// <summary>Most cut heights, each one more render.</summary>
        internal const int MaxCuts = 5;
        /// <summary>How far (metres) above open ground a cut must be to be used there without a roof found.</summary>
        internal const float TallestOutdoors = 45f;
        /// <summary>How far below a roof's underside to cut: more under a high one, which is seldom level across a cell.</summary>
        private const float UnderRoof = 0.3f, MostUnderRoof = 4f;
        private const float OverGround = 2f, SeedReach = 4f;
        /// <summary>The least height of a cut over the ground it shows; over water or lava more, for its waves (and right over it it looks another colour).</summary>
        private const float OverSurface = 0.75f, OverLiquid = 4f;
        /// <summary>How near (metres) the tee or the cup counts as under a roof.</summary>
        private const float AroundEnds = 6f;
        /// <summary>The steps in which cut heights are tried.</summary>
        private const float HeightStep = 0.25f;
        private const int L = RoofColumns.Layers;
        private const byte None = 255;

        /// <summary>
        /// The cuts for a hole, or null if nothing is covered. <paramref name="seeds"/>: known points on the ground (tee, cup).
        /// <paramref name="pools"/>: places where the water or lava has a level of its own.
        /// </summary>
        internal static RoofMap Make(RoofColumns c, IReadOnlyList<Vector3> seeds, float waterLevel, Vector2[][] boundary = null, IReadOnlyList<WaterPool> pools = null)
        {
            int n = c.Columns * c.Rows;
            using BigArray<bool> play = InPlay(c, boundary);
            using BigArray<byte> shown = Choose(c, seeds, out BigArray<bool> isWalked);
            using BigArray<bool> walked = isWalked;

            // The ground of each cell: the surface shown, or under a solid thing nothing walks on, what it stands on.
            var floor = BigArray<float>.Unset(n);
            for (int i = 0; i < n; i++)
                floor[i] = shown[i] != None && (shown[i] > 0 || walked[i]) ? c.Surface[i * L + shown[i]] : c.Ground[i];
            c.Floor = floor;

            // What is seen of each cell from above: its ground, or the water or lava over it. Every cut must be above that,
            // or the surface itself would be cut away and the bed below it shown.
            using var seen = BigArray<float>.Unset(n);
            var wet = BigArray<bool>.Unset(n);
            for (int i = 0; i < n; i++)
            {
                float level = LevelAt(c, i, waterLevel, pools);
                seen[i] = Mathf.Max(floor[i], level + OverLiquid - OverSurface);
                wet[i] = !(floor[i] > level);
            }

            // How low and high each covered cell can be cut.
            using var lo = new BigArray<float>(n);
            using var hi = new BigArray<float>(n);
            using var covered = new BigArray<bool>(n);
            for (int i = 0; i < n; i++)
            {
                int k = shown[i];
                if (k == None || k == 0 || !play[i])
                    continue;
                float ground = c.Surface[i * L + k], under = c.Under[i * L + k], top = Mathf.Max(ground, seen[i]);
                if (under - top < OverSurface + UnderRoof)
                    continue; // it hangs into the water or lava, or right over it
                covered[i] = true;
                hi[i] = Mathf.Max(under - Mathf.Clamp((under - ground) * 0.05f, UnderRoof, MostUnderRoof), top + OverSurface);
                lo[i] = Mathf.Min(hi[i] - HeightStep, top + OverGround); // wide enough for one of the heights tried to fit in
            }
            int least = Mathf.CeilToInt(MinArea / (c.Cell * c.Cell));
            DropSmall(covered, c.Columns, c.Rows, least);
            float[] heights = CutHeights(covered, lo, hi, least);
            if (heights.Length == 0)
                return null;

            var cut = new BigArray<byte>(n);
            for (int i = 0; i < n; i++)
            {
                if (!covered[i])
                    continue;
                for (int k = 0; k < heights.Length; k++) // ascending: the highest that fits keeps the most of what stands below
                    if (heights[k] >= lo[i] - 0.01f && heights[k] <= hi[i] + 0.01f)
                        cut[i] = (byte)(k + 1);
            }
            FillEnclosed(c, seen, cut, heights);
            TidyPatches(c, seen, cut, heights);
            cut = Widen(c, shown, seen, cut, heights);
            ReachOut(c, shown, seen, cut, heights);
            KeepOffRims(c, seen, cut, heights);
            for (int i = 0; i < n; i++)
                if (!play[i])
                    cut[i] = 0;
            return new RoofMap(c.Origin, c.Cell, c.Columns, c.Rows, cut, heights, boundary) { Wet = wet };
        }

        /// <summary>The level of the water or lava at a cell: that of the pool it is in, else the main one.</summary>
        private static float LevelAt(RoofColumns c, int cell, float main, IReadOnlyList<WaterPool> pools)
        {
            if (pools == null || pools.Count == 0)
                return main;
            var at = new Vector3(c.Origin.x + (cell % c.Columns + 0.5f) * c.Cell, 0f, c.Origin.y + (cell / c.Columns + 0.5f) * c.Cell);
            for (int k = 0; k < pools.Count; k++)
                if (pools[k].Contains(at))
                    return pools[k].Height;
            return main;
        }

        /// <summary>How bright the ground under a roof is shown on holes that are mostly in the open: covered, but plain to see.</summary>
        internal const float PartlyOpenDim = 0.82f;

        /// <summary>
        /// Cuts a planned map down, to the pixel, to where something really is over each cut: <paramref name="over"/> has a
        /// render per height of what is above it (null: not known, all of it stays), w x h pixels of
        /// <paramref name="pixel"/> metres from the plan's corner, on <see cref="SceneImage.Nothing"/>; their colours are
        /// overwritten. Everywhere else the plain view shows, shadows and all, and where less than
        /// <paramref name="leastArea"/> (square metres) of roof in one piece would be opened, unless one of
        /// <paramref name="ends"/> (the tee, the cup) is under it. Nor is a roof with no ground to show under it, but for in
        /// a cave. Null when nothing is left to cut.
        /// </summary>
        internal static RoofMap Refine(RoofMap plan, int w, int h, float pixel, BigArray<Color32>[] over, IReadOnlyList<Vector2> ends = null, float leastArea = LeastOpening)
        {
            int n = w * h;
            var cut = new BigArray<byte>(n);
            var used = new bool[plan.Heights.Length];
            for (int k = 0; k < over.Length; k++)
                if (over[k] != null)
                {
                    used[k] = true;
                    KeepBroad(over[k], n, w);
                }
            var inside = new bool[w];
            var crossings = new List<float>();
            var weight = new float[plan.Heights.Length + 1];
            int inPlay = 0, open = 0;
            for (int y = 0; y < h; y++)
            {
                float z = plan.Origin.y + (y + 0.5f) * pixel;
                plan.InPlay(z, plan.Origin.x, pixel, inside, crossings);
                float fy = (z - plan.Origin.y) / plan.Cell - 0.5f;
                int cy = Mathf.FloorToInt(fy);
                float ty = fy - cy;
                for (int x = 0; x < w; x++)
                {
                    if (!inside[x])
                        continue;
                    inPlay++;
                    float fx = (x + 0.5f) * pixel / plan.Cell - 0.5f;
                    int cx = Mathf.FloorToInt(fx);
                    float tx = fx - cx;
                    byte a = plan.At(cx, cy), b = plan.At(cx + 1, cy), c = plan.At(cx, cy + 1), d = plan.At(cx + 1, cy + 1);
                    byte best = a;
                    if (a != b || a != c || a != d)
                    {
                        // Between cells the nearer wins, so an edge runs smoothly and not in steps of a cell.
                        Array.Clear(weight, 0, weight.Length);
                        weight[a] += (1f - tx) * (1f - ty);
                        weight[b] += tx * (1f - ty);
                        weight[c] += (1f - tx) * ty;
                        weight[d] += tx * ty;
                        for (byte k = 0; k < weight.Length; k++)
                            if (weight[k] > weight[best]) best = k;
                    }
                    if (best == 0 || (used[best - 1] && over[best - 1][y * w + x].a == 0))
                        continue;
                    cut[y * w + x] = best;
                    open++;
                }
            }
            if (leastArea > 0f)
            {
                bool cave = open * 2 >= inPlay;
                if (cave)
                    leastArea = Mathf.Min(leastArea, MinArea); // a cave: what is left of its ceiling would dot the view
                using BigArray<bool> roof = new BigArray<bool>(n), tree = new BigArray<bool>(n), spared = new BigArray<bool>(n);
                for (int i = 0; i < n; i++)
                {
                    roof[i] = cut[i] != 0 && cut[i] <= plan.FirstTree;
                    tree[i] = cut[i] > plan.FirstTree;
                }
                if (ends != null)
                    foreach (Vector2 end in ends)
                    {
                        int cx = Mathf.FloorToInt((end.x - plan.Origin.x) / pixel), cy = Mathf.FloorToInt((end.y - plan.Origin.y) / pixel), reach = Mathf.CeilToInt(AroundEnds / pixel);
                        for (int y = Mathf.Max(0, cy - reach); y <= Mathf.Min(h - 1, cy + reach); y++)
                            for (int x = Mathf.Max(0, cx - reach); x <= Mathf.Min(w - 1, cx + reach); x++)
                                spared[y * w + x] = true;
                    }
                DropSmall(roof, w, h, Mathf.CeilToInt(leastArea / (pixel * pixel)), spared);
                if (plan.Wet != null && !cave)
                {
                    using var dry = new BigArray<bool>(n);
                    for (int i = 0; i < n; i++)
                        if (roof[i])
                            dry[i] = !plan.Wet[Mathf.Min((int)((i / w + 0.5f) * pixel / plan.Cell), plan.Rows - 1) * plan.Columns + Mathf.Min((int)((i % w + 0.5f) * pixel / plan.Cell), plan.Columns - 1)];
                    DropSmall(roof, w, h, Mathf.CeilToInt(MinArea / (pixel * pixel)), spared, dry);
                }
                DropSmall(tree, w, h, Mathf.CeilToInt(Mathf.Min(leastArea, MinArea) / (pixel * pixel)));
                for (int i = 0; i < n; i++)
                    if (!roof[i] && !tree[i])
                        cut[i] = 0;
            }
            open = 0;
            for (int i = 0; i < n; i++)
                if (cut[i] != 0) open++;
            return open == 0 ? null : new RoofMap(plan.Origin, pixel, w, h, cut, plan.Heights, plan.Boundary, open * 2 < inPlay ? PartlyOpenDim : 1f, plan.FirstTree);
        }

        /// <summary>Leaves wider than this (metres) belong to a giant tree: the common ones are 15 to 25, a few up to 40.</summary>
        internal const float GiantWidth = 50f;
        /// <summary>Giant trees are opened on holes where they cover at least this much of what is in play.</summary>
        internal const float LeastUnderTrees = 0.1f;
        /// <summary>A cut under leaves must be this far above the ground; the heights kept to, and how far apart they are.</summary>
        private const float UnderLeaves = 6f, TreeStep = 15f;
        private const int MostTreeCuts = 4;

        /// <summary>A giant tree: where it stands, how far its leaves reach and the height they start at.</summary>
        internal readonly struct Tree
        {
            internal readonly Vector2 At;
            internal readonly float Reach, Under;

            internal Tree(Vector2 at, float reach, float under)
            {
                At = at;
                Reach = reach;
                Under = under;
            }

            /// <summary>From the bounds of its leaves' collider, which the leaves reach out of: sideways by up to two fifths, down by less than a tenth.</summary>
            internal static Tree Of(Bounds leaves) =>
                new Tree(new Vector2(leaves.center.x, leaves.center.z), Mathf.Max(leaves.extents.x, leaves.extents.z) * 1.4f, leaves.min.y - leaves.size.y * 0.08f);
        }

        internal static bool Giant(Vector3 size) => Mathf.Max(size.x, size.z) >= GiantWidth;

        /// <summary>The heights, ascending, to cut under these trees at: each tree's leaves start above one of them, and not far above.</summary>
        internal static float[] TreeCuts(IReadOnlyList<Tree> trees)
        {
            var starts = new List<float>();
            foreach (Tree tree in trees)
                starts.Add(tree.Under);
            starts.Sort();
            var heights = new List<float>();
            for (float step = TreeStep; ; step *= 1.5f)
            {
                heights.Clear();
                foreach (float start in starts)
                    if (heights.Count == 0 || start > heights[heights.Count - 1] + step)
                        heights.Add(start);
                if (heights.Count <= MostTreeCuts)
                    return heights.ToArray();
            }
        }

        /// <summary>
        /// The plan (or null) with cuts under giant trees added, at <paramref name="heights"/>: wherever their leaves may
        /// reach, no roof is cut already and there is room between them and the ground.
        /// </summary>
        internal static RoofMap WithTrees(RoofMap plan, GroundGrid ground, Vector2[][] boundary, IReadOnlyList<Tree> trees, float[] heights)
        {
            int cuts = plan?.Heights.Length ?? 0, columns = ground.Columns, rows = ground.Rows;
            var all = new float[cuts + heights.Length];
            plan?.Heights.CopyTo(all, 0);
            heights.CopyTo(all, cuts);
            // How low the leaves over each cell start.
            using var under = BigArray<float>.Unset(columns * rows);
            for (int i = 0; i < under.Length; i++)
                under[i] = float.PositiveInfinity;
            foreach (Tree tree in trees)
            {
                int y0 = Mathf.Max(0, Mathf.FloorToInt((tree.At.y - tree.Reach - ground.Origin.y) / ground.Cell)), y1 = Mathf.Min(rows - 1, Mathf.FloorToInt((tree.At.y + tree.Reach - ground.Origin.y) / ground.Cell));
                for (int y = y0; y <= y1; y++)
                {
                    float dz = ground.Origin.y + (y + 0.5f) * ground.Cell - tree.At.y, half = tree.Reach * tree.Reach - dz * dz;
                    if (half <= 0f)
                        continue;
                    half = Mathf.Sqrt(half);
                    int x0 = Mathf.Max(0, Mathf.CeilToInt((tree.At.x - half - ground.Origin.x) / ground.Cell - 0.5f)), x1 = Mathf.Min(columns - 1, Mathf.FloorToInt((tree.At.x + half - ground.Origin.x) / ground.Cell - 0.5f));
                    for (int x = x0; x <= x1; x++)
                        under[y * columns + x] = Mathf.Min(under[y * columns + x], tree.Under);
                }
            }
            BigArray<byte> cut = plan != null ? plan.Cut.Copy() : new BigArray<byte>(columns * rows);
            for (int i = 0; i < cut.Length; i++)
            {
                if (cut[i] != 0 || float.IsPositiveInfinity(under[i]))
                    continue;
                for (int k = heights.Length - 1; k >= 0; k--)
                    if (heights[k] <= under[i])
                    {
                        if (heights[k] >= ground.Height[i] + UnderLeaves)
                            cut[i] = (byte)(cuts + k + 1);
                        break;
                    }
            }
            return new RoofMap(ground.Origin, ground.Cell, columns, rows, cut, all, boundary, 1f, cuts) { Wet = plan?.Wet };
        }

        /// <summary>
        /// The refined map without its cuts under trees if they hide little of the hole (then whole trees look better);
        /// null if nothing is left. <paramref name="covered"/>: how much of what is in play they hide (0..1).
        /// </summary>
        internal static RoofMap KeepTrees(RoofMap refined, out float covered)
        {
            covered = 0f;
            if (refined == null || refined.TreeCells == 0)
                return refined;
            int inPlay = 0;
            var inside = new bool[refined.Columns];
            var crossings = new List<float>();
            for (int y = 0; y < refined.Rows; y++)
            {
                refined.InPlay(refined.Origin.y + (y + 0.5f) * refined.Cell, refined.Origin.x, refined.Cell, inside, crossings);
                foreach (bool play in inside)
                    if (play) inPlay++;
            }
            covered = refined.TreeCells / (float)Mathf.Max(1, inPlay);
            if (covered >= LeastUnderTrees)
                return refined;
            if (refined.CutCells == 0)
                return null;
            BigArray<byte> cut = refined.Cut.Copy();
            for (int i = 0; i < cut.Length; i++)
                if (cut[i] > refined.FirstTree)
                    cut[i] = 0;
            return new RoofMap(refined.Origin, refined.Cell, refined.Columns, refined.Rows, cut, refined.Heights, refined.Boundary, refined.Dim, refined.FirstTree);
        }

        /// <summary>
        /// Makes each pixel's alpha say whether something broad is over it: not <see cref="SceneImage.Nothing"/>, and not only
        /// a cable or a pole. A pixel wider than what was seen, so that no rim is left.
        /// </summary>
        private static void KeepBroad(BigArray<Color32> over, int n, int w)
        {
            for (int i = 0; i < n; i++)
            {
                Color32 c = over[i];
                over[i].a = (byte)(SceneImage.IsNothing(c) ? 0 : 255);
            }
            // The least of the 3 x 3 around each, then the most of the 5 x 5: kept in the other channels on the way.
            Pass(1, false);
            Pass(2, true);

            void Pass(int reach, bool most)
            {
                int rows = n / w;
                for (int y = 0; y < rows; y++)
                for (int x = 0, i = y * w; x < w; x++, i++)
                {
                    byte v = over[i].a;
                    for (int k = Mathf.Max(0, x - reach); k <= Mathf.Min(w - 1, x + reach); k++)
                        v = most ? Math.Max(v, over[i - x + k].a) : Math.Min(v, over[i - x + k].a);
                    over[i].r = v;
                }
                for (int y = 0; y < rows; y++)
                {
                    int first = Mathf.Max(0, y - reach), last = Mathf.Min(rows - 1, y + reach);
                    for (int x = 0; x < w; x++)
                    {
                        byte v = over[y * w + x].r;
                        for (int k = first; k <= last; k++)
                            v = most ? Math.Max(v, over[k * w + x].r) : Math.Min(v, over[k * w + x].r);
                        over[y * w + x].g = v;
                    }
                }
                for (int i = 0; i < n; i++)
                    over[i].a = over[i].g;
            }
        }

        /// <summary>
        /// The cells in play: inside the boundary or right beside it (the exact line is kept to when blending). Walls,
        /// towers and cliffs past it are only scenery, and cut open they would show torn, hollow shells. All of them when
        /// there is no boundary.
        /// </summary>
        private static BigArray<bool> InPlay(RoofColumns c, Vector2[][] boundary)
        {
            var play = new BigArray<bool>(c.Columns * c.Rows);
            bool any = boundary != null && boundary.Length > 0;
            if (!any)
            {
                play.Fill(true);
                return play;
            }
            var row = new bool[c.Columns];
            var crossings = new List<float>();
            for (int y = 0; y < c.Rows; y++)
            {
                RoofMap.Inside(boundary, c.Origin.y + (y + 0.5f) * c.Cell, c.Origin.x, c.Cell, row, crossings);
                for (int x = 0; x < c.Columns; x++)
                    if (row[x])
                        for (int yy = Mathf.Max(0, y - 1); yy <= Mathf.Min(c.Rows - 1, y + 1); yy++)
                        for (int xx = Mathf.Max(0, x - 1); xx <= Mathf.Min(c.Columns - 1, x + 1); xx++)
                            play[yy * c.Columns + xx] = true;
            }
            return play;
        }

        /// <summary>The layer of each cell the map should show, or 255 where nothing was found.</summary>
        /// <param name="walked">Whether the cell's layer was walked to, not only picked.</param>
        internal static BigArray<byte> Choose(RoofColumns c, IReadOnlyList<Vector3> seeds, out BigArray<bool> walked)
        {
            int n = c.Columns * c.Rows;
            var shown = BigArray<byte>.Unset(n);
            shown.Fill(None);
            using var queue = new BigList<int>();
            using var reached = new BigArray<bool>(n * L);

            // Walked to from the tee and the cup.
            if (seeds != null)
                foreach (Vector3 s in seeds)
                {
                    int x = Mathf.FloorToInt((s.x - c.Origin.x) / c.Cell), y = Mathf.FloorToInt((s.z - c.Origin.y) / c.Cell);
                    if (x < 0 || y < 0 || x >= c.Columns || y >= c.Rows)
                        continue;
                    int node = Nearest(c, y * c.Columns + x, s.y);
                    if (node >= 0 && Mathf.Abs(c.Surface[node] - s.y) <= SeedReach && !reached[node])
                    {
                        reached[node] = true;
                        queue.Add(node);
                    }
                }
            Walk(c, queue, reached, shown);
            TakeHighest(reached, shown);

            // Then from open terrain, for what is left.
            for (int i = 0; i < n; i++)
                if (shown[i] == None && c.OpenTerrain[i] && Valid(c, i * L))
                {
                    reached[i * L] = true;
                    queue.Add(i * L);
                }
            Walk(c, queue, reached, shown);
            TakeHighest(reached, shown);

            walked = new BigArray<bool>(n);
            for (int i = 0; i < n; i++)
                walked[i] = shown[i] != None;

            // Covered cells beside known ground take the surface level with it.
            using var spread = new BigList<int>();
            for (int i = 0; i < n; i++)
                if (shown[i] != None)
                    spread.Add(i);
            while (spread.Count > 0)
            {
                int i = spread.Take(), x = i % c.Columns, y = i / c.Columns;
                float height = c.Surface[i * L + shown[i]];
                for (int d = 0; d < 4; d++)
                {
                    int j = Neighbour(c, x, y, d);
                    if (j < 0 || shown[j] != None || !HasLower(c, j))
                        continue;
                    int m = Nearest(c, j, height, 3f); // as MayLead has it
                    if (c.Walled(i * L + shown[i], m))
                        continue; // behind a wall from here
                    shown[j] = (byte)(m - j * L);
                    spread.Add(j);
                }
            }

            KeepShells(c, shown);

            // Closed off all round: the lowest open surface. Everything else shows its top.
            for (int i = 0; i < n; i++)
            {
                if (shown[i] != None)
                    continue;
                for (int k = 0; k < L; k++)
                    if (Valid(c, i * L + k))
                        shown[i] = (byte)k;
            }
            return shown;
        }

        /// <summary>
        /// Places with room in them that nothing leads into: the small ones are shells, and show the outside that stands in
        /// the same open air as what is around them.
        /// </summary>
        private static void KeepShells(RoofColumns c, BigArray<byte> shown)
        {
            int most = Mathf.CeilToInt(HallArea / (c.Cell * c.Cell));
            using var seen = new BigArray<bool>(shown.Length);
            using var patch = new BigList<int>();
            for (int start = 0; start < shown.Length; start++)
            {
                if (seen[start] || shown[start] != None || !HasLower(c, start))
                    continue;
                patch.Clear();
                patch.Add(start);
                seen[start] = true;
                float air = float.NegativeInfinity; // how high the open air around it goes
                for (int p = 0; p < patch.Count; p++)
                    for (int d = 0; d < 4; d++)
                    {
                        int j = Neighbour(c, patch[p] % c.Columns, patch[p] / c.Columns, d);
                        if (j < 0)
                            continue;
                        if (shown[j] != None)
                            air = Mathf.Max(air, Top(c.Under[j * L + shown[j]]));
                        else if (!seen[j] && HasLower(c, j))
                        {
                            seen[j] = true;
                            patch.Add(j);
                        }
                    }
                if (patch.Count > most || float.IsNegativeInfinity(air))
                    continue;
                for (int p = 0; p < patch.Count; p++)
                {
                    int i = patch[p], best = -1;
                    for (int k = 0; k < L; k++) // highest first, so the outside wins over what is inside it
                        if (Valid(c, i * L + k) && (best < 0 || Mathf.Abs(Top(c.Under[i * L + k]) - air) < Mathf.Abs(Top(c.Under[i * L + best]) - air)))
                            best = k;
                    shown[i] = (byte)best;
                }
            }
        }

        /// <summary>How high the open air over a surface goes: as good as without end under the sky.</summary>
        internal static float Top(float under) => float.IsNaN(under) ? 1e5f : under;

        private static void TakeHighest(BigArray<bool> reached, BigArray<byte> shown)
        {
            for (int i = 0; i < shown.Length; i++)
                for (int k = 0; k < L && shown[i] == None; k++)
                    if (reached[i * L + k])
                        shown[i] = (byte)k;
        }

        private static void Walk(RoofColumns c, BigList<int> queue, BigArray<bool> reached, BigArray<byte> shown)
        {
            float step = MaxStep * c.Cell;
            while (queue.Count > 0)
            {
                int node = queue.Take(), i = node / L, x = i % c.Columns, y = i / c.Columns;
                float height = c.Surface[node];
                for (int d = 0; d < 4; d++)
                {
                    int j = Neighbour(c, x, y, d);
                    if (j < 0 || shown[j] != None)
                        continue;
                    for (int k = 0; k < L; k++)
                    {
                        int m = j * L + k;
                        if (reached[m] || !Valid(c, m) || Mathf.Abs(c.Surface[m] - height) > step || c.Walled(node, m))
                            continue;
                        reached[m] = true;
                        queue.Add(m);
                    }
                }
            }
        }

        private static int Neighbour(RoofColumns c, int x, int y, int d)
        {
            x += d == 0 ? 1 : d == 1 ? -1 : 0;
            y += d == 2 ? 1 : d == 3 ? -1 : 0;
            return x < 0 || y < 0 || x >= c.Columns || y >= c.Rows ? -1 : y * c.Columns + x;
        }

        /// <summary>A surface that could be stood on: the highest, or one with open air over it.</summary>
        internal static bool Valid(RoofColumns c, int node) =>
            !float.IsNaN(c.Surface[node]) && (node % L == 0 || c.Under[node] - c.Surface[node] >= MinClearance);

        /// <summary>Whether anything asks for the way between two neighbouring surfaces: one that can be walked, or to the nearest surface beside it.</summary>
        internal static bool MayLead(RoofColumns c, int a, int b) =>
            Mathf.Abs(c.Surface[a] - c.Surface[b]) <= MaxStep * c.Cell ||
            (HasLower(c, b / L) && Nearest(c, b / L, c.Surface[a], 3f) == b) || (HasLower(c, a / L) && Nearest(c, a / L, c.Surface[b], 3f) == a);

        private static bool HasLower(RoofColumns c, int cell)
        {
            for (int k = 1; k < L; k++)
                if (Valid(c, cell * L + k))
                    return true;
            return false;
        }

        /// <summary>
        /// The cell's surface nearest a height. A distance upward counts <paramref name="up"/> times: beside a deep pit
        /// a bridge is a little higher than the bank at most, while a ceiling is far above it.
        /// </summary>
        private static int Nearest(RoofColumns c, int cell, float height, float up = 1f)
        {
            int best = -1;
            float least = 0f;
            for (int k = 0; k < L; k++)
            {
                int m = cell * L + k;
                if (!Valid(c, m))
                    continue;
                float d = c.Surface[m] - height;
                d = d > 0f ? d * up : -d;
                if (best >= 0 && d >= least)
                    continue;
                best = m;
                least = d;
            }
            return best;
        }

        /// <summary>
        /// Clears connected patches of fewer than <paramref name="min"/> cells (of those in <paramref name="counted"/>, if given),
        /// but for those with a cell in <paramref name="spared"/>.
        /// </summary>
        internal static void DropSmall(BigArray<bool> cells, int columns, int rows, int min, BigArray<bool> spared = null, BigArray<bool> counted = null)
        {
            using var seen = new BigArray<bool>(cells.Length);
            using var patch = new BigList<int>();
            for (int start = 0; start < cells.Length; start++)
            {
                if (!cells[start] || seen[start])
                    continue;
                patch.Clear();
                patch.Add(start);
                seen[start] = true;
                bool keep = false;
                int size = 0;
                for (int p = 0; p < patch.Count; p++)
                {
                    int i = patch[p], x = i % columns;
                    if (counted == null || counted[i]) size++;
                    keep |= spared != null && spared[i];
                    if (x + 1 < columns) Add(i + 1);
                    if (x > 0) Add(i - 1);
                    if (i + columns < cells.Length) Add(i + columns);
                    if (i >= columns) Add(i - columns);
                }
                if (size < min && !keep)
                    for (int p = 0; p < patch.Count; p++)
                        cells[patch[p]] = false;
            }

            void Add(int j)
            {
                if (!cells[j] || seen[j]) return;
                seen[j] = true;
                patch.Add(j);
            }
        }

        /// <summary>
        /// The heights, ascending, that open up the most covered cells: each time the one inside the most ranges still
        /// left (the highest of equals), until <see cref="MaxCuts"/> or until one more would add too little to be worth
        /// its renders (<paramref name="least"/> cells, or half a percent of what is covered).
        /// </summary>
        private static float[] CutHeights(BigArray<bool> covered, BigArray<float> lo, BigArray<float> hi, int least)
        {
            const float step = HeightStep;
            using var left = new BigList<int>();
            float min = float.MaxValue, max = float.MinValue;
            for (int i = 0; i < covered.Length; i++)
                if (covered[i])
                {
                    left.Add(i);
                    min = Mathf.Min(min, lo[i]);
                    max = Mathf.Max(max, hi[i]);
                }
            var heights = new List<float>();
            least = Mathf.Max(least, left.Count / 200);
            if (left.Count == 0)
                return new float[0];
            // Heights are tried in steps counted down from the highest roof.
            var change = new int[Mathf.CeilToInt((max - min) / step) + 2];
            while (left.Count > 0 && heights.Count < MaxCuts)
            {
                Array.Clear(change, 0, change.Length);
                for (int at = 0; at < left.Count; at++)
                {
                    int i = left[at], from = Mathf.CeilToInt((max - hi[i]) / step - 0.001f), to = Mathf.FloorToInt((max - lo[i]) / step + 0.001f);
                    if (from > to)
                        continue;
                    change[from]++;
                    change[to + 1]--;
                }
                int best = 0, bestAt = 0;
                for (int k = 0, inside = 0; k < change.Length; k++)
                {
                    inside += change[k];
                    if (inside > best)
                    {
                        best = inside;
                        bestAt = k;
                    }
                }
                if (best < least)
                    break;
                float height = max - bestAt * step;
                heights.Add(height);
                int kept = 0;
                for (int at = 0; at < left.Count; at++)
                {
                    int i = left[at];
                    if (height < lo[i] - 0.01f || height > hi[i] + 0.01f)
                        left[kept++] = i;
                }
                left.CutTo(kept);
            }
            heights.Sort();
            return heights.ToArray();
        }

        /// <summary>
        /// Opens the cells wholly surrounded by cut ones too, where their ground is below the cut: gaps in what the rays
        /// could find of a ceiling, pillars that hold it up, or roofs none of the few cut heights fit.
        /// </summary>
        private static void FillEnclosed(RoofColumns c, BigArray<float> floor, BigArray<byte> cut, float[] heights)
        {
            using var outside = new BigArray<bool>(cut.Length);
            using var queue = new BigList<int>();
            for (int i = 0; i < cut.Length; i++)
            {
                int x = i % c.Columns, y = i / c.Columns;
                if (cut[i] == 0 && (x == 0 || y == 0 || x == c.Columns - 1 || y == c.Rows - 1))
                {
                    outside[i] = true;
                    queue.Add(i);
                }
            }
            while (queue.Count > 0)
            {
                int i = queue.Take();
                for (int d = 0; d < 4; d++)
                {
                    int j = Neighbour(c, i % c.Columns, i / c.Columns, d);
                    if (j < 0 || outside[j] || cut[j] != 0)
                        continue;
                    outside[j] = true;
                    queue.Add(j);
                }
            }
            for (int i = 0; i < cut.Length; i++)
                if (cut[i] != 0)
                    queue.Add(i);
            while (queue.Count > 0)
            {
                int i = queue.Take();
                for (int d = 0; d < 4; d++)
                {
                    int j = Neighbour(c, i % c.Columns, i / c.Columns, d);
                    if (j < 0 || outside[j] || cut[j] != 0 || !Clears(floor[j], heights[cut[i] - 1]))
                        continue;
                    cut[j] = cut[i];
                    queue.Add(j);
                }
            }
        }

        private static bool Clears(float floor, float height) => floor + 0.5f <= height;

        /// <summary>
        /// Gives small patches the cut of what surrounds them: where a ray slipped past the ceiling to something above it,
        /// the cell would be cut too high and show a scrap of ceiling.
        /// </summary>
        private static void TidyPatches(RoofColumns c, BigArray<float> floor, BigArray<byte> cut, float[] heights)
        {
            int total = 0;
            for (int i = 0; i < cut.Length; i++)
                if (cut[i] != 0) total++;
            int most = total / 20;
            using var seen = new BigArray<bool>(cut.Length);
            using var patch = new BigList<int>();
            var around = new int[heights.Length + 1];
            for (int start = 0; start < cut.Length; start++)
            {
                if (cut[start] == 0 || seen[start])
                    continue;
                byte own = cut[start];
                patch.Clear();
                patch.Add(start);
                seen[start] = true;
                Array.Clear(around, 0, around.Length);
                for (int p = 0; p < patch.Count; p++)
                    for (int d = 0; d < 4; d++)
                    {
                        int j = Neighbour(c, patch[p] % c.Columns, patch[p] / c.Columns, d);
                        if (j < 0)
                            continue;
                        if (cut[j] != own)
                            around[cut[j]]++;
                        else if (!seen[j])
                        {
                            seen[j] = true;
                            patch.Add(j);
                        }
                    }
                int best = 0;
                for (int k = 1; k < around.Length; k++)
                    if (around[k] > around[best])
                        best = k;
                if (patch.Count > most || best == 0 || heights[best - 1] > heights[own - 1])
                    continue;
                for (int p = 0; p < patch.Count; p++)
                    if (Clears(floor[patch[p]], heights[best - 1]))
                        cut[patch[p]] = (byte)best;
            }
        }

        /// <summary>
        /// Where the ground is far below one of the cuts, the lowest such cut is used although no roof was found: only another part
        /// of the same high ceiling, one with nothing solid to find, could be up there. Trees and towers are not as tall.
        /// </summary>
        private static void ReachOut(RoofColumns c, BigArray<byte> shown, BigArray<float> seen, BigArray<byte> cut, float[] heights)
        {
            for (int i = 0; i < cut.Length; i++)
            {
                if (cut[i] != 0 || shown[i] == None)
                    continue;
                float clear = Mathf.Max(c.Surface[i * L + shown[i]], seen[i]) + TallestOutdoors;
                for (int k = heights.Length - 1; k >= 0 && heights[k] >= clear; k--) // the lowest: the highest may be level with it
                    cut[i] = (byte)(k + 1);
            }
        }

        /// <summary>
        /// Leaves out cells beside ground that rises through their cut: it would be sliced open there and show specks of
        /// what is behind it along the rim.
        /// </summary>
        private static void KeepOffRims(RoofColumns c, BigArray<float> floor, BigArray<byte> cut, float[] heights)
        {
            using BigArray<byte> was = cut.Copy();
            for (int y = 0; y < c.Rows; y++)
            for (int x = 0; x < c.Columns; x++)
            {
                int i = y * c.Columns + x;
                if (was[i] == 0)
                    continue;
                for (int yy = Mathf.Max(0, y - 1); yy <= Mathf.Min(c.Rows - 1, y + 1); yy++)
                for (int xx = Mathf.Max(0, x - 1); xx <= Mathf.Min(c.Columns - 1, x + 1); xx++)
                    if (floor[yy * c.Columns + xx] > heights[was[i] - 1])
                        cut[i] = 0;
            }
        }

        /// <summary>
        /// The cuts a little wider, since an edge is known only to a cell: a roof's one cell, onto cells whose own surface
        /// is below the cut, where the cut render shows the same thing; and what hangs under a cut ceiling two cells, so
        /// none of its rim is left.
        /// </summary>
        private static BigArray<byte> Widen(RoofColumns c, BigArray<byte> shown, BigArray<float> seen, BigArray<byte> cut, float[] heights)
        {
            BigArray<byte> wide = cut.Copy();
            for (int y = 0; y < c.Rows; y++)
            for (int x = 0; x < c.Columns; x++)
            {
                int i = y * c.Columns + x;
                if (shown[i] == None)
                    continue;
                float own = Mathf.Max(c.Surface[i * L + shown[i]], seen[i]);
                int reach = cut[i] == 0 ? 1 : 2;
                for (int yy = Mathf.Max(0, y - reach); yy <= Mathf.Min(c.Rows - 1, y + reach); yy++)
                for (int xx = Mathf.Max(0, x - reach); xx <= Mathf.Min(c.Columns - 1, x + reach); xx++)
                {
                    byte near = cut[yy * c.Columns + xx];
                    if (near == 0)
                        continue;
                    if (cut[i] == 0 ? near > wide[i] && heights[near - 1] >= own + 0.5f
                                    : near < wide[i] && heights[near - 1] >= own + OverGround)
                        wide[i] = near;
                }
            }
            return wide;
        }
    }
}
