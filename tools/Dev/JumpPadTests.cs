using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>Jump pads: where they are and which way they launch you.</summary>
    internal static partial class Tests
    {
        private static void JumpPadTests()
        {
            // The game launches along the pad's forward, tilted up by the pitch about its right axis.
            JumpPadInfo east = JumpPadInfo.From(new Vector3(1f, 0f, 0f), 45f);
            Check(Near(east.YawDeg, 90f) && !east.Vertical, $"a pad facing east launches east ({east.YawDeg:0})");
            JumpPadInfo up = JumpPadInfo.From(new Vector3(0f, 0f, 1f), 88f);
            Check(up.Vertical, "a pad pitched near 90 degrees launches straight up");
            JumpPadInfo tilted = JumpPadInfo.From(new Vector3(0.6f, 0.8f, 0f), 30f);
            Check(Near(tilted.YawDeg, 90f) && !tilted.Vertical, "a tilted pad's direction is its forward on the ground");

            var all = new PlaceOptions { ShowJumpPads = true };
            var pads = new List<PlaceSnapshot>
            {
                new PlaceSnapshot { Kind = PlaceKind.JumpPad, Pos = new Vector3(5f, 0f, 10f), YawDeg = 30f },
                new PlaceSnapshot { Kind = PlaceKind.JumpPad, Pos = new Vector3(-5f, 0f, 10f), Vertical = true },
            };
            var state = new ViewState();
            ViewInputs inputs = BaseInputs(); // the map turns with a camera at yaw 30
            ViewModel.Build(inputs, state, s => ViewModel.AddPlaces(s, pads, all));
            MarkerState pad = Find(state, MarkerKind.JumpPad);
            Check(CountKind(state, MarkerKind.JumpPad) == 1 && Mathf.Abs(Mathf.DeltaAngle(pad.RotationDeg, 0f)) < 0.01f,
                "a pad launching the way the camera looks points up the map");
            Check(CountKind(state, MarkerKind.JumpPadUp) == 1, "a straight-up pad has its own marker");

            inputs.RotateWithCamera = false;
            ViewModel.Build(inputs, state, s => ViewModel.AddPlaces(s, pads, all));
            Check(Mathf.Abs(Mathf.DeltaAngle(Find(state, MarkerKind.JumpPad).RotationDeg, -30f)) < 0.01f,
                "on a north-up map it points 30 degrees right of north");

            ViewModel.Build(inputs, state, s => ViewModel.AddPlaces(s, pads, new PlaceOptions { ShowItemBoxes = true, ShowCheckpoints = true }));
            Check(CountKind(state, MarkerKind.JumpPad) == 0 && CountKind(state, MarkerKind.JumpPadUp) == 0, "with ShowJumpPads off, none show");
        }
    }
}
