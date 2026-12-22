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
        internal readonly byte[] Cut;
        /// <summary>The world heights the view is cut at.</summary>
        internal readonly float[] Heights;
        /// <summary>The play boundary: nothing outside it is cut open. Null when it isn't known.</summary>
        private readonly Vector2[][] _boundary;

        internal RoofMap(Vector2 origin, float cell, int columns, int rows, byte[] cut, float[] heights, Vector2[][] boundary = null)
        {
            _boundary = boundary != null && boundary.Length > 0 ? boundary : null;
            Origin = origin;
            Cell = cell;
            Columns = columns;
            Rows = rows;
            Cut = cut;
            Heights = heights;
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
            int x0 = Mathf.Max(0, Mathf.FloorToInt((world.xMin - Origin.x) / Cell)), x1 = Mathf.Min(Columns - 1, Mathf.FloorToInt((world.xMax - Origin.x) / Cell));
            int y0 = Mathf.Max(0, Mathf.FloorToInt((world.yMin - Origin.y) / Cell)), y1 = Mathf.Min(Rows - 1, Mathf.FloorToInt((world.yMax - Origin.y) / Cell));
            var seen = new bool[Heights.Length];
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                byte c = Cut[y * Columns + x];
                if (c != 0) seen[c - 1] = true;
            }
            for (int k = 0; k < seen.Length; k++)
                if (seen[k]) used.Add(k);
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
            int fromX = Mathf.Max(0, Mathf.FloorToInt((world.xMin - Origin.x) / Cell)), toX = Mathf.Min(Columns - 1, Mathf.FloorToInt((world.xMax - Origin.x) / Cell));
            int fromY = Mathf.Max(0, Mathf.FloorToInt((world.yMin - Origin.y) / Cell)), toY = Mathf.Min(Rows - 1, Mathf.FloorToInt((world.yMax - Origin.y) / Cell));
            for (int y = fromY; y <= toY; y++)
            for (int x = fromX; x <= toX; x++)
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
        /// <paramref name="world"/>, bottom row first. The render shows just the picture's <paramref name="area"/>.
        /// </summary>
        internal void Blend(int index, Rect world, int w, int h, RectInt area, Color32[] cut, Color32[] into)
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
                        into[row + x] = cut[from + x];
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
        internal readonly float[] Surface;
        /// <summary>The underside of whatever is over each surface; not a number for the highest one, or when it is inside something solid.</summary>
        internal readonly float[] Under;
        /// <summary>The height of the terrain, or of the highest piece of ground laid over it; negative infinity where there is none.</summary>
        internal readonly float[] Ground;
        /// <summary>The ground each cell shows, once <see cref="RoofPlan.Make"/> has chosen it; negative infinity where there is none.</summary>
        internal float[] Floor;
        /// <summary>Whether the cell's highest surface is the terrain itself.</summary>
        internal readonly bool[] OpenTerrain;

        internal RoofColumns(Vector2 origin, float cell, int columns, int rows)
        {
            Origin = origin;
            Cell = cell;
            Columns = columns;
            Rows = rows;
            Surface = new float[columns * rows * Layers];
            Under = new float[columns * rows * Layers];
            OpenTerrain = new bool[columns * rows];
            Ground = new float[columns * rows];
            for (int i = 0; i < Ground.Length; i++)
                Ground[i] = float.NegativeInfinity;
            for (int i = 0; i < Surface.Length; i++)
                Surface[i] = Under[i] = float.NaN;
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
    /// cells nothing walks to take the surface level with the ground beside them.
    /// </summary>
    internal static class RoofPlan
    {
        /// <summary>Open air (metres) needed between ground and what is over it to count as covered, not touching.</summary>
        internal const float MinClearance = 2.5f;
        /// <summary>Steepest step between neighbouring cells that can be walked, in height per cell width.</summary>
        internal const float MaxStep = 1.2f;
        /// <summary>Smaller covered patches (square metres) are left as they are: awnings, signs, rock lips.</summary>
        internal const float MinArea = 60f;
        /// <summary>Most cut heights, each one more render.</summary>
        internal const int MaxCuts = 5;
        /// <summary>How far (metres) above open ground a cut must be to be used there without a roof found.</summary>
        internal const float TallestOutdoors = 45f;
        /// <summary>How far below a roof's underside to cut: more under a high one, which is seldom level across a cell.</summary>
        private const float UnderRoof = 0.3f, MostUnderRoof = 4f;
        private const float OverGround = 2f, SeedReach = 4f;
        private const int L = RoofColumns.Layers;
        private const byte None = 255;

        /// <summary>The cuts for a hole, or null if nothing is covered. <paramref name="seeds"/>: known points on the ground (tee, cup).</summary>
        internal static RoofMap Make(RoofColumns c, IReadOnlyList<Vector3> seeds, float waterLevel, Vector2[][] boundary = null)
        {
            int n = c.Columns * c.Rows;
            bool[] play = InPlay(c, boundary);
            byte[] shown = Choose(c, seeds, out bool[] walked);

            // The ground of each cell: the surface shown, or under a solid thing nothing walks on, what it stands on.
            var floor = new float[n];
            for (int i = 0; i < n; i++)
                floor[i] = shown[i] != None && (shown[i] > 0 || walked[i]) ? c.Surface[i * L + shown[i]] : c.Ground[i];
            c.Floor = floor;

            // How low and high each covered cell can be cut.
            var lo = new float[n];
            var hi = new float[n];
            var covered = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int k = shown[i];
                if (k == None || k == 0 || !play[i])
                    continue;
                covered[i] = true;
                float ground = c.Surface[i * L + k], under = c.Under[i * L + k];
                hi[i] = under - Mathf.Clamp((under - ground) * 0.05f, UnderRoof, MostUnderRoof);
                lo[i] = Mathf.Min(hi[i], Mathf.Max(ground, Mathf.Min(waterLevel, under - MinClearance)) + OverGround);
            }
            int least = Mathf.CeilToInt(MinArea / (c.Cell * c.Cell));
            DropSmall(covered, c.Columns, c.Rows, least);
            float[] heights = CutHeights(covered, lo, hi, least);
            if (heights.Length == 0)
                return null;

            var cut = new byte[n];
            for (int i = 0; i < n; i++)
            {
                if (!covered[i])
                    continue;
                for (int k = 0; k < heights.Length; k++) // ascending: the highest that fits keeps the most of what stands below
                    if (heights[k] >= lo[i] - 0.01f && heights[k] <= hi[i] + 0.01f)
                        cut[i] = (byte)(k + 1);
            }
            FillEnclosed(c, floor, cut, heights);
            TidyPatches(c, floor, cut, heights);
            cut = Widen(c, shown, cut, heights);
            ReachOut(c, shown, cut, heights, waterLevel);
            KeepOffRims(c, floor, cut, heights);
            for (int i = 0; i < n; i++)
                if (!play[i])
                    cut[i] = 0;
            return new RoofMap(c.Origin, c.Cell, c.Columns, c.Rows, cut, heights, boundary);
        }

        /// <summary>
        /// The cells in play: inside the boundary or right beside it (the exact line is kept to when blending). Walls,
        /// towers and cliffs past it are only scenery, and cut open they would show torn, hollow shells. All of them when
        /// there is no boundary.
        /// </summary>
        private static bool[] InPlay(RoofColumns c, Vector2[][] boundary)
        {
            var play = new bool[c.Columns * c.Rows];
            bool any = boundary != null && boundary.Length > 0;
            if (!any)
            {
                for (int i = 0; i < play.Length; i++)
                    play[i] = true;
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
        internal static byte[] Choose(RoofColumns c, IReadOnlyList<Vector3> seeds, out bool[] walked)
        {
            int n = c.Columns * c.Rows;
            var shown = new byte[n];
            for (int i = 0; i < n; i++)
                shown[i] = None;
            var queue = new Queue<int>();
            var reached = new bool[n * L];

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
                        queue.Enqueue(node);
                    }
                }
            Walk(c, queue, reached, shown);
            TakeHighest(reached, shown);

            // Then from open terrain, for what is left.
            for (int i = 0; i < n; i++)
                if (shown[i] == None && c.OpenTerrain[i] && Valid(c, i * L))
                {
                    reached[i * L] = true;
                    queue.Enqueue(i * L);
                }
            Walk(c, queue, reached, shown);
            TakeHighest(reached, shown);

            walked = new bool[n];
            for (int i = 0; i < n; i++)
                walked[i] = shown[i] != None;

            // Covered cells beside known ground take the surface level with it.
            var spread = new Queue<int>();
            for (int i = 0; i < n; i++)
                if (shown[i] != None)
                    spread.Enqueue(i);
            while (spread.Count > 0)
            {
                int i = spread.Dequeue(), x = i % c.Columns, y = i / c.Columns;
                float height = c.Surface[i * L + shown[i]];
                for (int d = 0; d < 4; d++)
                {
                    int j = Neighbour(c, x, y, d);
                    if (j < 0 || shown[j] != None || !HasLower(c, j))
                        continue;
                    shown[j] = (byte)(Nearest(c, j, height, 3f) - j * L);
                    spread.Enqueue(j);
                }
            }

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

        private static void TakeHighest(bool[] reached, byte[] shown)
        {
            for (int i = 0; i < shown.Length; i++)
                for (int k = 0; k < L && shown[i] == None; k++)
                    if (reached[i * L + k])
                        shown[i] = (byte)k;
        }

        private static void Walk(RoofColumns c, Queue<int> queue, bool[] reached, byte[] shown)
        {
            float step = MaxStep * c.Cell;
            while (queue.Count > 0)
            {
                int node = queue.Dequeue(), i = node / L, x = i % c.Columns, y = i / c.Columns;
                float height = c.Surface[node];
                for (int d = 0; d < 4; d++)
                {
                    int j = Neighbour(c, x, y, d);
                    if (j < 0 || shown[j] != None)
                        continue;
                    for (int k = 0; k < L; k++)
                    {
                        int m = j * L + k;
                        if (reached[m] || !Valid(c, m) || Mathf.Abs(c.Surface[m] - height) > step)
                            continue;
                        reached[m] = true;
                        queue.Enqueue(m);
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
        private static bool Valid(RoofColumns c, int node) =>
            !float.IsNaN(c.Surface[node]) && (node % L == 0 || c.Under[node] - c.Surface[node] >= MinClearance);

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

        /// <summary>Clears connected patches of fewer than <paramref name="min"/> cells.</summary>
        internal static void DropSmall(bool[] cells, int columns, int rows, int min)
        {
            var seen = new bool[cells.Length];
            var patch = new List<int>();
            for (int start = 0; start < cells.Length; start++)
            {
                if (!cells[start] || seen[start])
                    continue;
                patch.Clear();
                patch.Add(start);
                seen[start] = true;
                for (int p = 0; p < patch.Count; p++)
                {
                    int i = patch[p], x = i % columns;
                    if (x + 1 < columns) Add(i + 1);
                    if (x > 0) Add(i - 1);
                    if (i + columns < cells.Length) Add(i + columns);
                    if (i >= columns) Add(i - columns);
                }
                if (patch.Count < min)
                    foreach (int i in patch)
                        cells[i] = false;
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
        private static float[] CutHeights(bool[] covered, float[] lo, float[] hi, int least)
        {
            const float step = 0.25f;
            var left = new List<int>();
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
                foreach (int i in left)
                {
                    int from = Mathf.CeilToInt((max - hi[i]) / step - 0.001f), to = Mathf.FloorToInt((max - lo[i]) / step + 0.001f);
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
                left.RemoveAll(i => height >= lo[i] - 0.01f && height <= hi[i] + 0.01f);
            }
            heights.Sort();
            return heights.ToArray();
        }

        /// <summary>
        /// Opens the cells wholly surrounded by cut ones too, where their ground is below the cut: gaps in what the rays
        /// could find of a ceiling, pillars that hold it up, or roofs none of the few cut heights fit.
        /// </summary>
        private static void FillEnclosed(RoofColumns c, float[] floor, byte[] cut, float[] heights)
        {
            var outside = new bool[cut.Length];
            var queue = new Queue<int>();
            for (int i = 0; i < cut.Length; i++)
            {
                int x = i % c.Columns, y = i / c.Columns;
                if (cut[i] == 0 && (x == 0 || y == 0 || x == c.Columns - 1 || y == c.Rows - 1))
                {
                    outside[i] = true;
                    queue.Enqueue(i);
                }
            }
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                for (int d = 0; d < 4; d++)
                {
                    int j = Neighbour(c, i % c.Columns, i / c.Columns, d);
                    if (j < 0 || outside[j] || cut[j] != 0)
                        continue;
                    outside[j] = true;
                    queue.Enqueue(j);
                }
            }
            for (int i = 0; i < cut.Length; i++)
                if (cut[i] != 0)
                    queue.Enqueue(i);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                for (int d = 0; d < 4; d++)
                {
                    int j = Neighbour(c, i % c.Columns, i / c.Columns, d);
                    if (j < 0 || outside[j] || cut[j] != 0 || !Clears(floor[j], heights[cut[i] - 1]))
                        continue;
                    cut[j] = cut[i];
                    queue.Enqueue(j);
                }
            }
        }

        private static bool Clears(float floor, float height) => floor + 0.5f <= height;

        /// <summary>
        /// Gives small patches the cut of what surrounds them: where a ray slipped past the ceiling to something above it,
        /// the cell would be cut too high and show a scrap of ceiling.
        /// </summary>
        private static void TidyPatches(RoofColumns c, float[] floor, byte[] cut, float[] heights)
        {
            int total = 0;
            foreach (byte k in cut)
                if (k != 0) total++;
            int most = total / 20;
            var seen = new bool[cut.Length];
            var patch = new List<int>();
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
                foreach (int i in patch)
                    if (Clears(floor[i], heights[best - 1]))
                        cut[i] = (byte)best;
            }
        }

        /// <summary>
        /// Where the ground is far below one of the cuts, the lowest such cut is used although no roof was found: only another part
        /// of the same high ceiling, one with nothing solid to find, could be up there. Trees and towers are not as tall.
        /// </summary>
        private static void ReachOut(RoofColumns c, byte[] shown, byte[] cut, float[] heights, float waterLevel)
        {
            for (int i = 0; i < cut.Length; i++)
            {
                if (cut[i] != 0 || shown[i] == None)
                    continue;
                float clear = Mathf.Max(c.Surface[i * L + shown[i]], waterLevel) + TallestOutdoors;
                for (int k = heights.Length - 1; k >= 0 && heights[k] >= clear; k--) // the lowest: the highest may be level with it
                    cut[i] = (byte)(k + 1);
            }
        }

        /// <summary>
        /// Leaves out cells beside ground that rises through their cut: it would be sliced open there and show specks of
        /// what is behind it along the rim.
        /// </summary>
        private static void KeepOffRims(RoofColumns c, float[] floor, byte[] cut, float[] heights)
        {
            var was = (byte[])cut.Clone();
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
        private static byte[] Widen(RoofColumns c, byte[] shown, byte[] cut, float[] heights)
        {
            var wide = (byte[])cut.Clone();
            for (int y = 0; y < c.Rows; y++)
            for (int x = 0; x < c.Columns; x++)
            {
                int i = y * c.Columns + x;
                if (shown[i] == None)
                    continue;
                float own = c.Surface[i * L + shown[i]];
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
