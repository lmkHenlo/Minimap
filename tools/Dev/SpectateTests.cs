using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>Spectating: the map follows the player you watch, shows their ball, and never draws them twice.</summary>
    internal static partial class Tests
    {
        private static void SpectateTests()
        {
            var state = new ViewState();
            ViewInputs inputs = BaseInputs();
            inputs.IsSpectating = true;
            inputs.LocalPos = new Vector3(100f, 0f, 100f); // the spectator camera
            inputs.HasSpectated = true;
            inputs.SpectatedPos = new Vector3(10f, 2f, 20f);
            inputs.SpectatedYawDeg = 120f;
            inputs.SpectatedBall = new Vector3(14f, 0f, 30f);
            inputs.SpectatedBallMoving = true;
            ViewModel.Build(inputs, state);
            Check(Vector2.Distance(state.Frame.CentreWorld, new Vector2(10f, 20f)) < 0.001f, "the map centres on the watched player, not the camera");
            MarkerState arrow = Find(state, MarkerKind.LocalArrow);
            Check(CountKind(state, MarkerKind.LocalArrow) == 1 && (arrow.MapPos - state.Frame.WorldToMap(new Vector2(10f, 20f))).magnitude < 0.01f,
                  "the watched player is the arrow at the map's centre");
            Check(Mathf.Abs(Mathf.DeltaAngle(arrow.RotationDeg, ViewModel.HeadingRotation(120f, state.Frame.YawDeg))) < 0.01f,
                  "the arrow points the way they face");
            MarkerState ball = Find(state, MarkerKind.OwnBall);
            Check(CountKind(state, MarkerKind.OwnBall) == 1 && (ball.MapPos - state.Frame.WorldToMap(new Vector2(14f, 30f))).magnitude < 0.01f && ball.Moving,
                  "their ball is shown where it is (not yours), moving");
            Check(Mathf.Abs(ViewModel.PinMetres(state, inputs.Cup) - Vector2.Distance(new Vector2(10f, 20f), new Vector2(0f, 40f))) < 0.001f,
                  "PIN is measured from them");

            inputs.SpectatedBall = null;
            ViewModel.Build(inputs, state);
            Check(CountKind(state, MarkerKind.OwnBall) == 0, "no ball for them: no ball marker (your own isn't shown instead)");

            inputs.HasSpectated = false;
            ViewModel.Build(inputs, state);
            Check(Vector2.Distance(state.Frame.CentreWorld, new Vector2(100f, 100f)) < 0.001f && CountKind(state, MarkerKind.LocalArrow) == 0,
                  "watching no player (hole overview): centred on the camera, no arrow, as before");

            // Among the others, the watched player (and their ball) is left out: they're drawn as the arrow.
            const float dt = 1f / 60f;
            var frame = new PlayerSnapshot[2];
            frame[0] = Snap(21, new Vector3(10f, 2f, 20f), team: Team.Blue);
            frame[0].HasBall = true;
            frame[0].Ball = new Vector3(14f, 0f, 30f);
            frame[0].Invisible = true; // watching an invisible player still shows them, as the arrow
            frame[1] = Snap(22, new Vector3(12f, 0f, 18f), team: Team.Blue);
            frame[1].HasBall = true;
            frame[1].Ball = new Vector3(16f, 0f, 22f);
            var table = new PlayerTable();
            table.Update(frame, 2, dt);
            inputs.HasSpectated = true;
            inputs.SpectatedBall = new Vector3(14f, 0f, 30f);
            var options = new OthersOptions { LocalTeam = Team.Red, ShowOthers = true, ShowOtherBalls = true, SpectatedId = 21 };
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, table, options, inputs.SpectatedPos));
            Check(CountKind(state, MarkerKind.Opponent) == 1 && CountKind(state, MarkerKind.OtherBall) == 1,
                  $"the watched player and their ball aren't drawn again among the others ({CountKind(state, MarkerKind.Opponent)}, {CountKind(state, MarkerKind.OtherBall)})");
            Check(CountKind(state, MarkerKind.LocalArrow) == 1, "an invisible watched player is still shown, as the arrow");
        }
    }
}
