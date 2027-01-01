using System;

namespace Minimap.Dev
{
    /// <summary>The unit tests: every area's method is called from <see cref="Run"/>.</summary>
    internal static partial class Tests
    {
        private static int _passed;
        private static int _failed;

        internal static int Run()
        {
            SettingsTests();
            MapViewTests();
            SceneImageTests();
            CarryOverTests();
            NoticeTests();
            CoreTests();
            MapRasterTests();
            MapCoverTests();
            SmoothMapTests();
            MapDetailTests();
            PinDistanceTests();
            TileTests();
            PauseAndWindTests();
            WaterPoolTests();
            SpriteShapeTests();
            IconTests();
            HudStyleTests();
            StagedApplyTests();
            HitchTests();
            BigArrayTests();
            GarbageTests();
            GroundReaderTests();
            ReadbackTests();
            SavedLavaTests();
            ShotDisplayTests();
            BakeThreadTests();
            PngLoadTests();
            RenderCacheTests();
            CacheRunTests();
            SampleFileTests();
            WaterStepTests();
            ShorelineTests();
            SpectateTests();
            TeamColourTests();
            CoverTests();
            FullMapTests();
            FullMapInputTests();
            FullMapZoomTests();
            UploadPlanTests();
            DefaultLayoutTests();
            PlacesTests();
            PlaceRegistryTests();
            JumpPadTests();
            MapBuilderTests();
            ViewModelTests();
            PlayerTableTests();
            RibbonTests();
            AimLineTests();
            FanTests();
            LayoutTests();
            ReviewFixTests();
            EditInputTests();
            TypingGateTests();
            FrameGateTests();
            GuardedStepTests();
            BakeFailureTests();
            BakeCoverTests();
            CoverLayersTests();
            CoverSamplerTests();
            CoverFilterTests();
            SaveFileTests();
            LevelSlotsTests();
            BadHeightTests();
            TileGateTests();
            SceneRenderTests();
            ComposeJobTests();
            FinalFixTests();
            AuditFixTests();
            RoofTests();
            OutlineTests();
            MovingLavaTests();

            Console.WriteLine($"{_passed} passed, {_failed} failed");
            return _failed == 0 ? 0 : 1;
        }

        internal static void Check(bool ok, string what)
        {
            if (ok)
            {
                _passed++;
                return;
            }
            _failed++;
            Console.WriteLine("FAIL: " + what);
        }

        internal static bool Near(float a, float b, float tolerance = 1e-3f) => Math.Abs(a - b) <= tolerance;
    }
}
