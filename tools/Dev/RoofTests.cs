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
            Check(hall != null && System.Array.TrueForAll(hall.Cut, k => k == 1), "roofs: over the whole hole");

            // Open terrain only.
            Check(RoofPlan.Make(RoofGrid(40, (x, y, s) => s.Add((x * 0.5f, float.NaN)), true), tee, -50f) == null, "roofs: open ground has no cuts");

            // A ceiling solid only from below, with a hole in what the rays found of it: all of it is opened.
            RoofMap cave = RoofPlan.Make(RoofGrid(60, (x, y, s) =>
            {
                bool gap = x >= 25 && x < 35 && y >= 25 && y < 35, rim = x == 0 || y == 0 || x == 59 || y == 59;
                if (gap || rim) s.Add((0f, float.NaN));
                else { s.Add((float.NaN, float.NaN)); s.Add((0f, 20f + x % 7)); }
            }), tee, -50f);
            Check(cave != null && cave.Heights.Length == 1 && System.Array.TrueForAll(cave.Cut, k => k == 1), "roofs: a ceiling known only from below, and gaps in it, are opened with one cut");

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
            var into = new Color32[16];
            var cutPicture = new Color32[16];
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
                Color32[] fullRender = Pattern(pw * ph, 3), wholeInto = Pattern(pw * ph, 4), partInto = (Color32[])wholeInto.Clone();
                var partRender = new Color32[area.width * area.height];
                for (int y = 0; y < area.height; y++)
                    System.Array.Copy(fullRender, (y + area.yMin) * pw + area.xMin, partRender, y * area.width, area.width);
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
                var picture = new Color32[80 * 80];
                var opened = new Color32[80 * 80];
                for (int i = 0; i < opened.Length; i++) opened[i] = new Color32(200, 0, 0, 255);
                fenced.Blend(0, new Rect(0f, 0f, 40f, 40f), 80, 80, new RectInt(0, 0, 80, 80), opened, picture);
                Check(picture[40 * 80 + 40].r == 200 && picture[40 * 80 + 41].r == 0 && picture[40 * 80 + 4].r == 200 && picture[40 * 80 + 3].r == 0, "roofs: and the opening ends at the line, to the pixel");
            }

            // A pair rendered in parts is done only when all of them are in, and never once dropped.
            var parts = new RenderPair(new Rect(0f, 0f, 2f, 2f), 4, 4, 1, 0) { PartsLeft = 2 };
            SceneRender.PartDone(parts);
            Check(!parts.Done, "parts: not done while one is still to come");
            SceneRender.PartDone(parts);
            Check(parts.Done, "parts: done with the last one");
            var dropped = new RenderPair(new Rect(0f, 0f, 2f, 2f), 4, 4, 1, 0) { PartsLeft = 1 };
            dropped.Fail();
            SceneRender.PartDone(dropped);
            Check(!dropped.Done, "parts: a dropped pair is never done");
            // No Man's Land (Dec 21): its render was dropped twice without a word; by elimination, its small cuts were read back before the big first part.
            var early = new RenderPair(new Rect(0f, 0f, 2f, 2f), 4, 4, 1, 0, dry: true) { PartsLeft = 3 };
            var put = new List<Color32[]>();
            Color32[] firstWith = new Color32[16], firstWithout = new Color32[16];
            early.OnceFirstLanded(() => { put.Add(early.With); SceneRender.PartDone(early); });
            Check(put.Count == 0 && !early.Failed && !early.Done, "parts: one that lands before the first waits for it");
            early.SetFirst(firstWith, firstWithout);
            SceneRender.PartDone(early);
            Check(put.Count == 1 && ReferenceEquals(put[0], firstWith) && ReferenceEquals(early.Without, firstWithout) && !early.Done, "parts: and goes into its pictures as soon as it is there");
            early.OnceFirstLanded(() => { put.Add(early.With); SceneRender.PartDone(early); });
            Check(put.Count == 2 && early.Done, "parts: later ones go in at once, and then all of it is done");
            var gone = new RenderPair(new Rect(0f, 0f, 2f, 2f), 4, 4, 1, 0) { PartsLeft = 2 };
            gone.OnceFirstLanded(() => put.Add(null));
            gone.Fail("a reason");
            gone.Fail();
            gone.SetFirst(firstWith, firstWithout);
            gone.OnceFirstLanded(() => put.Add(null));
            Check(put.Count == 2 && gone.Why == "a reason", "parts: nothing waits for a dropped pair, which says why it was dropped");
            var dry = new RenderPair(new Rect(0f, 0f, 2f, 2f), 4, 4, 1, 0, dry: true);
            Check(!dry.SameView(parts), "parts: a render without the lava is not the same as one with it");
            Check(LavaSurface.SpareLayer(k => k == 31 || k == 30 ? "used" : "") == 29 && LavaSurface.SpareLayer(k => "used") == -1, "lava: borrows only a layer with no name");
            Check(SceneRender.RoofLine("Arena", null, 0.25).StartsWith("No roofs") && SceneRender.RoofLine("Arena", map, 0.25).Contains("50% of the map, cut at 5, 9 m"), "roofs: the log line says how much is covered");
            Check(Near(RoofScan.CellFor(300f, 400f), 1f) && RoofScan.CellFor(2000f, 2000f) > 3f, "roofs: 1 m cells, bigger on huge holes");
        }
    }
}
