using System.Collections.Generic;
using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Long thin tails taken off a hole's outline, tried on real ones.</summary>
    internal static partial class Tests
    {
        // Outlines traced from saved maps, in metres.
        private static readonly float[] DetourOutline =
        {
            583, 47, 574, 38, 559, 28, 542, 19, 524, 12, 506, 6, 484, 2, 468, 0, 451, 1, 443, 2, 429, 8, 414,
            16, 400, 25, 384, 38, 370, 52, 360, 63, 354, 72, 353, 75, 351, 82, 351, 88, 353, 99, 355, 107,
            364, 124, 368, 134, 371, 147, 372, 159, 369, 166, 360, 177, 360, 182, 362, 189, 361, 193, 360,
            196, 351, 204, 347, 210, 342, 224, 342, 234, 343, 240, 346, 244, 351, 247, 368, 251, 375, 256,
            378, 259, 382, 264, 385, 273, 385, 278, 383, 284, 379, 289, 368, 300, 365, 304, 363, 309, 362,
            316, 362, 329, 366, 357, 366, 406, 367, 416, 369, 422, 373, 430, 376, 434, 376, 440, 367, 446,
            349, 455, 315, 467, 266, 482, 199, 500, 125, 518, 0, 546, 33, 540, 35, 539, 229, 500, 443, 454,
            493, 442, 543, 430, 564, 423, 572, 418, 579, 406, 584, 391, 586, 377, 586, 368, 586, 360, 579,
            338, 556, 289, 550, 272, 545, 258, 544, 252, 544, 243, 546, 233, 551, 221, 558, 210, 578, 186,
            585, 176, 590, 166, 593, 155, 596, 140, 598, 122, 598, 92, 596, 80, 593, 66, 588, 54
        };
        private static readonly float[] NoMansLandOutline =
        {
            562, 92, 546, 80, 530, 68, 513, 58, 494, 48, 468, 35, 434, 21, 414, 14, 379, 5, 356, 1, 340, 0,
            322, 0, 308, 3, 298, 6, 288, 12, 277, 18, 266, 26, 246, 46, 237, 56, 224, 73, 213, 90, 199, 116,
            194, 128, 187, 149, 184, 161, 184, 171, 185, 180, 187, 189, 195, 208, 206, 228, 228, 267, 238,
            286, 240, 296, 242, 305, 242, 318, 244, 328, 254, 350, 256, 357, 256, 369, 256, 374, 252, 386,
            241, 413, 236, 435, 234, 463, 234, 476, 236, 489, 240, 514, 247, 543, 254, 567, 261, 587, 269,
            606, 275, 618, 284, 632, 290, 638, 296, 643, 296, 646, 289, 651, 274, 659, 236, 674, 235, 676,
            211, 685, 122, 716, 48, 739, 0, 754, 29, 749, 32, 748, 302, 696, 308, 695, 324, 692, 326, 691,
            457, 665, 462, 663, 467, 660, 471, 656, 478, 646, 483, 640, 493, 631, 503, 625, 508, 624, 517,
            623, 556, 624, 569, 622, 580, 619, 587, 616, 592, 612, 596, 607, 609, 588, 617, 573, 624, 556,
            630, 537, 634, 515, 637, 493, 637, 470, 636, 454, 632, 429, 612, 336, 607, 300, 606, 281, 606,
            199, 605, 179, 602, 157, 596, 136, 590, 124, 584, 114, 574, 103
        };
        private static readonly float[] RiversideOutline =
        {
            75, 1, 65, 8, 49, 23, 37, 37, 23, 56, 12, 72, 4, 88, 0, 101, 0, 106, 4, 111, 14, 115, 22, 117, 26,
            116, 29, 118, 29, 118, 37, 120, 42, 119, 44, 121, 49, 122, 52, 122, 61, 125, 62, 124, 60, 120, 60,
            118, 62, 114, 64, 114, 72, 127, 79, 134, 82, 140, 86, 146, 89, 155, 91, 162, 92, 164, 95, 165, 98,
            173, 98, 175, 96, 178, 96, 179, 106, 187, 108, 187, 112, 198, 117, 205, 120, 214, 121, 217, 124,
            234, 127, 236, 131, 243, 142, 253, 144, 258, 146, 264, 150, 286, 150, 305, 148, 314, 144, 318,
            138, 324, 136, 327, 136, 332, 136, 343, 142, 362, 147, 377, 156, 393, 173, 417, 182, 429, 192,
            438, 203, 447, 210, 454, 214, 457, 222, 457, 226, 456, 259, 446, 264, 443, 265, 440, 266, 438,
            268, 438, 269, 439, 270, 438, 272, 432, 271, 425, 266, 416, 246, 391, 242, 383, 236, 369, 232,
            365, 232, 362, 230, 362, 228, 359, 228, 357, 229, 356, 228, 348, 226, 346, 222, 347, 221, 346,
            222, 344, 225, 343, 222, 332, 223, 330, 222, 325, 220, 324, 219, 320, 220, 317, 218, 310, 217,
            308, 217, 303, 215, 288, 214, 287, 214, 278, 214, 275, 212, 274, 212, 255, 210, 252, 210, 244,
            208, 236, 206, 234, 205, 226, 198, 228, 197, 224, 197, 222, 204, 220, 204, 219, 204, 213, 204,
            209, 204, 198, 203, 197, 204, 188, 202, 179, 198, 163, 193, 153, 188, 150, 184, 150, 183, 149,
            178, 146, 176, 143, 172, 128, 170, 98, 164, 65, 163, 64, 159, 62, 159, 57, 156, 54, 136, 50, 127,
            46, 119, 43, 115, 40, 106, 35, 104, 32, 101, 29, 100, 27, 96, 21, 93, 18, 92, 12, 87, 4, 84, 1,
            82, 0
        };

        private static void OutlineTests()
        {
            List<Vector2> Of(params float[] xy)
            {
                var points = new List<Vector2>();
                for (int i = 0; i < xy.Length; i += 2) points.Add(new Vector2(xy[i], xy[i + 1]));
                points.Add(points[0]);
                return points;
            }
            Vector2 Size(IReadOnlyList<Vector2> points)
            {
                Vector2 min = points[0], max = points[0];
                foreach (Vector2 p in points) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
                return max - min;
            }
            List<Vector2> detour = Of(DetourOutline), noMans = Of(NoMansLandOutline), river = Of(RiversideOutline);
            IReadOnlyList<Vector2> cut = HoleOutline.WithoutTails(detour, null);
            Vector2 size = Size(cut);
            Check(Near(size.x, 256f, 4f) && Near(size.y, 472f, 6f), $"outline: Detour loses its tail ({size.x:0} x {size.y:0} m)");
            Check(cut[0] == cut[cut.Count - 1], "outline: still closed");
            size = Size(HoleOutline.WithoutTails(noMans, null));
            Check(Near(size.x, 479f, 6f) && Near(size.y, 723f, 6f), $"outline: No Man's Land loses its tail ({size.x:0} x {size.y:0} m)");
            Check(ReferenceEquals(HoleOutline.WithoutTails(river, null), river), "outline: a winding hole is left as it is");
            detour.Reverse();
            size = Size(HoleOutline.WithoutTails(detour, null));
            Check(Near(size.x, 256f, 4f) && Near(size.y, 472f, 6f), "outline: the same whichever way round it goes");
            var tip = new List<Vector2> { new Vector2(150f, 514f) };
            Check(HoleOutline.Inside(tip[0], detour) && !HoleOutline.Inside(tip[0], HoleOutline.WithoutTails(detour, null)) && HoleOutline.Inside(tip[0], HoleOutline.WithoutTails(detour, tip)), "outline: never cut so that the tee is left out");

            // A narrow lane between two wide ends is part of the hole, and one that shrinks nothing isn't worth a cut.
            List<Vector2> lane = Of(0, 0, 100, 0, 100, 45, 300, 45, 300, 0, 400, 0, 400, 100, 300, 100, 300, 55, 100, 55, 100, 100, 0, 100);
            Check(ReferenceEquals(HoleOutline.WithoutTails(lane, null), lane), "outline: a narrow lane to another part is left");
            List<Vector2> arm = Of(0, 0, 200, 0, 200, 200, 110, 200, 110, 100, 10, 100, 10, 190, 0, 190);
            Check(ReferenceEquals(HoleOutline.WithoutTails(arm, null), arm), "outline: a tail that takes up no more room is left");
            Check(HoleOutline.WithoutTails(new List<Vector2> { Vector2.zero }, null).Count == 1 && HoleOutline.WithoutTails(new List<Vector2>(), null).Count == 0, "outline: nothing to work with");
        }
    }
}
