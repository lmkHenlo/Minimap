using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Trees, structures, trunks and raised pieces drawn over the ground in the hole map.</summary>
    internal static partial class Tests
    {
        private static MapStyle CoverStyle(float water = -1000f, bool foliage = true, bool structures = true, bool night = false) =>
            new MapStyle { WaterHeight = water, WaterType = OutOfBoundsHazard.Water, Foliage = foliage, Structures = structures, Night = night };

        /// <summary>16 x 16, 1 m/px, fairway at 10 m: a structure 4 m tall at (8,8) r2, foliage at (3,3) r2, a raised piece at (12,3) r1, a trunk dot at (3,12).</summary>
        private static MapRaster Covered()
        {
            MapRaster r = Flat(16, 16, TerrainLayer.Fairway);
            r.EnsureCover();
            r.StampCover(r.PixelCentreWorld(8, 8), 2f, CoverKind.Structure, CoverRules.EncodeTop(4f));
            r.StampCover(r.PixelCentreWorld(3, 3), 2f, CoverKind.Foliage, CoverRules.EncodeTop(6f));
            r.StampCover(r.PixelCentreWorld(12, 3), 1f, CoverKind.Raised, CoverRules.EncodeTop(0.5f));
            r.StampCover(r.PixelCentreWorld(3, 12), 0.1f, CoverKind.Trunk, CoverRules.EncodeTop(5f));
            return r;
        }

        private static Color32 At(Color32[] img, int x, int y) => img[y * 16 + x];

        private static float GreenShare(Color32 c) => c.g / (float)Mathf.Max(1, c.r + c.g + c.b);

        private static void MapCoverTests()
        {
            Color32 ground = Palette.ForLayer(TerrainLayer.Fairway, false);
            Color32 water = Palette.Water(OutOfBoundsHazard.Water, false);

            // No cover: the picture is the same as before, whatever the settings.
            MapRaster bare = Flat(16, 16, TerrainLayer.Fairway);
            Color32[] bareOn = Compose(bare, CoverStyle());
            Color32[] bareOff = Compose(Flat(16, 16, TerrainLayer.Fairway), CoverStyle(foliage: false, structures: false));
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
            Color32[] shown = Compose(Covered(), CoverStyle());
            Check(!Same(At(shown, 8, 8), ground) && Same(At(shown, 8, 8), Palette.Structure(false)), "a structure is drawn in its colour");
            Check(Brightness(At(shown, 7, 8)) < Brightness(Palette.Structure(false)) && Same(At(shown, 7, 8), Palette.StructureEdge(false)),
                "a structure has a dark edge");
            Check(GreenShare(At(shown, 3, 3)) > GreenShare(ground) + 0.02f && Brightness(At(shown, 3, 3)) < Brightness(ground),
                "foliage tints the ground green");
            Check(!Same(At(shown, 12, 3), ground) && Brightness(At(shown, 12, 3)) > Brightness(ground), "a raised piece is tinted");
            Check(Same(At(shown, 3, 12), Palette.Trunk(false)), "a trunk is drawn");
            Check(Same(At(shown, 0, 15), ground), "ground without cover is unchanged");
            Check(Same(At(Compose(Covered(), CoverStyle(structures: false)), 8, 8), ground) &&
                  Same(At(Compose(Covered(), CoverStyle(foliage: false)), 3, 3), ground) &&
                  !Same(At(Compose(Covered(), CoverStyle(foliage: false)), 8, 8), ground) &&
                  Same(At(Compose(Covered(), CoverStyle(structures: false)), 12, 3), ground) &&
                  Same(At(Compose(Covered(), CoverStyle(structures: false)), 3, 12), ground),
                "each setting hides its cover");
            Check(Same(At(Compose(Covered(), CoverStyle(night: true)), 8, 8), Palette.Structure(true)) &&
                  Brightness(Palette.Structure(true)) < Brightness(Palette.Structure(false)) &&
                  Brightness(Palette.Canopy(true)) < Brightness(Palette.Canopy(false)) &&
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
            Color32[] edgedOut = Compose(edged, CoverStyle()), edgedBareOut = Compose(edgedBare, CoverStyle());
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
            Color32[] half = Compose(TwoStructures(), CoverStyle(water: 13f));
            Check(Same(At(half, 4, 8), water) && Same(At(half, 8, 8), Palette.StructureEdge(false)) && Same(At(half, 10, 8), Palette.Structure(false)),
                "the low one is under water, the tall one now has an edge where they met");

            // A trunk under a canopy with structures off is drawn as canopy, not as a hole down to the ground.
            Color32[] canopyOnly = Compose(UnderCanopy(16, 3, 3), CoverStyle(structures: false));
            Check(Same(At(canopyOnly, 3, 3), At(canopyOnly, 2, 3)) && Same(At(canopyOnly, 3, 3), At(canopyOnly, 4, 3)) && !Same(At(canopyOnly, 3, 3), ground),
                "structures off: a trunk under a canopy shows the canopy, not the ground");
            Check(Same(At(Compose(UnderCanopy(16, 3, 3), CoverStyle()), 3, 3), Palette.Trunk(false)), "structures on: the trunk is drawn");
            Check(Same(At(Compose(UnderCanopy(16, 3, 3), CoverStyle(foliage: false, structures: false)), 3, 3), ground), "both off: ground");
            InPlaceMatchesFull(() => UnderCanopy(16, 3, 3), CoverStyle(water: 11f, structures: false), CoverStyle(water: 16.5f, structures: false),
                "structures off: a trunk drawn as canopy goes under with it, in place as in full");
            InPlaceMatchesFull(() => UnderCanopy(16, 3, 3), CoverStyle(water: 16.5f, structures: false), CoverStyle(water: 11f, structures: false),
                "and comes back with it");
            // The canopy at x = 31 and the trunk at x = 32 lie in different 32 px blocks; only the canopy's block reaches the water.
            InPlaceMatchesFull(() => UnderCanopy(64, 32, 8), CoverStyle(water: 11f, structures: false), CoverStyle(water: 16.5f, structures: false),
                "a trunk drawn as canopy follows a canopy pixel in the next block");

            MapRaster flags = Covered();
            Color32[] flagsOut = Compose(flags, CoverStyle());
            Check(!flags.CanRecolourInPlace(CoverStyle(foliage: false), flagsOut) && !flags.CanRecolourInPlace(CoverStyle(structures: false), flagsOut) &&
                  flags.CanRecolourInPlace(CoverStyle(water: 3f), flagsOut),
                "a change of the cover settings needs a full redraw");
        }

        /// <summary>
        /// A size x size map, 1 m/px, fairway at 10 m: a canopy 6 m tall ending at x = <paramref name="tx"/> - 1 (r2 around
        /// (tx - 2, ty)) and one trunk pixel 0.5 m tall at (tx, ty), so the trunk's only canopy neighbour is to its left
        /// (for tx = 3 the canopy is centred on the trunk instead).
        /// </summary>
        private static MapRaster UnderCanopy(int size, int tx, int ty)
        {
            MapRaster r = Flat(size, size, TerrainLayer.Fairway);
            r.EnsureCover();
            Vector2 centre = tx == 3 ? r.PixelCentreWorld(tx, ty) : r.PixelCentreWorld(tx - 2, ty);
            r.StampCover(centre, 2f, CoverKind.Foliage, CoverRules.EncodeTop(6f));
            if (tx != 3)
                for (int y = 0; y < size; y++)
                for (int x = tx; x < size; x++)
                    if (r.Cover[y * size + x] != 0)
                        r.SetCover(y * size + x, CoverKind.None, 0);
            r.SetCover(ty * size + tx, CoverKind.Trunk, CoverRules.EncodeTop(0.5f));
            return r;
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

        private static void InPlaceMatchesFull(MapStyle before, MapStyle after, string what) => InPlaceMatchesFull(Covered, before, after, what);

        private static void InPlaceMatchesFull(System.Func<MapRaster> make, MapStyle before, MapStyle after, string what)
        {
            MapRaster r = make();
            Color32[] inPlace = Compose(r, before);
            bool can = r.CanRecolourInPlace(after, inPlace);
            int changed = can ? r.RecolourInPlace(after, inPlace, null) : -1;
            Color32[] full = Compose(make(), after);
            Check(can && changed >= 0 && SameAll(inPlace, full), $"{what} (in place {can}, changed {changed})");
        }
    }
}
