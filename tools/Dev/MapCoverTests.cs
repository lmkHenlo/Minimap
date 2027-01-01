using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Trees, structures, trunks and raised pieces drawn over the ground in the hole map.</summary>
    internal static partial class Tests
    {
        private static MapStyle CoverStyle(float water = -1000f, bool foliage = true, bool structures = true, bool night = false) =>
            new MapStyle { WaterHeight = water, WaterType = OutOfBoundsHazard.Water, Foliage = foliage, Structures = structures, Night = night };

        /// <summary>16 x 16, 1 m/px, fairway at 10 m: a structure 4 m tall at (8,8) r2, foliage at (3,3) r3, a raised piece at (12,3) r1, a trunk dot at (3,12).</summary>
        private static MapRaster Covered()
        {
            MapRaster r = Flat(16, 16, TerrainLayer.Fairway);
            r.EnsureCover();
            r.StampCover(r.PixelCentreWorld(8, 8), 2f, CoverKind.Structure, CoverRules.EncodeTop(4f));
            r.StampCover(r.PixelCentreWorld(3, 3), 3f, CoverKind.Foliage, CoverRules.EncodeTop(6f));
            r.StampCover(r.PixelCentreWorld(12, 3), 1f, CoverKind.Raised, CoverRules.EncodeTop(0.5f));
            r.StampCover(r.PixelCentreWorld(3, 12), 0.1f, CoverKind.Trunk, CoverRules.EncodeTop(5f));
            return r;
        }

        private static Color32 At(BigArray<Color32> img, int x, int y) => img[y * 16 + x];

        private static Color32 Scaled(Color32 c, float f) =>
            new Color32((byte)Mathf.Clamp(Mathf.RoundToInt(c.r * f), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * f), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * f), 0, 255), c.a);

        /// <summary>The expected flat structure fill: the ground desaturated by half, then x 0.62.</summary>
        private static Color32 StructureFill(Color32 g)
        {
            float lum = 0.299f * g.r + 0.587f * g.g + 0.114f * g.b;
            return Scaled(new Color32((byte)Mathf.RoundToInt(g.r * 0.5f + lum * 0.5f), (byte)Mathf.RoundToInt(g.g * 0.5f + lum * 0.5f),
                (byte)Mathf.RoundToInt(g.b * 0.5f + lum * 0.5f), 255), 0.62f);
        }

        /// <summary>Equal to within one level a channel (the edge is shaded in one step, the test rounds twice).</summary>
        private static bool Close(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) <= 1 && Mathf.Abs(a.g - b.g) <= 1 && Mathf.Abs(a.b - b.b) <= 1;

        private static float Warmth(Color32 c) => (c.r - c.b) / (float)Mathf.Max(1, c.r + c.g + c.b);

        /// <summary>A 5 x 5 rock on the given ground; with <paramref name="dome"/> its tops rise to the middle.</summary>
        private static BigArray<Color32> RockOn(TerrainLayer layer, bool dome, bool night)
        {
            MapRaster r = Flat(16, 16, layer);
            r.EnsureCover();
            for (int y = 5; y <= 9; y++)
            for (int x = 5; x <= 9; x++)
                r.SetCover(y * 16 + x, CoverKind.Structure, CoverRules.EncodeTop(dome ? 4f - 0.5f * (Mathf.Abs(x - 7) + Mathf.Abs(y - 7)) : 4f));
            return Compose(r, CoverStyle(night: night));
        }

        /// <summary>Structures take their dry ground type's colour: not blended, not water, shaded like the bare ground.</summary>
        private static void StructureBaseTests()
        {
            // Half on sand, half on grass, with a pond beside: each half has its own dry ground's fill, no blue or grey cast.
            MapRaster r = Flat(32, 16, TerrainLayer.Fairway);
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 12; x++)
                r.Layer[y * 32 + x] = (byte)TerrainLayer.Sand;
            r.EnsureCover();
            for (int y = 5; y <= 9; y++)
            for (int x = 6; x <= 17; x++)
                r.SetCover(y * 32 + x, CoverKind.Structure, CoverRules.EncodeTop(4f));
            BigArray<Color32> o = Compose(r, CoverStyle());
            Color32 sandFill = StructureFill(Palette.ForLayer(TerrainLayer.Sand, false)), grassFill = StructureFill(Palette.ForLayer(TerrainLayer.Fairway, false));
            Check(Close(o[7 * 32 + 8], sandFill) && Close(o[7 * 32 + 11], sandFill) && Close(o[7 * 32 + 12], grassFill) && Close(o[7 * 32 + 15], grassFill),
                $"a structure on a ground-type boundary: each side takes its own ground, no blend ({o[7 * 32 + 11]} {o[7 * 32 + 12]})");

            // On a slope with hillshading the structure is shaded like the bare ground beside it. The tops fall as the ground
            // rises so the roof is level and only the ground's shade shows.
            MapRaster slope = Flat(16, 16, TerrainLayer.Sand);
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                slope.Height[y * 16 + x] = 10f + 0.5f * x;
            slope.EnsureCover();
            for (int y = 5; y <= 9; y++)
            for (int x = 4; x <= 11; x++)
                slope.SetCover(y * 16 + x, CoverKind.Structure, CoverRules.EncodeTop(8f - 0.5f * x));
            MapStyle shaded = CoverStyle();
            shaded.Hillshade = true;
            Color32 bare = Compose(slope, new MapStyle { WaterHeight = -1000f, WaterType = OutOfBoundsHazard.Water, Hillshade = true })[7 * 16 + 8];
            Color32 rock = Compose(slope, shaded)[7 * 16 + 8];
            Check(Close(rock, StructureFill(bare)) && !Close(bare, Palette.ForLayer(TerrainLayer.Sand, false)),
                $"a structure on a slope is shaded like the ground ({rock} vs fill of {bare})");
        }

        private static void StructureFromGroundTests()
        {
            BigArray<Color32> onSand = RockOn(TerrainLayer.Sand, false, false), onGrass = RockOn(TerrainLayer.Fairway, false, false);
            Check(Warmth(onSand[7 * 16 + 7]) > Warmth(onGrass[7 * 16 + 7]) + 0.01f, "structures take their colour from the ground");
            Check(Same(onSand[7 * 16 + 7], StructureFill(Palette.ForLayer(TerrainLayer.Sand, false))), "a flat roof is the desaturated ground x 0.62");
            Color32 edge = onSand[7 * 16 + 5], fill = onSand[7 * 16 + 7];
            Check(Brightness(edge) < Brightness(fill) && Brightness(edge) > Brightness(fill) * 0.6f, "a soft darker edge, not black");
            Check(Close(edge, Scaled(fill, 0.7f)), "the edge is the fill x 0.7, with no false slope from the bare ground beside it");
            BigArray<Color32> dome = RockOn(TerrainLayer.Sand, true, false);
            Check(Brightness(dome[8 * 16 + 6]) > Brightness(dome[6 * 16 + 8]),
                $"rocks are lit from the north-west (north-west {dome[8 * 16 + 6]}, south-east {dome[6 * 16 + 8]})");
            Check(Close(dome[7 * 16 + 7], onSand[7 * 16 + 7]), "the crown of a dome is unshaded");
            Check(Brightness(RockOn(TerrainLayer.Sand, false, true)[7 * 16 + 7]) < Brightness(fill), "night holes darken structures with the ground");
        }

        private static float GreenShare(Color32 c) => c.g / (float)Mathf.Max(1, c.r + c.g + c.b);

        private static void MapCoverTests()
        {
            Color32 ground = Palette.ForLayer(TerrainLayer.Fairway, false);
            Color32 water = Palette.Water(OutOfBoundsHazard.Water, false);

            // No cover: the picture is the same as before, whatever the settings.
            MapRaster bare = Flat(16, 16, TerrainLayer.Fairway);
            BigArray<Color32> bareOn = Compose(bare, CoverStyle());
            BigArray<Color32> bareOff = Compose(Flat(16, 16, TerrainLayer.Fairway), CoverStyle(foliage: false, structures: false));
            Check(!bare.HasCover && SameAll(bareOn, bareOff) && SameAll(bareOn, Compose(Flat(16, 16, TerrainLayer.Fairway), Plain)),
                "no cover: same picture as before");
            Check(SameAll(Compose(Covered(), CoverStyle(foliage: false, structures: false)), bareOn),
                "cover with both settings off: same picture as without cover");

            // Storage and stamping.
            MapRaster stamped = Flat(16, 16, TerrainLayer.Fairway);
            Check(stamped.Cover == null && stamped.CoverTop == null, "no cover arrays until asked for");
            stamped.EnsureCover();
            Check(stamped.HasCover && stamped.Cover.Length == 256 && stamped.CoverTop.Length == 256, "EnsureCover makes one kind and one top per pixel");
            stamped.StampCover(stamped.PixelCentreWorld(5, 5), 0.1f, CoverKind.Pole, 20);
            int marked = 0;
            for (int i = 0; i < stamped.Cover.Length; i++)
                if (stamped.Cover[i] != 0) marked++;
            Check(marked == 1 && stamped.Cover[5 * 16 + 5] == (byte)CoverKind.Pole && stamped.CoverTop[5 * 16 + 5] == 20,
                $"a tiny stamp still marks one pixel ({marked})");
            stamped.StampCover(new Vector2(2f, 2f), 0.1f, CoverKind.Pole, 20); // a pixel corner, not a centre
            marked = 0;
            for (int i = 0; i < stamped.Cover.Length; i++)
                if (stamped.Cover[i] != 0) marked++;
            Check(marked > 1, $"a tiny stamp between pixel centres still marks something ({marked - 1})");
            // A pole under a taller roof leaves the roof alone; one standing above it is drawn.
            MapRaster roofed = Flat(16, 16, TerrainLayer.Fairway);
            roofed.StampCover(roofed.PixelCentreWorld(8, 8), 3f, CoverKind.Structure, CoverRules.EncodeTop(5f));
            roofed.StampCover(roofed.PixelCentreWorld(8, 8), 0.1f, CoverKind.Pole, CoverRules.EncodeTop(3f));
            Check(roofed.Cover[8 * 16 + 8] == (byte)CoverKind.Structure && roofed.CoverTop[8 * 16 + 8] == CoverRules.EncodeTop(5f),
                "a pole under a roof is not stamped into it");
            roofed.StampCover(roofed.PixelCentreWorld(8, 8), 0.1f, CoverKind.Pole, CoverRules.EncodeTop(7f));
            Check(roofed.Cover[8 * 16 + 8] == (byte)CoverKind.Pole, "a pole above the roof is");
            roofed.StampCover(roofed.PixelCentreWorld(8, 8), 0.1f, CoverKind.Trunk, CoverRules.EncodeTop(1f));
            Check(roofed.Cover[8 * 16 + 8] == (byte)CoverKind.Trunk, "trunks still stamp over anything");
            stamped.ClearCover(new Rect(0f, 0f, 16f, 16f), float.NegativeInfinity, float.PositiveInfinity);
            bool cleared = true;
            for (int i = 0; i < stamped.Cover.Length; i++)
                if (stamped.Cover[i] != 0) cleared = false;
            Check(cleared, "ClearCover removes cover whose centre is in the rectangle");

            // Clearing under a moving thing only takes cover whose top lies within its height range: an item box
            // (10 to 11 m, on ground at 10 m) under a canopy 6 m up leaves the canopy, but takes a 1 m crate's top.
            MapRaster boxed = Flat(16, 16, TerrainLayer.Fairway);
            boxed.StampCover(boxed.PixelCentreWorld(4, 4), 3f, CoverKind.Foliage, CoverRules.EncodeTop(6f));
            boxed.SetCover(4 * 16 + 12, CoverKind.Structure, CoverRules.EncodeTop(1f));
            boxed.ClearCover(new Rect(2f, 2f, 12f, 4f), 10f - 0.5f, 11f + 0.5f);
            Check(boxed.Cover[4 * 16 + 4] == (byte)CoverKind.Foliage && boxed.Cover[4 * 16 + 5] == (byte)CoverKind.Foliage,
                "a box under a canopy doesn't punch a hole in it");
            Check(boxed.Cover[4 * 16 + 12] == 0 && boxed.CoverTop[4 * 16 + 12] == 0, "cover whose top is within the box's height is cleared");
            var copied = new MapRaster(16, 16, 1f, Vector2.zero, null, null, new byte[256], new byte[256]);
            Check(copied.HasCover && new MapRaster(16, 16, 1f, Vector2.zero, null, null, null, null).HasCover == false,
                "the constructor takes cover arrays (or none)");

            // Drawing.
            BigArray<Color32> shown = Compose(Covered(), CoverStyle());
            Color32 fill = StructureFill(ground);
            Check(!Same(At(shown, 8, 8), ground) && Same(At(shown, 8, 8), fill), "a structure is drawn from its ground (desaturated, x 0.62)");
            Check(Brightness(At(shown, 7, 8)) < Brightness(fill) && Close(At(shown, 7, 8), Scaled(fill, 0.7f)),
                "a structure has a soft darker edge (fill x 0.7)");
            Check(GreenShare(At(shown, 3, 3)) > GreenShare(ground) + 0.01f && Brightness(At(shown, 3, 3)) < Brightness(ground),
                $"foliage darkens the ground and tints it a little greener ({At(shown, 3, 3)} on {ground})");
            Check(!Same(At(shown, 12, 3), ground) && Brightness(At(shown, 12, 3)) > Brightness(ground), "a raised piece is tinted");
            Check(Same(At(Compose(Covered(), CoverStyle(foliage: false)), 3, 12), Scaled(ground, 0.45f)) && Same(At(shown, 3, 12), ground),
                "a trunk is drawn as the ground x 0.45 (with leaves off; at this zoom with leaves on it is ground)");
            Check(Same(At(shown, 0, 15), ground), "ground without cover is unchanged");
            Check(Same(At(Compose(Covered(), CoverStyle(structures: false)), 8, 8), ground) &&
                  Same(At(Compose(Covered(), CoverStyle(foliage: false)), 3, 3), ground) &&
                  !Same(At(Compose(Covered(), CoverStyle(foliage: false)), 8, 8), ground) &&
                  Same(At(Compose(Covered(), CoverStyle(structures: false)), 12, 3), ground) &&
                  Same(At(Compose(Covered(), CoverStyle(structures: false)), 3, 12), ground),
                "each setting hides its cover");
            Color32 nightGround8 = Palette.ForLayer(TerrainLayer.Fairway, true);
            Check(Same(At(Compose(Covered(), CoverStyle(night: true)), 8, 8), StructureFill(nightGround8)) &&
                  Brightness(StructureFill(nightGround8)) < Brightness(fill) &&
                  Brightness(At(Compose(Covered(), CoverStyle(night: true)), 3, 3)) < Brightness(At(shown, 3, 3)) &&
                  Brightness(Palette.Raised(true)) < Brightness(Palette.Raised(false)),
                "night holes use night colours");

            // Water: a structure 4 m tall on ground at 10 m goes under at 14 m.
            Check(Same(At(Compose(Covered(), CoverStyle(water: 15f)), 8, 8), water) &&
                  !Same(At(Compose(Covered(), CoverStyle(water: 13f)), 8, 8), water),
                "a structure 4 m tall goes under at 14 m, not before");
            var pool = new List<WaterPool> { new WaterPool(Matrix4x4.identity, new Vector2(0f, 0f), new Vector2(16f, 16f), 15f, OutOfBoundsHazard.Water) };
            MapStyle pooled = CoverStyle();
            pooled.Pools = pool;
            Check(Same(At(Compose(Covered(), pooled), 8, 8), water), "a pool's own level covers the structure too");

            // The playable edge: the boundary runs along x = 8.
            var boundary = new List<Vector2> { new Vector2(-1, -1), new Vector2(8, -1), new Vector2(8, 17), new Vector2(-1, 17), new Vector2(-1, -1) };
            MapRaster edged = Covered();
            edged.DrawBoundary(boundary);
            MapRaster edgedBare = Flat(16, 16, TerrainLayer.Fairway);
            edgedBare.DrawBoundary(boundary);
            BigArray<Color32> edgedOut = Compose(edged, CoverStyle()), edgedBareOut = Compose(edgedBare, CoverStyle());
            Check(Same(At(edgedOut, 9, 8), At(edgedBareOut, 9, 8)) && Same(At(edgedOut, 8, 8), At(edgedBareOut, 8, 8)),
                "cover outside the playable edge is not drawn");
            Check(!Same(At(edgedOut, 7, 8), At(edgedBareOut, 7, 8)), "cover just inside it is");
            MapRaster farOut = Flat(16, 16, TerrainLayer.Fairway);
            farOut.EnsureCover();
            farOut.StampCover(farOut.PixelCentreWorld(13, 8), 2f, CoverKind.Structure, 16);
            farOut.DrawBoundary(boundary);
            Check(Same(At(Compose(farOut, CoverStyle()), 13, 8), Palette.OutOfBounds), "cover well outside is out of bounds");

            // In place vs full: water rises past the top (and falls back), main level and a pool's level.
            InPlaceMatchesFull(CoverStyle(water: 11f), CoverStyle(water: 14.5f), "rising water hides cover the same way in place as in a full redraw");
            InPlaceMatchesFull(CoverStyle(water: 14.5f), CoverStyle(water: 11f), "falling water shows it again the same way");
            MapStyle poolLow = CoverStyle(), poolHigh = CoverStyle();
            poolLow.Pools = new List<WaterPool> { new WaterPool(Matrix4x4.identity, Vector2.zero, new Vector2(16f, 16f), 11f, OutOfBoundsHazard.Water) };
            poolHigh.Pools = new List<WaterPool> { new WaterPool(Matrix4x4.identity, Vector2.zero, new Vector2(16f, 16f), 14.5f, OutOfBoundsHazard.Water) };
            InPlaceMatchesFull(poolLow, poolHigh, "a rising pool hides cover the same way in place");
            InPlaceMatchesFull(CoverStyle(water: 11f), CoverStyle(water: 13.9f), "water below the top leaves it the same way in place");
            // Two structures side by side, 2 m and 6 m tall: water at 13 m covers only the lower one, and the taller
            // one's edge against it must appear the same way in place as in a full redraw.
            InPlaceMatchesFull(TwoStructures, CoverStyle(water: 11f), CoverStyle(water: 13f), "water covering one of two touching structures, in place as in full");
            InPlaceMatchesFull(TwoStructures, CoverStyle(water: 13f), CoverStyle(water: 11f), "and uncovering it again");
            BigArray<Color32> half = Compose(TwoStructures(), CoverStyle(water: 13f));
            // The ground is all under water here, so the tall one takes its colour from the dry fairway beneath, not the water.
            Color32 dry = StructureFill(ground);
            Check(Same(At(half, 4, 8), water) && Close(At(half, 10, 8), dry) && Close(At(half, 8, 8), Scaled(dry, 0.7f)),
                "the low one is under water, the tall one now has an edge where they met");

            SoftCanopyTests(ground, water);
            StructureFromGroundTests();
            StructureBaseTests();

            MapRaster flags = Covered();
            BigArray<Color32> flagsOut = Compose(flags, CoverStyle());
            Check(!flags.CanRecolourInPlace(CoverStyle(foliage: false), flagsOut) && !flags.CanRecolourInPlace(CoverStyle(structures: false), flagsOut) &&
                  flags.CanRecolourInPlace(CoverStyle(water: 3f), flagsOut),
                "a change of the cover settings needs a full redraw");
        }

        /// <summary>16 x 16, 1 m/px, fairway at 10 m: a structure 2 m tall over x 0..7 and one 6 m tall over x 8..15 (rows 4..11).</summary>
        private static MapRaster TwoStructures()
        {
            MapRaster r = Flat(16, 16, TerrainLayer.Fairway);
            r.EnsureCover();
            for (int y = 4; y < 12; y++)
            for (int x = 0; x < 16; x++)
                r.SetCover(y * 16 + x, CoverKind.Structure, CoverRules.EncodeTop(x < 8 ? 2f : 6f));
            return r;
        }

        /// <summary>A size x size map at <paramref name="mpp"/> metres per pixel, fairway at 10 m, no cover yet.</summary>
        private static MapRaster FlatAt(int size, float mpp)
        {
            var r = new MapRaster(size, size, mpp, Vector2.zero);
            for (int i = 0; i < size * size; i++)
            {
                r.Layer[i] = (byte)TerrainLayer.Fairway;
                r.Height[i] = 10f;
                r.Sampled[i] = true;
            }
            r.EnsureCover();
            return r;
        }

        /// <summary>Marks the pixels x0..x1, y0..y1 (inclusive) as this cover with a top this many metres up.</summary>
        private static void Fill(MapRaster r, int x0, int y0, int x1, int y1, CoverKind kind, float top)
        {
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                r.SetCover(y * r.Width + x, kind, CoverRules.EncodeTop(top));
        }

        /// <summary>32 x 32 at 0.5 m/px (softened over 3 px): a square canopy 6 m tall over x and y 8..23.</summary>
        private static MapRaster SquareCanopy()
        {
            MapRaster r = FlatAt(32, 0.5f);
            Fill(r, 8, 8, 23, 23, CoverKind.Foliage, 6f);
            return r;
        }

        /// <summary>
        /// 48 x 48 at 0.25 m/px: a round canopy 4 m in radius and 6 m tall at (24, 24), with a trunk 0.3 m
        /// across (5 m tall) at its centre; without <paramref name="trunk"/> the trunk's pixels are left bare instead.
        /// </summary>
        private static MapRaster TrunkInCanopy(bool trunk)
        {
            MapRaster r = FlatAt(48, 0.25f);
            r.StampCover(r.PixelCentreWorld(24, 24), 4f, CoverKind.Foliage, CoverRules.EncodeTop(6f));
            r.StampCover(r.PixelCentreWorld(24, 24), 0.3f, CoverKind.Trunk, CoverRules.EncodeTop(5f));
            if (!trunk)
                for (int i = 0; i < r.Cover.Length; i++)
                    if (r.Cover[i] == (byte)CoverKind.Trunk)
                        r.SetCover(i, CoverKind.None, 0);
            return r;
        }

        /// <summary>
        /// 64 x 64 at 1 m/px: a canopy 6 m tall over x 20..31 (the first 32 px block), y 20..40, so its soft rim at x = 32 lies
        /// in the next block, with a trunk 0.5 m tall in that rim at (32, 30); and two trees, 8 m and 3 m tall, 2 px apart.
        /// </summary>
        private static MapRaster RimAcrossBlocks()
        {
            MapRaster r = FlatAt(64, 1f);
            Fill(r, 20, 20, 31, 40, CoverKind.Foliage, 6f);
            r.SetCover(30 * 64 + 32, CoverKind.Trunk, CoverRules.EncodeTop(0.5f));
            Fill(r, 40, 48, 47, 55, CoverKind.Foliage, 8f);
            Fill(r, 50, 48, 57, 55, CoverKind.Foliage, 3f);
            return r;
        }

        private static bool SameHueFamily(Color32 a, Color32 b)
        {
            int Top(Color32 c) => c.g >= c.r && c.g >= c.b ? 1 : c.r >= c.b ? 0 : 2;
            return Top(a) == Top(b) && GreenShare(a) >= GreenShare(b) - 0.01f;
        }

        private static void SoftCanopyTests(Color32 ground, Color32 water)
        {
            Check(Near(MapRaster.CanopySoftMetres, 1.5f), "canopies are softened over 1.5 m");

            // Shape: a square canopy's corners round off; two canopies a pixel apart merge.
            MapRaster square = SquareCanopy();
            BigArray<Color32> squareOut = Compose(square, CoverStyle());
            int Alpha(MapRaster r, int x, int y) => r.CanopyAlphaAt(y * r.Width + x);
            Check(Alpha(square, 8, 8) < Alpha(square, 15, 8) && Alpha(square, 15, 15) == 255 && Alpha(square, 2, 2) == 0,
                $"canopy corners are rounded (corner {Alpha(square, 8, 8)}, edge {Alpha(square, 15, 8)}, middle {Alpha(square, 15, 15)})");
            MapRaster pair = FlatAt(32, 0.5f);
            Fill(pair, 4, 8, 14, 23, CoverKind.Foliage, 6f);
            Fill(pair, 16, 8, 26, 23, CoverKind.Foliage, 6f);
            Compose(pair, CoverStyle());
            Check(Alpha(pair, 15, 15) > 0 && pair.Cover[15 * 32 + 15] == 0, $"close trees merge into one patch ({Alpha(pair, 15, 15)})");
            MapRaster speck = FlatAt(32, 0.5f);
            speck.SetCover(16 * 32 + 16, CoverKind.Foliage, CoverRules.EncodeTop(6f));
            Check(SameAll(Compose(speck, CoverStyle()), Compose(FlatAt(32, 0.5f), CoverStyle())), "a lone speck of leaves is softened away");

            // Colour: a darker, greener version of the ground, lit from the north-west.
            Color32 middle = squareOut[15 * 32 + 15];
            Check(Brightness(middle) < Brightness(ground) && SameHueFamily(middle, ground) && GreenShare(middle) > GreenShare(ground),
                $"a canopy is a darker version of the ground ({middle} on {ground})");
            Color32 west = squareOut[15 * 32 + 8], east = squareOut[15 * 32 + 23], north = squareOut[23 * 32 + 15], south = squareOut[8 * 32 + 15];
            Check(Alpha(square, 8, 15) == Alpha(square, 23, 15) && Brightness(west) > Brightness(east) && Brightness(north) > Brightness(south),
                $"canopies are lit from the north-west (west {west}, east {east}, north {north}, south {south})");
            Color32 nightMiddle = Compose(SquareCanopy(), CoverStyle(night: true))[15 * 32 + 15];
            Color32 nightGround = Palette.ForLayer(TerrainLayer.Fairway, true);
            Check(Brightness(nightMiddle) < Brightness(nightGround) && Brightness(nightMiddle) < Brightness(middle),
                "at night a canopy darkens the night ground");
            Check(SameAll(Compose(SquareCanopy(), CoverStyle(foliage: false)), Compose(FlatAt(32, 0.5f), CoverStyle())),
                "leaves off: no canopy");

            // A trunk under leaves is drawn as the canopy there (0.25 m/px, with either structures setting), not as a dot.
            MapRaster trunked = TrunkInCanopy(true);
            BigArray<Color32> trunkOn = Compose(trunked, CoverStyle());
            int centre = 24 * 48 + 24;
            Check(trunked.Cover[centre] == (byte)CoverKind.Trunk && trunked.CanopyAlphaAt(centre) > 127 &&
                  SameAll(trunkOn, Compose(TrunkInCanopy(false), CoverStyle())) && !Same(trunkOn[centre], Scaled(ground, 0.45f)),
                "no trunk dot under leaves, even with structures on");
            Check(SameAll(Compose(TrunkInCanopy(true), CoverStyle(structures: false)), Compose(TrunkInCanopy(false), CoverStyle(structures: false))),
                "nor with structures off");
            Check(Same(Compose(TrunkInCanopy(true), CoverStyle(foliage: false))[centre], Scaled(ground, 0.45f)), "leaves off: the trunk is drawn");
            Check(Same(Compose(TrunkInCanopy(true), CoverStyle(foliage: false, structures: false))[centre], ground), "both off: ground");

            // Trunk dots only up close: at 0.5 m/px a bare trunk with leaves on is ground; at 0.25 m/px, or with leaves off, a dot.
            Check(Near(MapRaster.TrunkDetailMetresPerPixel, 0.3f), "trunk dots show at 0.3 m/px or finer");
            MapRaster Lone(float mpp)
            {
                MapRaster t = FlatAt(32, mpp);
                t.SetCover(16 * 32 + 16, CoverKind.Trunk, CoverRules.EncodeTop(5f));
                return t;
            }
            int lone = 16 * 32 + 16;
            Check(Same(Compose(Lone(0.5f), CoverStyle())[lone], ground) && Same(Compose(Lone(0.25f), CoverStyle())[lone], Scaled(ground, 0.45f)) &&
                  Same(Compose(Lone(0.5f), CoverStyle(foliage: false))[lone], Scaled(ground, 0.45f)),
                "trunk dots only up close or with leaves off");

            // Water: the soft rim (pixels with no leaves of their own) goes under with its canopy, in place as in full.
            MapRaster rimmed = SquareCanopy();
            int rim = 15 * 32 + 7;
            Compose(rimmed, CoverStyle());
            Check(rimmed.Cover[rim] == 0 && rimmed.CanopyAlphaAt(rim) > 0, "the square's rim has canopy but no leaves of its own");
            InPlaceMatchesFull(SquareCanopy, CoverStyle(water: 11f), CoverStyle(water: 25f), "rising water hides the soft rim with its canopy, in place as in full");
            InPlaceMatchesFull(SquareCanopy, CoverStyle(water: 25f), CoverStyle(water: 11f), "falling water shows it again");
            InPlaceMatchesFull(SquareCanopy, CoverStyle(water: 11f), CoverStyle(water: 15.9f), "water below the canopy's top leaves it, in place as in full");
            Check(Same(Compose(SquareCanopy(), CoverStyle(water: 25f))[rim], water) && !Same(Compose(SquareCanopy(), CoverStyle(water: 15.9f))[rim], water),
                "the rim is water once the canopy's top is under, not before");
            InPlaceMatchesFull(RimAcrossBlocks, CoverStyle(water: 11f), CoverStyle(water: 16.5f), "a rim in the next 32 px block goes under with its canopy");
            InPlaceMatchesFull(RimAcrossBlocks, CoverStyle(water: 16.5f), CoverStyle(water: 11f), "and comes back");
            InPlaceMatchesFull(RimAcrossBlocks, CoverStyle(water: 11f, structures: false), CoverStyle(water: 16.5f, structures: false),
                "structures off: a trunk in the rim goes under with the canopy");
            InPlaceMatchesFull(RimAcrossBlocks, CoverStyle(water: 11f), CoverStyle(water: 14f), "a short tree beside a tall one goes under, in place as in full");
            InPlaceMatchesFull(RimAcrossBlocks, CoverStyle(water: 14f), CoverStyle(water: 11f), "and comes back");
            BigArray<Color32> shortUnder = Compose(RimAcrossBlocks(), CoverStyle(water: 14f));
            Check(Same(shortUnder[52 * 64 + 56], water) && !Same(shortUnder[52 * 64 + 41], water), "the short tree is under, the tall one is not");
            // The canopy's top is the highest leaves' within the blur's reach (twice the radius, 4 px here): x = 51 is
            // within reach of the tall tree (x 47), the short tree's x = 52 is not.
            Check(!Same(shortUnder[52 * 64 + 51], water) && Same(shortUnder[52 * 64 + 52], water),
                "the rim between them goes under with the nearest taller leaves only");

            // A concave rim: leaves all round a 5 x 5 clearing (1 m/px, radius 2 px) give its centre some canopy with no
            // leaves within the radius; it still goes by the leaves around it, not by its own flooded ground.
            System.Func<MapRaster> clearing = () =>
            {
                MapRaster r = FlatAt(32, 1f);
                Fill(r, 12, 12, 20, 20, CoverKind.Foliage, 6f);
                for (int y = 14; y <= 18; y++)
                for (int x = 14; x <= 18; x++)
                    r.SetCover(y * 32 + x, CoverKind.None, 0);
                return r;
            };
            MapRaster cleared = clearing();
            BigArray<Color32> flooded = Compose(cleared, CoverStyle(water: 11f));
            int glade = 16 * 32 + 16;
            Check(cleared.Cover[glade] == 0 && cleared.CanopyAlphaAt(glade) > 0 && !Same(flooded[glade], water),
                $"a clearing's soft centre keeps its canopy over flooded ground (alpha {cleared.CanopyAlphaAt(glade)})");
            InPlaceMatchesFull(clearing, CoverStyle(water: 11f), CoverStyle(water: 16.5f), "and goes under with the leaves round it, in place as in full");

            // A raised piece under the soft rim: its light tint over the canopy colour, not a light spot on bare ground.
            System.Func<bool, MapRaster> rimRaised = raised =>
            {
                MapRaster r = SquareCanopy();
                if (raised)
                    r.SetCover(rim, CoverKind.Raised, CoverRules.EncodeTop(0.5f));
                return r;
            };
            Color32 canopyRim = Compose(rimRaised(false), CoverStyle())[rim];
            Color32 raisedRim = Compose(rimRaised(true), CoverStyle())[rim];
            MapRaster bareRaised = FlatAt(32, 0.5f);
            bareRaised.SetCover(rim, CoverKind.Raised, CoverRules.EncodeTop(0.5f));
            Color32 raisedBare = Compose(bareRaised, CoverStyle())[rim];
            Check(Brightness(raisedRim) > Brightness(canopyRim) && Brightness(raisedRim) < Brightness(raisedBare),
                $"a raised piece under the rim is tinted over the canopy ({raisedRim}; canopy {canopyRim}, on bare ground {raisedBare})");
            InPlaceMatchesFull(() => rimRaised(true), CoverStyle(water: 11f), CoverStyle(water: 25f), "and goes under the same way in place");

            // Cover with no leaves at all: with structures off it draws exactly as no cover, leaves on or off.
            System.Func<MapRaster> leafless = () =>
            {
                MapRaster r = Covered();
                for (int i = 0; i < r.Cover.Length; i++)
                    if (r.Cover[i] == (byte)CoverKind.Foliage)
                        r.SetCover(i, CoverKind.None, 0);
                return r;
            };
            Check(SameAll(Compose(leafless(), CoverStyle(structures: false)), Compose(Flat(16, 16, TerrainLayer.Fairway), CoverStyle(structures: false))) &&
                  SameAll(Compose(leafless(), CoverStyle(foliage: false, structures: false)), Compose(Flat(16, 16, TerrainLayer.Fairway), CoverStyle(foliage: false, structures: false))),
                "cover without leaves, structures off: the same picture as no cover");

            TileEdgeContinuous();
            TileEdgeLowWall();
        }

        /// <summary>A low wall cut by a tile edge isn't dropped as "small" in the tile: each tile matches that piece of one big map.</summary>
        private static void TileEdgeLowWall()
        {
            var origin = new Vector2(10f, 20f);
            const float mpp = 0.5f;
            const int tile = 16;
            var grid = new TileGrid(new Rect(origin.x, origin.y, 4 * tile * mpp, 4 * tile * mpp), mpp, false, tile);
            // A wall 0.5 m wide and 1 m tall from x = 12 m, crossing the tile edge at x = 18 m and ending 1 m inside tile (1, 1).
            void Paint(MapRaster r)
            {
                r.EnsureCover();
                for (int y = 0; y < r.Rows; y++)
                for (int x = 0; x < r.Width; x++)
                {
                    int i = y * r.Width + x;
                    Vector2 w = r.PixelCentreWorld(x, y);
                    (byte l, float h) = Ground(w);
                    r.Layer[i] = l;
                    r.Height[i] = h;
                    r.Sampled[i] = true;
                    if (w.x >= 12f && w.x < 19f && w.y >= 30f && w.y < 30.5f)
                        r.SetCover(i, CoverKind.Structure, CoverRules.EncodeTop(1f));
                }
            }
            var style = new MapStyle { WaterHeight = -1000f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Foliage = false, Structures = true };
            var whole = new MapRaster(4 * tile, 4 * tile, mpp, origin);
            Paint(whole);
            BigArray<Color32> wholeOut = Compose(whole, style);
            MapRaster tileRaster = grid.NewRaster(new TileKey(1, 1));
            Paint(tileRaster);
            BigArray<Color32> cut = grid.Crop(Compose(tileRaster, style));
            int differ = 0, wallPixels = 0;
            for (int y = 0; y < tile; y++)
            for (int x = 0; x < tile; x++)
            {
                int g = (tile + y) * whole.Width + tile + x;
                if (whole.Cover[g] != 0)
                    wallPixels++;
                if (cut[y * tile + x].r != wholeOut[g].r || cut[y * tile + x].g != wholeOut[g].g || cut[y * tile + x].b != wholeOut[g].b)
                    differ++;
            }
            Check(wallPixels > 0 && differ == 0, $"a low wall crossing a tile edge is the same in the tile as in the whole map ({differ} pixels differ, {wallPixels} wall pixels)");
        }

        /// <summary>A canopy cut by a tile edge shades the same on both sides: each tile matches that piece of one big map.</summary>
        private static void TileEdgeContinuous()
        {
            var origin = new Vector2(10f, 20f);
            const float mpp = 0.5f;
            const int tile = 16;
            var grid = new TileGrid(new Rect(origin.x, origin.y, 4 * tile * mpp, 4 * tile * mpp), mpp, true, tile);
            // Canopies crossing the tile edges at x = 26 m and y = 36 m, 6 m tall, with a trunk in one.
            var trees = new[] { new Vector3(26f, 32f, 3f), new Vector3(22.5f, 36.5f, 2.5f), new Vector3(34f, 44f, 4f), new Vector3(30f, 36f, 1.5f) };
            void Paint(MapRaster r)
            {
                r.EnsureCover();
                for (int y = 0; y < r.Rows; y++)
                for (int x = 0; x < r.Width; x++)
                {
                    int i = y * r.Width + x;
                    Vector2 w = r.PixelCentreWorld(x, y);
                    (byte l, float h) = Ground(w);
                    r.Layer[i] = l;
                    r.Height[i] = h;
                    r.Sampled[i] = true;
                    foreach (Vector3 t in trees)
                        if ((w - new Vector2(t.x, t.y)).sqrMagnitude < t.z * t.z)
                            r.SetCover(i, CoverKind.Foliage, CoverRules.EncodeTop(6f));
                    if ((w - new Vector2(26f, 32f)).sqrMagnitude < 0.3f * 0.3f)
                        r.SetCover(i, CoverKind.Trunk, CoverRules.EncodeTop(5f));
                }
            }
            var style = new MapStyle { WaterHeight = -1000f, WaterType = OutOfBoundsHazard.Water, Hillshade = true, Foliage = true, Structures = true };
            var whole = new MapRaster(4 * tile, 4 * tile, mpp, origin);
            Paint(whole);
            BigArray<Color32> wholeOut = Compose(whole, style);
            int worst = 0, rimNearEdge = 0;
            // The inner tiles: their borders lie inside the big map, so its own outer edge doesn't count.
            for (int ty = 1; ty <= 2; ty++)
            for (int tx = 1; tx <= 2; tx++)
            {
                MapRaster raster = grid.NewRaster(new TileKey(tx, ty));
                Paint(raster);
                BigArray<Color32> cut = grid.Crop(Compose(raster, style));
                for (int y = 0; y < tile; y++)
                for (int x = 0; x < tile; x++)
                {
                    int gx = tx * tile + x, gy = ty * tile + y, g = gy * whole.Width + gx;
                    Color32 a = cut[y * tile + x], b = wholeOut[g];
                    worst = Mathf.Max(worst, Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b))));
                    int alpha = whole.CanopyAlphaAt(g);
                    if (alpha > 0 && alpha < 255 && (x < 3 || y < 3 || x >= tile - 3 || y >= tile - 3))
                        rimNearEdge++;
                }
            }
            Check(rimNearEdge > 0 && worst == 0,
                $"a canopy cut by a tile edge shades the same on both sides (worst difference {worst}, soft rim pixels by an edge {rimNearEdge})");
        }

        private static void InPlaceMatchesFull(MapStyle before, MapStyle after, string what) => InPlaceMatchesFull(Covered, before, after, what);

        private static void InPlaceMatchesFull(System.Func<MapRaster> make, MapStyle before, MapStyle after, string what)
        {
            MapRaster r = make();
            BigArray<Color32> inPlace = Compose(r, before);
            bool can = r.CanRecolourInPlace(after, inPlace);
            int changed = can ? r.RecolourInPlace(after, inPlace, null) : -1;
            BigArray<Color32> full = Compose(make(), after);
            Check(can && changed >= 0 && SameAll(inPlace, full), $"{what} (in place {can}, changed {changed})");
        }
    }
}
