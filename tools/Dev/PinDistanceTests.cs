using UnityEngine;

namespace HenlosMinimap.Dev
{
    /// <summary>The PIN distance is measured from where the map is centred: you, or the player you spectate.</summary>
    internal static partial class Tests
    {
        private static void PinDistanceTests()
        {
            ViewInputs playing = BaseInputs();
            playing.LocalPos = new Vector3(3f, 0f, 36f);
            var state = new ViewState();
            ViewModel.Build(playing, state);
            Check(Near(ViewModel.PinMetres(state, playing.Cup), 5f), "playing: the pin is measured from you");

            // After finishing, the game parks your own player far away and you spectate others. The view centres
            // on the spectator camera, so the pin must be measured from there, not from the parked player.
            ViewInputs spectating = BaseInputs();
            spectating.IsSpectating = true;
            spectating.LocalPos = new Vector3(-6f, 0f, 32f); // the spectator camera
            ViewModel.Build(spectating, state);
            Check(Near(ViewModel.PinMetres(state, spectating.Cup), 10f), "spectating: the pin is measured from the spectated view");
        }
    }
}
