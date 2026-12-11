namespace HenlosMinimap.Dev
{
    /// <summary>The edit-mode outline: a rim only, never a film over the map.</summary>
    internal static partial class Tests
    {
        private static void SpriteShapeTests()
        {
            foreach (float radius in new[] { 3f, 16f })
            {
                float inside = Sprites.Coverage(32, 32, 64, radius, 3f);
                float rim = Sprites.Coverage(1, 32, 64, radius, 3f);
                float edgeInside = Sprites.Coverage(5, 32, 64, radius, 3f);
                Check(inside < 0.01f && edgeInside < 0.01f, $"radius {radius}: nothing inside the rim ({inside:0.00}, {edgeInside:0.00})");
                Check(rim > 0.99f, $"radius {radius}: the rim is solid ({rim:0.00})");
            }
            Check(Sprites.Coverage(0, 0, 64, 16f, 3f) < 0.01f, "outside a rounded corner: nothing");
            Check(Sprites.Coverage(32, 32, 64, 16f, 0f) > 0.99f, "a filled shape (no rim) is solid inside");
        }
    }
}
