using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Which roofs the overhead view is cut open for, and at what heights.</summary>
    internal static partial class Tests
    {
        private delegate void Stack(int x, int y, List<(float surface, float under)> into);

        /// <summary>A grid of 1 m cells; each cell's surfaces are listed highest first, with the underside over each lower one.</summary>
        private static RoofColumns RoofGrid(int size, Stack fill, bool terrainTop = false)
        {
            var c = new RoofColumns(Vector2.zero, 1f, size, size);
            var list = new List<(float, float)>();
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                list.Clear();
                fill(x, y, list);
                for (int k = 0; k < list.Count; k++)
                {
                    c.Surface[(y * size + x) * RoofColumns.Layers + k] = list[k].Item1;
                    c.Under[(y * size + x) * RoofColumns.Layers + k] = list[k].Item2;
                }
                if (list.Count > 0) c.Ground[y * size + x] = list[list.Count - 1].Item1; // the last listed is the terrain
                c.OpenTerrain[y * size + x] = terrainTop && list.Count == 1;
            }
            return c;
        }

        private static void RoofTests()
        {
            var tee = new List<Vector3> { new Vector3(5.5f, 0f, 5.5f) };

            // A ceiling over the whole hole.
            RoofMap hall = RoofPlan.Make(RoofGrid(40, (x, y, s) => { s.Add((30f, float.NaN)); s.Add((0f, 28f)); }), tee, -50f);
            Check(hall != null && hall.Heights.Length == 1 && hall.Heights[0] < 27.7f && hall.Heights[0] > 24f, "roofs: a ceiling is cut just under its underside");
            Check(hall != null && System.Array.TrueForAll(hall.Cut.ToArray(), k => k == 1), "roofs: over the whole hole");

            // Open terrain only.
            Check(RoofPlan.Make(RoofGrid(40, (x, y, s) => s.Add((x * 0.5f, float.NaN)), true), tee, -50f) == null, "roofs: open ground has no cuts");

            // A ceiling solid only from below, with a hole in what the rays found of it: all of it is opened.
            RoofMap cave = RoofPlan.Make(RoofGrid(60, (x, y, s) =>
            {
                bool gap = x >= 25 && x < 35 && y >= 25 && y < 35, rim = x == 0 || y == 0 || x == 59 || y == 59;
                if (gap || rim) s.Add((0f, float.NaN));
                else { s.Add((float.NaN, float.NaN)); s.Add((0f, 20f + x % 7)); }
            }), tee, -50f);
            Check(cave != null && cave.Heights.Length == 1 && System.Array.TrueForAll(cave.Cut.ToArray(), k => k == 1), "roofs: a ceiling known only from below, and gaps in it, are opened with one cut");

            // Scraps: pillars and a patch where the ray slipped past the ceiling to a higher one, inside a big ceiling.
            RoofColumns scraps = RoofGrid(60, (x, y, s) =>
            {
                bool pillar = x >= 40 && x < 43 && y >= 40 && y < 43, slipped = x >= 10 && x < 18 && y >= 40 && y < 48;
                if (pillar) { s.Add((25f, float.NaN)); s.Add((0f, float.NaN)); return; }
                s.Add((60f, float.NaN));
                s.Add((0f, slipped ? 58f : 20f));
            });
            for (int i = 0; i < 3600; i++) if (i % 60 >= 40 && i % 60 < 43 && i / 60 >= 40 && i / 60 < 43) scraps.Surface[i * RoofColumns.Layers + 1] = float.NaN;
            RoofMap clean = RoofPlan.Make(scraps, tee, -50f);
            Check(clean != null && clean.CutAt(41.5f, 41.5f) != 0, "roofs: a pillar inside an opened ceiling is opened with it");
            Check(clean != null && clean.Heights[clean.CutAt(13.5f, 43.5f) - 1] < 20f && clean.Heights[clean.CutAt(30.5f, 5.5f) - 1] < 20f, "roofs: a scrap cut too high takes the cut around it");

            // A high ceiling with a part nothing solid marks, beside a wall of ground that rises through the cut.
            RoofMap high = RoofPlan.Make(RoofGrid(60, (x, y, s) =>
            {
                if (x < 10) { s.Add((200f, float.NaN)); return; }
                if (x < 45) { s.Add((float.NaN, float.NaN)); s.Add((0f, 100f)); return; }
                s.Add((0f, float.NaN));
            }), new List<Vector3> { new Vector3(20.5f, 0f, 20.5f) }, -50f);
            Check(high != null && high.CutAt(55.5f, 30.5f) != 0, "roofs: a far higher cut also opens a part of the ceiling no ray can find");
            Check(high != null && high.CutAt(9.5f, 30.5f) == 0 && high.CutAt(10.5f, 30.5f) == 0 && high.CutAt(11.5f, 30.5f) != 0, "roofs: no cut right beside ground that rises through it");

            // A dome nothing leads into, out in the open and then under a high ceiling: it stays whole. The same without
            // walls is a canopy on posts, and a walled place as big as a hall is opened.
            foreach (bool ceiling in new[] { false, true })
            {
                RoofColumns Domed(bool walls, float radius, int size)
                {
                    RoofColumns d = RoofGrid(size, (x, y, s) =>
                    {
                        float dx = x + 0.5f - size / 2f, dy = y + 0.5f - size / 2f, up = radius * radius - dx * dx - dy * dy;
                        if (ceiling) s.Add((62f, float.NaN));
                        if (up > 0f) { s.Add((Mathf.Sqrt(up), ceiling ? 60f : float.NaN)); s.Add((0f, Mathf.Sqrt(up))); }
                        else s.Add((0f, ceiling ? 60f : float.NaN));
                    }, !ceiling);
                    if (walls)
                        foreach ((int from, int to, float at) in new List<(int, int, float)>(d.DoubtfulSteps()))
                            d.SetWall(from, to);
                    return d;
                }
                string where = ceiling ? "under a ceiling" : "in the open";
                RoofMap dome = RoofPlan.Make(Domed(true, 10f, 60), tee, -50f);
                Check(ceiling ? dome != null && dome.Heights[dome.CutAt(30.5f, 30.5f) - 1] > 12f && dome.CutAt(3f, 3f) != 0 : dome == null, $"roofs: a closed dome stays whole {where}");
                RoofMap canopy = RoofPlan.Make(Domed(false, 10f, 60), tee, -50f);
                Check(canopy != null && canopy.CutAt(30.5f, 30.5f) != 0 && canopy.Heights[canopy.CutAt(30.5f, 30.5f) - 1] < 10f, $"roofs: a canopy is opened {where}");
                RoofMap bigHall = RoofPlan.Make(Domed(true, 25f, 80), tee, -50f);
                Check(bigHall != null && bigHall.CutAt(40.5f, 40.5f) != 0 && bigHall.Heights[bigHall.CutAt(40.5f, 40.5f) - 1] < 25f, $"roofs: a closed hall is opened {where}");
            }
            // Lava under a ceiling: cut well above it or not at all, and never by a lower cut from beside it.
            {
                const float level = 55f;
                RoofMap Over(float ceiling) => RoofPlan.Make(RoofGrid(40, (x, y, s) => { s.Add((80f, float.NaN)); s.Add(x < 20 ? (30f, ceiling) : (57f, 62f)); }), new List<Vector3> { new Vector3(30.5f, 57f, 20.5f) }, level);
                RoofMap above = Over(61f);
                bool clear = above != null;
                if (clear) foreach (float cutAt in above.Heights) clear &= cutAt >= level + 3f;
                Check(clear && above.CutAt(10.5f, 20.5f) != 0 && above.CutAt(30.5f, 20.5f) != 0, $"roofs: cut well above the lava ({(above == null ? "none" : string.Join(", ", above.Heights))})");
                RoofMap low = Over(58f);
                Check(low != null && low.CutAt(10.5f, 20.5f) == 0 && low.CutAt(30.5f, 20.5f) != 0, "roofs: a ceiling right over the lava is left");
                // A narrow gap still gets a cut that fits in it.
                RoofMap tight = Over(59.5f);
                Check(tight != null && tight.CutAt(10.5f, 20.5f) != 0 && tight.Heights[tight.CutAt(10.5f, 20.5f) - 1] < 59.5f, "roofs: a narrow gap over the lava is cut in");
                // The same with a pool's own level, and the main one far below.
                var pool = new List<WaterPool> { new WaterPool(Matrix4x4.identity, new Vector2(0f, 0f), new Vector2(20f, 40f), level, default) };
                RoofMap pooled = RoofPlan.Make(RoofGrid(40, (x, y, s) => { s.Add((80f, float.NaN)); s.Add((30f, 62f)); }), new List<Vector3> { new Vector3(30.5f, 30f, 20.5f) }, -50f, null, pool);
                Check(pooled != null && pooled.Heights[pooled.CutAt(10.5f, 20.5f) - 1] >= level + 3f, "roofs: a pool's level counts inside it");

                var swings = new List<(float, float)> { (53f, 58f), (20f, 26f) };
                Check(LavaSurface.Highest(53.2f, swings) == 58f && LavaSurface.Highest(57.9f, swings) == 58f && LavaSurface.Highest(20f, swings) == 26f, "lava: as high as it gets, wherever it is now");
                Check(LavaSurface.Highest(40f, swings) == 40f && LavaSurface.Highest(50.5f, swings) == 58f && LavaSurface.Highest(40f, null) == 40f, "lava: a level nothing moves stays");
            }
            RoofColumns roofed = RoofGrid(40, (x, y, s) => { s.Add((20f, float.NaN)); s.Add((2f, 18f)); });
            Check(new List<(int, int, float)>(roofed.DoubtfulSteps()).Count == 0, "roofs: no walls are looked for where no way could lead");
            RefineTests();

            // Solid buildings and rocks: no open air inside them.
            Check(RoofPlan.Make(RoofGrid(40, (x, y, s) =>
            {
                if (x > 20) { s.Add((15f, float.NaN)); s.Add((0f, float.NaN)); } else s.Add((0f, float.NaN));
            }, true), tee, -50f) == null, "roofs: a solid building stays");

            // A river (x 15..24, 10 m down) with a walkable bridge at y 10..19 and a high span at y 25..34.
            Stack river = (x, y, s) =>
            {
                bool gap = x >= 15 && x < 25;
                if (y >= 25 && y < 35) { s.Add((20f, float.NaN)); s.Add((gap ? -10f : 0f, 18f)); return; }
                if (!gap) { s.Add((0f, float.NaN)); return; }
                if (y >= 10 && y < 20) { s.Add((0.4f, float.NaN)); s.Add((-10f, -0.6f)); return; }
                s.Add((-10f, float.NaN));
            };
            RoofMap r = RoofPlan.Make(RoofGrid(40, river, true), tee, -8f);
            Check(r != null && r.CutAt(20.5f, 15.5f) == 0, "roofs: a bridge you walk onto stays");
            Check(r != null && r.CutAt(20.5f, 30.5f) != 0 && r.CutAt(5.5f, 30.5f) != 0, "roofs: a span high over the ground is cut");
            Check(r != null && r.CutAt(20.5f, 24.5f) != 0 && r.CutAt(20.5f, 22.5f) == 0, "roofs: cut one cell past its edge, no further");
            Check(r != null && r.CutAt(-3f, 3f) == 0 && r.CutAt(300f, 3f) == 0, "roofs: nothing outside the grid");

            // A bridge that starts past a gap you can't walk over still counts as ground beside its bank.
            RoofMap gapBridge = RoofPlan.Make(RoofGrid(40, (x, y, s) =>
            {
                if (x < 15 || x >= 25) { s.Add((0f, float.NaN)); return; }
                s.Add((2f, float.NaN)); s.Add((-20f, 1f));
            }, true), tee, -30f);
            Check(gapBridge == null, "roofs: a bridge a step above its banks stays");

            // A walkway over ground that is also played on: both can be walked to, so nothing changes.
            RoofMap ramp = RoofPlan.Make(RoofGrid(40, (x, y, s) =>
            {
                if (y < 10 || y >= 20 || x < 4) { s.Add((0f, float.NaN)); return; }
                float deck = Mathf.Min(8f, x - 3f);
                s.Add((deck, float.NaN));
                s.Add((0f, deck - 0.5f));
            }, true), tee, -30f);
            Check(ramp == null, "roofs: a walkway you can climb onto stays");

            // Small overhangs stay.
            Check(RoofPlan.Make(RoofGrid(40, (x, y, s) =>
            {
                if (x >= 20 && x < 25 && y >= 20 && y < 25) { s.Add((9f, float.NaN)); s.Add((0f, 8f)); } else s.Add((0f, float.NaN));
            }, true), tee, -50f) == null, "roofs: a 25 square metre awning stays");

            // Ground climbing 40 m under a roof that climbs with it: several cuts, each between its ground and its roof.
            RoofColumns slope = RoofGrid(80, (x, y, s) => { s.Add((x * 0.5f + 12f, float.NaN)); s.Add((x * 0.5f, x * 0.5f + 10f)); });
            RoofMap steps = RoofPlan.Make(slope, new List<Vector3> { new Vector3(0.5f, 0f, 0.5f) }, -50f);
            bool fits = steps != null && steps.Heights.Length > 1 && steps.Heights.Length <= RoofPlan.MaxCuts;
            for (int x = 0; fits && x < 80; x++)
            {
                byte k = steps.Cut[x];
                fits = k != 0 && steps.Heights[k - 1] > x * 0.5f + 1f && steps.Heights[k - 1] < x * 0.5f + 10f;
            }
            Check(fits, "roofs: a climbing tunnel is cut in steps that clear the ground and miss the roof");
            Check(fits && steps.UsedIn(new Rect(0f, 0f, 2f, 2f)).Count == 1 && steps.UsedIn(new Rect(0f, 0f, 80f, 80f)).Count == steps.Heights.Length,
                "roofs: a tile needs only the cuts inside it");

            // Lava under a ceiling is never cut away.
            RoofMap lava = RoofPlan.Make(RoofGrid(40, (x, y, s) => { s.Add((30f, float.NaN)); s.Add((x < 20 ? 0f : -30f, 28f)); }), tee, 6f);
            Check(lava != null && lava.CutAt(30f, 5f) != 0 && lava.Heights[lava.CutAt(30f, 5f) - 1] > 7f, "roofs: the cut stays above the lava");

            // Blending: only the cut cells' pixels come from the cut render.
            var map = new RoofMap(Vector2.zero, 1f, 2, 2, new byte[] { 0, 1, 2, 0 }, new[] { 5f, 9f });
            BigArray<Color32> into = new Color32[16];
            BigArray<Color32> cutPicture = new Color32[16];
            for (int i = 0; i < 16; i++) cutPicture[i] = new Color32(200, 0, 0, 255);
            map.Blend(0, new Rect(0f, 0f, 2f, 2f), 4, 4, new RectInt(0, 0, 4, 4), cutPicture, into);
            int red = 0;
            for (int i = 0; i < 16; i++) if (into[i].r == 200) red++;
            Check(red == 4 && into[2].r == 200 && into[7].r == 200 && into[0].r == 0 && into[8].r == 0, "roofs: blending takes only the cut's own cells");

            // A cut is rendered only where it is used, and lands in the same place.
            {
                var cells = new byte[20 * 10];
                for (int y = 3; y < 6; y++) for (int x = 11; x < 17; x++) cells[y * 20 + x] = 1;
                var part = new RoofMap(new Vector2(100f, 50f), 1f, 20, 10, cells, new[] { 5f });
                var world = new Rect(101f, 50f, 19f, 10f);
                const int pw = 76, ph = 40;
                RectInt area = part.PixelArea(0, world, pw, ph);
                Check(area.width < pw / 2 && area.height < ph / 2 && area.xMin <= 40 && area.xMax >= 64 && area.yMin <= 12 && area.yMax >= 24, $"roofs: a cut's area is just around its cells ({area})");
                BigArray<Color32> fullRender = Pattern(pw * ph, 3), wholeInto = Pattern(pw * ph, 4), partInto = wholeInto.Copy();
                BigArray<Color32> partRender = new Color32[area.width * area.height];
                for (int y = 0; y < area.height; y++)
                    fullRender.Span.Slice((y + area.yMin) * pw + area.xMin, area.width).CopyTo(partRender.Span.Slice(y * area.width, area.width));
                part.Blend(0, world, pw, ph, new RectInt(0, 0, pw, ph), fullRender, wholeInto);
                part.Blend(0, world, pw, ph, area, partRender, partInto);
                Check(SameImage(wholeInto, partInto) && wholeInto[20 * pw + 50].Equals(fullRender[20 * pw + 50]), "roofs: blending the part gives what blending all of it does");
                Check(part.PixelArea(0, new Rect(100f, 50f, 5f, 2f), 20, 8).width == 0, "roofs: nothing to render where the cut isn't");
            }

            // Roots hanging under a high ceiling: the ground shows below them, with no scrap of them or the ceiling left.
            {
                RoofColumns hall2 = RoofGrid(80, (x, y, s) =>
                {
                    bool root = y >= 38 && y < 42 && x >= 20 && x < 60;
                    s.Add((float.NaN, float.NaN));
                    if (root) { s.Add((60f, 97f)); s.Add((0f, 55f)); } else s.Add((0f, 97f));
                });
                RoofMap opened = RoofPlan.Make(hall2, tee, -50f);
                bool ceiling = opened != null, roots = opened != null;
                for (int y = 0; ceiling && y < 80; y++)
                for (int x = 0; x < 80; x++)
                {
                    byte k = opened.Cut[y * 80 + x];
                    ceiling &= k != 0 && opened.Heights[k - 1] < 97f;
                    if (y >= 37 && y < 43 && x >= 19 && x < 61) roots &= k != 0 && opened.Heights[k - 1] < 55f;
                }
                Check(ceiling, "roofs: a ceiling with things hanging from it is opened everywhere");
                Check(roots, "roofs: and so is what hangs, its rim too");
            }

            // A ring of ground laid high over the terrain, with roots hanging over it: never cut through.
            {
                RoofColumns ringed = RoofGrid(80, (x, y, s) =>
                {
                    bool ring = x >= 30 && x < 50, root = y >= 38 && y < 42;
                    float ground = ring ? 70f : 60f;
                    s.Add((float.NaN, float.NaN));
                    if (root) { s.Add((120f, 190f)); s.Add((ground, 110f)); } else s.Add((ground, 190f));
                    if (ring) s.Add((22f, 68f));
                });
                for (int i = 0; i < 6400; i++) ringed.Ground[i] = i % 80 >= 30 && i % 80 < 50 ? 70f : 60f;
                RoofMap over = RoofPlan.Make(ringed, new List<Vector3> { new Vector3(5.5f, 60f, 5.5f) }, 53f);
                bool clear = over != null;
                for (int i = 0; clear && i < 6400; i++)
                    clear = over.Cut[i] != 0 && over.Heights[over.Cut[i] - 1] > ringed.Ground[i];
                Check(clear, "roofs: ground laid over the terrain is never cut through");
            }
            {
                var c = new RoofColumns(Vector2.zero, 1f, 1, 1);
                c.Surface[1] = 90f; c.Under[1] = 100f; c.Surface[2] = 20f; c.Under[2] = 60f;
                c.Insert(0, 70f, 88f);
                Check(c.Surface[1] == 90f && c.Surface[2] == 70f && c.Under[2] == 88f && c.Surface[3] == 20f && c.Under[3] == 60f && float.IsNaN(c.Surface[4]), "roofs: found ground takes its place in order");
                Check(c.Has(0, 70.1f) && !c.Has(0, 40f), "roofs: and is known from then on");
            }

            // Only inside the play boundary: a tower's roof past it stays whole, and the cut ends exactly at the line.
            {
                Vector2[][] line = { new[] { new Vector2(2f, 2f), new Vector2(20.5f, 2f), new Vector2(20.5f, 38f), new Vector2(2f, 38f) } };
                RoofMap fenced = RoofPlan.Make(RoofGrid(40, (x, y, s) => { s.Add((30f, float.NaN)); s.Add((0f, 28f)); }), tee, -50f, line);
                Check(fenced != null && fenced.CutAt(10.5f, 20.5f) != 0 && fenced.CutAt(25.5f, 20.5f) == 0, "roofs: nothing past the play boundary is opened");
                BigArray<Color32> picture = new Color32[80 * 80];
                BigArray<Color32> opened = new Color32[80 * 80];
                for (int i = 0; i < opened.Length; i++) opened[i] = new Color32(200, 0, 0, 255);
                fenced.Blend(0, new Rect(0f, 0f, 40f, 40f), 80, 80, new RectInt(0, 0, 80, 80), opened, picture);
                Check(picture[40 * 80 + 40].r == 200 && picture[40 * 80 + 41].r == 0 && picture[40 * 80 + 4].r == 200 && picture[40 * 80 + 3].r == 0, "roofs: and the opening ends at the line, to the pixel");
            }

            // A view made in pieces is done only when all of them are in, in whatever order they come, and never once dropped.
            {
                var order = new List<string>();
                RenderPair Of(int pieces) => new RenderPair(new Rect(0f, 0f, 2f, 2f), 4, 4, 1, 0) { PartsLeft = pieces };
                RenderPair pieced = Of(3);
                BigArray<Color32> whole = new Color32[16], lavaAlone = new Color32[16];
                pieced.Add(RenderPiece.UnderRoof, new Color32[16], into => order.Add(ReferenceEquals(into, whole) ? "roof" : "wrong"));
                pieced.Add(RenderPiece.Lava, lavaAlone, null);
                Check(!pieced.Done && order.Count == 0, "pieces: one under a roof waits for the whole view");
                pieced.Add(RenderPiece.Whole, whole, null);
                Check(pieced.Done && order.Count == 1 && order[0] == "roof" && ReferenceEquals(pieced.Picture, whole) && ReferenceEquals(pieced.Lava, lavaAlone), "pieces: the last one puts them together");
                RenderPair gone = Of(1);
                gone.Fail("a reason");
                gone.Add(RenderPiece.Whole, whole, null);
                Check(!gone.Done && gone.Picture == null && gone.Why == "a reason", "pieces: a dropped view is never done, and says why it was dropped");
                var dry = new RenderPair(new Rect(0f, 0f, 2f, 2f), 4, 4, 1, 0, dry: true);
                Check(!dry.SameView(pieced), "pieces: a render without the lava is not the same as one with it");
                Check(SceneRender.ShadowReach(0.25f) == 2 && SceneRender.ShadowReach(1f) == 1 && SceneRender.ShadowReach(0.01f) == 8, "shadows: the thinnest kept is as wide at any detail");
            }
            ProbeTests();
            Check(LavaSurface.SpareLayer(k => k == 31 || k == 30 ? "used" : "") == 29 && LavaSurface.SpareLayer(k => "used") == -1, "lava: borrows only a layer with no name");
            Check(SceneRender.RoofLine("Arena", null, null, 0.25).StartsWith("No roofs") && SceneRender.RoofLine("Arena", null, map, 0.25).StartsWith("Nothing over") && SceneRender.RoofLine("Arena", map, map, 0.25).Contains("50% of the map (of 50% looked at), cut at 5, 9 m"), "roofs: the log line says how much is covered");
            Check(SceneRender.RoofLine("Arena", map, map, 0.25, 63.04f).Contains("cut at 5, 9 m; the water or lava gets up to 63 m (0.3 s)") || SceneRender.RoofLine("Arena", map, map, 0.25, 63.04f).Contains("up to 63 m (0.2 s)"), "roofs: and how high the lava gets, if it moves");
            Check(Near(RoofScan.CellFor(300f, 400f), 1f) && RoofScan.CellFor(2000f, 2000f) > 3f, "roofs: 1 m cells, bigger on huge holes");
        }

        /// <summary>A planned cut kept only where something is over it, to the pixel.</summary>
        private static void RefineTests()
        {
            // 10 x 10 cells of 1 m, the left six cut; pictures of 0.25 m.
            var cells = new byte[100];
            for (int i = 0; i < 100; i++) cells[i] = (byte)(i % 10 < 6 ? 1 : 0);
            var plan = new RoofMap(new Vector2(50f, 20f), 1f, 10, 10, cells, new[] { 8f });
            BigArray<Color32> Over(System.Func<int, int, bool> there)
            {
                BigArray<Color32> o = new Color32[1600];
                for (int i = 0; i < o.Length; i++) o[i] = there(i % 40, i / 40) ? new Color32(90, 80, 70, 255) : SceneImage.Nothing;
                return o;
            }
            Check(RoofPlan.Refine(plan, 40, 40, 0.25f, new[] { Over((x, y) => false) }, null, 0f) == null, "roofs: with nothing over it, nothing is cut");
            RoofMap r = RoofPlan.Refine(plan, 40, 40, 0.25f, new[] { Over((x, y) => x >= 8 && x < 16 || y == 30) }, null, 0f);
            Check(r != null && r.CutAt(53f, 25f) == 1 && r.CutAt(51f, 25f) == 0 && r.CutAt(55f, 25f) == 0, "roofs: only what is under something is cut");
            Check(r.CutAt(50.5f, 27.6f) == 0, "roofs: a cable isn't worth cutting");
            Check(r.Cut[20 * 40 + 7] == 1 && r.Cut[20 * 40 + 6] == 0, "roofs: a pixel past the roof's edge, no further");
            Check(r.Dim < 1f && Near(r.Cell, 0.25f), "roofs: what is opened on an open hole is shown as covered");
            RoofMap all = RoofPlan.Refine(plan, 40, 40, 0.25f, new[] { Over((x, y) => true) }, null, 0f);
            Check(all.CutAt(55.9f, 25f) == 1 && all.CutAt(56.1f, 25f) == 0 && Near(all.Dim, 1f), "roofs: never past what was planned, and a cave keeps its light");
            Check(RoofPlan.Refine(plan, 40, 40, 0.25f, new BigArray<Color32>[] { null }, null, 0f).CutCells == all.CutCells, "roofs: where that isn't known the plan stands");

            Check(RoofPlan.Refine(plan, 40, 40, 0.25f, new[] { Over((x, y) => x >= 8 && x < 16) }) == null, "roofs: an opening too small to be worth it is left shut");
            Check(RoofPlan.Refine(plan, 40, 40, 0.25f, new[] { Over((x, y) => x >= 8 && x < 16) }, new[] { new Vector2(53f, 25f) })?.CutAt(53f, 25f) == 1, "roofs: unless the tee or the cup is under it");
            var cave = new byte[1600];
            for (int i = 0; i < cave.Length; i++) cave[i] = 1;
            RoofMap pieces = RoofPlan.Refine(new RoofMap(Vector2.zero, 1f, 40, 40, cave, new[] { 8f }), 40, 40, 1f, new[] { Over((x, y) => x < 22 || (x > 28 && y > 6 && y < 20)) });
            Check(pieces != null && pieces.CutAt(10.5f, 10.5f) == 1 && pieces.CutAt(34.5f, 12.5f) == 1, "roofs: in a cave smaller pieces of ceiling go too");
            var town = new byte[3600];
            for (int i = 0; i < town.Length; i++) town[i] = 1;
            BigArray<Color32> overTown = new Color32[3600];
            for (int i = 0; i < overTown.Length; i++) overTown[i] = i % 60 < 20 || (i % 60 > 32 && i % 60 < 48 && i / 60 > 8 && i / 60 < 34) ? new Color32(90, 80, 70, 255) : SceneImage.Nothing;
            RoofMap tower = RoofPlan.Refine(new RoofMap(Vector2.zero, 1f, 60, 60, town, new[] { 8f }), 60, 60, 1f, new[] { overTown });
            Check(tower != null && tower.CutAt(10.5f, 10.5f) == 1 && tower.CutAt(36.5f, 12.5f) == 0, "roofs: on an open hole a tower keeps its cap");
            // A roof with nothing but water under it stays whole: opened it is only a hole in the view. Not when some ground is there, or in a cave.
            RoofMap OverWater(System.Func<int, int, bool> dry, int to)
            {
                var wet = new bool[3600];
                for (int i = 0; i < wet.Length; i++) wet[i] = !dry(i % 60, i / 60);
                BigArray<Color32> deck = new Color32[3600];
                for (int i = 0; i < deck.Length; i++) deck[i] = i % 60 < to ? new Color32(90, 80, 70, 255) : SceneImage.Nothing;
                return RoofPlan.Refine(new RoofMap(Vector2.zero, 1f, 60, 60, town, new[] { 8f }) { Wet = wet }, 60, 60, 1f, new[] { deck });
            }
            Check(OverWater((x, y) => x > 40, 20) == null, "roofs: a roof over nothing but water stays whole");
            Check(OverWater((x, y) => x < 5, 20)?.CutAt(10.5f, 10.5f) == 1, "roofs: but is opened with some ground under it");
            Check(OverWater((x, y) => false, 50)?.CutAt(10.5f, 10.5f) == 1, "roofs: and in a cave");
            Check(RoofPlan.Refine(plan, 40, 40, 0.25f, new[] { Over((x, y) => x >= 8 && x < 16) }, new[] { new Vector2(253f, 225f) }) == null, "roofs: an end off the map spares nothing");

            // Giant trees: sizes as in the game's own files (its common evergreens are 14 to 20 m wide where balls touch them).
            Check(!RoofPlan.Giant(new Vector3(20f, 28f, 20f)) && !RoofPlan.Giant(new Vector3(40f, 57f, 40f)) && RoofPlan.Giant(new Vector3(68f, 88f, 67f)) && RoofPlan.Giant(new Vector3(177f, 230f, 175f)), "trees: only the giant ones are giant");
            RoofPlan.Tree pine = RoofPlan.Tree.Of(new Bounds(new Vector3(100f, 15f + 13f * 15.71f, 200f), new Vector3(177f, 13f * 17.66f, 175f)));
            Check(pine.Reach > 13f * 9.27f - 1f && pine.Reach < 13f * 10f && pine.Under < 15f + 13f * 5.78f && pine.Under > 15f + 13f * 4.5f, $"trees: how far leaves reach, and from where ({pine.Reach:0}, {pine.Under:0})");
            RoofPlan.Tree At(float under) => new RoofPlan.Tree(Vector2.zero, 10f, under);
            float[] levels = RoofPlan.TreeCuts(new[] { At(90f), At(38f), At(52f), At(86f), At(55f) });
            Check(levels.Length == 3 && levels[0] == 38f && levels[1] == 55f && levels[2] == 86f, $"trees: a few heights, each under the leaves it is for ({string.Join(", ", levels)})");
            var many = new List<RoofPlan.Tree>();
            for (int k = 0; k < 12; k++) many.Add(At(40f + 20f * k));
            Check(RoofPlan.TreeCuts(many).Length <= 4 && RoofPlan.TreeCuts(new RoofPlan.Tree[0]).Length == 0, "trees: never many heights");

            // 40 x 40 m of ground at 10 m (a hill of 45 m at the top), a roof over the left edge, two trees.
            var hill = new float[1600];
            for (int i = 0; i < hill.Length; i++) hill[i] = i / 40 >= 36 ? 45f : 10f;
            var grid = new GroundGrid(new Vector2(50f, 20f), 1f, 40, 40, hill);
            var roof = new byte[1600];
            for (int i = 0; i < roof.Length; i++) roof[i] = (byte)(i % 40 < 4 ? 1 : 0);
            var roofPlan = new RoofMap(new Vector2(50f, 20f), 1f, 40, 40, roof, new[] { 14f });
            var two = new List<RoofPlan.Tree> { new RoofPlan.Tree(new Vector2(60f, 50f), 15f, 48f), new RoofPlan.Tree(new Vector2(80f, 50f), 12f, 90f) };
            RoofMap wood = RoofPlan.WithTrees(roofPlan, grid, null, two, RoofPlan.TreeCuts(two));
            Check(wood.Heights.Length == 3 && wood.FirstTree == 1 && wood.CutAt(51f, 50f) == 1 && wood.CutAt(60f, 50f) == 2 && wood.CutAt(82f, 50f) == 3, "trees: cut under their leaves, a roof's cut kept");
            Check(wood.CutAt(72f, 50f) == 2, "trees: where two overlap, under the lower one");
            Check(wood.CutAt(60f, 57f) == 0 && wood.CutAt(80f, 57f) == 3, "trees: not where the ground is right under the cut");
            Check(wood.NoShadows && !roofPlan.NoShadows && Near(wood.DimOf(1), RoofPlan.PartlyOpenDim) && Near(wood.DimOf(0), 1f), "trees: shown as covered, without shadows");
            BigArray<Color32> Crown(System.Func<int, int, bool> there)
            {
                BigArray<Color32> o = new Color32[1600];
                for (int i = 0; i < o.Length; i++) o[i] = there(i % 40, i / 40) ? new Color32(20, 130, 90, 255) : SceneImage.Nothing;
                return o;
            }
            RoofMap seenWood = RoofPlan.Refine(wood, 40, 40, 1f, new[] { Crown((x, y) => true), Crown((x, y) => y >= 24 && x < 20), Crown((x, y) => y >= 24) }, null, 0f);
            RoofMap kept = RoofPlan.KeepTrees(seenWood, out float covered);
            Check(ReferenceEquals(kept, seenWood) && kept.FirstTree == 1 && kept.CutCells == 160 && covered > 0.15f && covered < 0.4f && kept.CutAt(60f, 41f) == 0 && kept.CutAt(60f, 50f) == 2, $"trees: only where there are leaves ({covered:0.00})");
            RoofMap bush = RoofPlan.Refine(wood, 40, 40, 1f, new[] { Crown((x, y) => true), Crown((x, y) => y >= 26 && y < 31 && x < 12), Crown((x, y) => false) }, null, 0f);
            RoofMap roofsOnly = RoofPlan.KeepTrees(bush, out covered);
            Check(covered > 0f && covered < RoofPlan.LeastUnderTrees && roofsOnly.TreeCells == 0 && roofsOnly.CutCells == 160 && !roofsOnly.NoShadows, "trees: left whole where they hide little, the roofs still cut");
            Check(RoofPlan.KeepTrees(RoofPlan.Refine(RoofPlan.WithTrees(null, grid, null, two, RoofPlan.TreeCuts(two)), 40, 40, 1f, new[] { Crown((x, y) => y >= 26 && y < 31 && x < 12), Crown((x, y) => false) }, null, 0f), out _) == null, "trees: nothing left to cut");
            Check(SceneRender.TreesLine("Timber", 3, 154.2f, 0.48f, true) == "Giant trees on Timber: 3, up to 154 m wide, over 48% of what is in play; the view is opened under them.", "trees: what the log says");
            Check(SceneRender.RoofLine("Timber", kept, roofPlan, 1.2).Contains("cut at 14 m") && SceneRender.RoofLine("Timber", RoofPlan.WithTrees(null, grid, null, two, RoofPlan.TreeCuts(two)), null, 1.2).StartsWith("No roofs"), "trees: not counted as roofs in the log");

            // An edge that steps cell by cell comes out as a line.
            for (int i = 0; i < 100; i++) cells[i] = (byte)(i % 10 <= i / 10 ? 1 : 0);
            RoofMap slant = RoofPlan.Refine(new RoofMap(Vector2.zero, 1f, 10, 10, cells, new[] { 8f }), 40, 40, 0.25f, new[] { Over((x, y) => true) }, null, 0f);
            int longest = 0;
            for (int y = 4, last = -1, run = 0; y < 36; y++)
            {
                int end = 0;
                while (end < 40 && slant.Cut[y * 40 + end] != 0) end++;
                run = end == last ? run + 1 : 1;
                last = end;
                longest = Mathf.Max(longest, run);
            }
            Check(longest <= 2, $"roofs: a slanting edge runs smoothly ({longest})");

            // Blending shows an opened roof's ground darker, its objects too, and says so for the drawn map.
            BigArray<Color32> render = new Color32[1600];
            for (int i = 0; i < render.Length; i++) render[i] = new Color32(200, 100, 50, (byte)(i % 2 == 0 ? 255 : 0));
            BigArray<Color32> into = new Color32[1600];
            r.Blend(0, new Rect(50f, 20f, 10f, 10f), 40, 40, new RectInt(0, 0, 40, 40), render, into);
            Color32 thing = into[20 * 40 + 10], ground = into[20 * 40 + 11];
            Check(SceneImage.IsObject(thing) && thing.r > 155 && thing.r < 170 && ground.r == thing.r && ground.a > 15 && ground.a < 30, $"roofs: opened ground is a little darker ({thing}, {ground})");
            var before = new Color32(1, 2, 3, 0);
            for (int i = 0; i < into.Length; i++) { into[i] = before; render[i] = SceneImage.Nothing; }
            r.Blend(0, new Rect(50f, 20f, 10f, 10f), 40, 40, new RectInt(0, 0, 40, 40), render, into);
            Check(System.Array.TrueForAll(into.ToArray(), c => c.Equals(before)), "roofs: where the cut shows nothing at all, the roof stays");
            Check(r.PixelArea(0, new Rect(50f, 20f, 10f, 10f), 40, 40).width <= 13 && r.UsedIn(new Rect(50f, 20f, 1f, 10f)).Count == 0 && r.UsedIn(new Rect(50f, 20f, 9f, 9f)).Count == 1, "roofs: a cut's extent is known without looking through the grid");
        }

        /// <summary>How strong the light is, from how bright the ground is in two weaker ones.</summary>
        private static void ProbeTests()
        {
            BigArray<Color32> Ground(byte most, byte few)
            {
                BigArray<Color32> px = new Color32[100];
                for (int i = 0; i < 100; i++) px[i] = i < 95 ? new Color32(most, most, most, 255) : new Color32(few, few, few, 255);
                return px;
            }
            var play = new bool[100];
            for (int i = 0; i < 100; i++) play[i] = true;
            Check(Near(HoleProbe.Brightness(Ground(188, 255), play), 0.5f, 0.01f), "light: the brightness of most of the ground, not of a few white spots");
            BigArray<Color32> half = Ground(188, 255);
            for (int i = 0; i < 50; i++) half[i] = SceneImage.Nothing;
            Check(Near(HoleProbe.Brightness(half, play), 0.5f, 0.01f), "light: nothing there doesn't count");
            Check(HoleProbe.Brightness(half, new bool[100]) == 0f, "light: nothing in play is no brightness");
            Check(Near(HoleProbe.LightFor(0.4f, 0.16f, 0.7f, 0.28f), 1f), "light: full for grass");
            float snow = HoleProbe.LightFor(0.4f, 0.4f, 0.7f, 0.7f);
            Check(snow > 0.68f && snow < 0.76f, $"light: less for snow ({snow:0.00})");
            Check(Near(HoleProbe.LightFor(0.4f, 0.5f, 0.7f, 0.5f), 1f), "light: full where it makes no difference");
            Check(HoleProbe.LightFor(0.4f, 0.9f, 0.7f, 1f) >= 0.39f, "light: never next to none");
        }
    }
}
