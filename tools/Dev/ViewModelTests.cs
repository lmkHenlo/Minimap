using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>What the minimap shows for a given game state, before any UI exists.</summary>
    internal static partial class Tests
    {
        private static ViewInputs BaseInputs() => new ViewInputs
        {
            HasLocal = true,
            IsSpectating = false,
            LocalPos = new Vector3(0f, 0f, 0f),
            CameraYawDeg = 30f,
            RotateWithCamera = true,
            HasCup = true,
            Cup = new Vector3(0f, 0f, 40f),
            Tee = new Vector3(0f, 0f, -20f),
            OwnBall = new Vector3(5f, 0f, 5f),
            BallMoving = false,
            SizePx = new Vector2(320f, 240f),
            MetresAcross = 160f,
            OffsetFraction = 0.2f,
            EdgePointers = true,
            ShowOwnBall = true,
        };

        private static int CountKind(ViewState s, MarkerKind kind)
        {
            int n = 0;
            for (int i = 0; i < s.MarkerCount; i++)
                if (s.Markers[i].Kind == kind) n++;
            return n;
        }

        private static MarkerState Find(ViewState s, MarkerKind kind)
        {
            for (int i = 0; i < s.MarkerCount; i++)
                if (s.Markers[i].Kind == kind) return s.Markers[i];
            return default;
        }

        private static void ViewModelTests()
        {
            var state = new ViewState();

            // ViewModelHidesWhenNoLocalPlayer (Review Focus 2)
            ViewInputs none = BaseInputs();
            none.HasLocal = false;
            ViewModel.Build(none, state);
            Check(!state.Visible && state.MarkerCount == 0, "no local player: hidden, no markers");

            ViewInputs spectating = BaseInputs();
            spectating.IsSpectating = true;
            ViewModel.Build(spectating, state);
            Check(state.Visible && CountKind(state, MarkerKind.LocalArrow) == 0, "spectating: visible, no local arrow");
            Check(CountKind(state, MarkerKind.Flag) == 1, "spectating still shows the flag");

            // ViewModelNoBallNoBallMarker (Review Focus 2)
            ViewInputs noBall = BaseInputs();
            noBall.OwnBall = null;
            ViewModel.Build(noBall, state);
            Check(state.Visible && CountKind(state, MarkerKind.OwnBall) == 0, "no own ball: no ball marker");
            ViewInputs hiddenBall = BaseInputs();
            hiddenBall.ShowOwnBall = false;
            ViewModel.Build(hiddenBall, state);
            Check(CountKind(state, MarkerKind.OwnBall) == 0, "own ball switched off: no ball marker");

            // LocalArrowPointsUpWhenRotating
            bool alwaysUp = true;
            foreach (float yaw in new[] { 0f, 45f, 170f, -90f, 359f })
            {
                ViewInputs rot = BaseInputs();
                rot.CameraYawDeg = yaw;
                ViewModel.Build(rot, state);
                if (!Near(Mathf.DeltaAngle(0f, Find(state, MarkerKind.LocalArrow).RotationDeg), 0f)) alwaysUp = false;
            }
            Check(alwaysUp, "rotating map: the local arrow always points up");
            ViewInputs northUp = BaseInputs();
            northUp.RotateWithCamera = false;
            northUp.CameraYawDeg = 70f;
            ViewModel.Build(northUp, state);
            Check(Near(Mathf.DeltaAngle(0f, Find(state, MarkerKind.LocalArrow).RotationDeg), -70f), "north-up: the arrow turns with the camera");
            Check(Near(state.Frame.YawDeg, 0f), "north-up: the map is not rotated");

            // The flag ahead of the player is up the map when facing it.
            ViewInputs facingFlag = BaseInputs();
            facingFlag.CameraYawDeg = 0f;
            ViewModel.Build(facingFlag, state);
            MarkerState flag = Find(state, MarkerKind.Flag);
            Check(!flag.OnRim && Near(flag.MapPos.x, 0f) && flag.MapPos.y > 0f, $"a flag straight ahead is straight up ({flag.MapPos})");

            // FlagOffMapGoesToRim
            ViewInputs far = BaseInputs();
            far.Cup = new Vector3(2000f, 0f, 0f);
            ViewModel.Build(far, state);
            MarkerState farFlag = Find(state, MarkerKind.Flag);
            Check(farFlag.OnRim && Mathf.Abs(farFlag.MapPos.x) <= 160f && Mathf.Abs(farFlag.MapPos.y) <= 120f, $"a flag 2 km away sits on the rim ({farFlag.MapPos})");
            far.EdgePointers = false;
            ViewModel.Build(far, state);
            Check(CountKind(state, MarkerKind.Flag) == 0, "without edge pointers an off-map flag is not shown");
            ViewInputs farTee = BaseInputs();
            farTee.Tee = new Vector3(0f, 0f, -3000f);
            ViewModel.Build(farTee, state);
            Check(CountKind(state, MarkerKind.Tee) == 0, "an off-map tee is not pinned to the rim");

            // DrawOrderLocalLast
            ViewModel.Build(BaseInputs(), state);
            Check(state.MarkerCount > 1 && state.Markers[state.MarkerCount - 1].Kind == MarkerKind.LocalArrow, "the local arrow is drawn last");
            Check(state.Markers[0].Kind == MarkerKind.Tee, "the tee is drawn first");

            // SmoothYaw takes the short way round and converges.
            float y = 350f;
            for (int i = 0; i < 60; i++) y = ViewModel.SmoothYaw(y, 10f, 1f / 60f);
            Check(Near(Mathf.DeltaAngle(y, 10f), 0f, 0.05f), $"yaw smoothing converges across 0/360 ({y})");
            Check(Mathf.Abs(Mathf.DeltaAngle(ViewModel.SmoothYaw(350f, 10f, 1f / 60f), 350f)) < 5f, "and moves only part of the way in one frame");
        }
    }
}
