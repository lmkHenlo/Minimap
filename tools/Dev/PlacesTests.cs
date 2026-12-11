using System.Collections.Generic;
using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>Item boxes and checkpoints on the map.</summary>
    internal static partial class Tests
    {
        private static void PlacesTests()
        {
            var all = new PlaceOptions { ShowItemBoxes = true, ShowCheckpoints = true };
            var places = new List<PlaceSnapshot>
            {
                new PlaceSnapshot { Kind = PlaceKind.ItemBox, Pos = new Vector3(10f, 0f, 20f), Variant = 1, Ready = true, Fill = 1f },
                new PlaceSnapshot { Kind = PlaceKind.ItemBox, Pos = new Vector3(-10f, 0f, 20f), Ready = false, Fill = 0.2f },
                new PlaceSnapshot { Kind = PlaceKind.ItemBox, Pos = new Vector3(5000f, 0f, 0f), Ready = true },
                new PlaceSnapshot { Kind = PlaceKind.Checkpoint, Pos = new Vector3(0f, 0f, 30f), Active = true },
                new PlaceSnapshot { Kind = PlaceKind.Checkpoint, Pos = new Vector3(0f, 0f, -30f) },
            };

            var state = new ViewState();
            ViewModel.Build(BaseInputs(), state, s => ViewModel.AddPlaces(s, places, all));
            MarkerState box = Find(state, MarkerKind.ItemBox);
            Vector2 expected = state.Frame.WorldToMap(new Vector2(10f, 20f));
            Check(CountKind(state, MarkerKind.ItemBox) == 2, $"item boxes on the map show; one far off it doesn't ({CountKind(state, MarkerKind.ItemBox)})");
            Check((box.MapPos - expected).magnitude < 0.01f && box.Variant == 1 && box.Alpha >= 0.99f, "a ready box sits where it is, with its type, fully visible");
            bool takenDim = false;
            for (int i = 0; i < state.MarkerCount; i++)
                if (state.Markers[i].Kind == MarkerKind.ItemBox && state.Markers[i].Alpha < 0.6f)
                    takenDim = true;
            Check(takenDim, "a taken box (refilling) is dimmed");
            Check(CountKind(state, MarkerKind.CheckpointActive) == 1 && CountKind(state, MarkerKind.Checkpoint) == 1,
                "your checkpoint is marked apart from the others");

            int firstPlace = -1, arrow = -1;
            for (int i = 0; i < state.MarkerCount; i++)
            {
                if (firstPlace < 0 && (state.Markers[i].Kind == MarkerKind.ItemBox || state.Markers[i].Kind == MarkerKind.Checkpoint))
                    firstPlace = i;
                if (state.Markers[i].Kind == MarkerKind.LocalArrow)
                    arrow = i;
            }
            Check(firstPlace >= 0 && firstPlace < arrow && firstPlace < IndexOf(state, MarkerKind.Flag), "boxes and checkpoints are drawn under the flag and you");

            ViewModel.Build(BaseInputs(), state, s => ViewModel.AddPlaces(s, places, new PlaceOptions()));
            Check(CountKind(state, MarkerKind.ItemBox) == 0 && CountKind(state, MarkerKind.Checkpoint) == 0 && CountKind(state, MarkerKind.CheckpointActive) == 0,
                "with both settings off, none show");

            // Hundreds of boxes in view never push out the flag or you.
            var crowd = new List<PlaceSnapshot>();
            for (int i = 0; i < 400; i++)
                crowd.Add(new PlaceSnapshot { Kind = PlaceKind.ItemBox, Pos = new Vector3(i % 20 - 10f, 0f, i / 20 - 10f), Ready = true });
            ViewModel.Build(BaseInputs(), state, s => ViewModel.AddPlaces(s, crowd, all));
            Check(CountKind(state, MarkerKind.Flag) == 1 && CountKind(state, MarkerKind.LocalArrow) == 1, "a crowd of boxes leaves room for the flag and you");
        }

        private static int IndexOf(ViewState s, MarkerKind kind)
        {
            for (int i = 0; i < s.MarkerCount; i++)
                if (s.Markers[i].Kind == kind) return i;
            return -1;
        }
    }
}
