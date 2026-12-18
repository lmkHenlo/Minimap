using UnityEngine;

namespace Minimap.Dev
{
    /// <summary>Other players: smoothing, snapping, leaving and rejoining, and how they appear on the map.</summary>
    internal static partial class Tests
    {
        private static PlayerSnapshot Snap(int id, Vector3 pos, int instance = 1, Team team = Team.None) =>
            new PlayerSnapshot { Id = id, InstanceId = instance, Pos = pos, YawDeg = 0f, Team = team, Visible = true };

        private static int IndexOf(PlayerTable t, int id)
        {
            for (int i = 0; i < t.Count; i++)
                if (t[i].Snapshot.Id == id) return i;
            return -1;
        }

        private static void PlayerTableTests()
        {
            const float dt = 1f / 60f;

            // PrunesLeavers
            var table = new PlayerTable();
            var frame = new PlayerSnapshot[32];
            frame[0] = Snap(1, Vector3.zero);
            frame[1] = Snap(2, Vector3.one);
            table.Update(frame, 2, dt);
            Check(table.Count == 2, "two players tracked");
            frame[0] = Snap(2, Vector3.one);
            table.Update(frame, 1, dt);
            Check(table.Count == 1 && IndexOf(table, 1) < 0 && IndexOf(table, 2) >= 0, "a player who left is gone the same frame");

            // SmoothingConverges
            table = new PlayerTable();
            frame[0] = Snap(3, Vector3.zero);
            table.Update(frame, 1, dt);
            frame[0] = Snap(3, new Vector3(1f, 0f, 0f));
            table.Update(frame, 1, dt);
            float afterOne = table[IndexOf(table, 3)].SmoothPos.x;
            Check(afterOne > 0f && afterOne < 0.15f, $"a 1 m step moves under 15 cm in one frame ({afterOne:0.000})");
            for (int i = 0; i < 59; i++) table.Update(frame, 1, dt);
            float afterSecond = table[IndexOf(table, 3)].SmoothPos.x;
            Check(Mathf.Abs(afterSecond - 1f) < 0.01f, $"and is within 1 cm after a second ({afterSecond:0.0000})");

            // TeleportSnaps (Review Focus 5)
            frame[0] = Snap(3, new Vector3(21f, 0f, 0f));
            table.Update(frame, 1, dt);
            Check(Near(table[IndexOf(table, 3)].SmoothPos.x, 21f), "a 20 m jump (respawn) is taken at once");

            // ReusedIdSnapsNotGlides (Review Focus 5)
            frame[0] = Snap(7, Vector3.zero, instance: 100);
            table.Update(frame, 1, dt);
            frame[0] = Snap(7, new Vector3(40f, 0f, 0f), instance: 200);
            table.Update(frame, 1, dt);
            Check(Near(table[IndexOf(table, 7)].SmoothPos.x, 40f), "a new player reusing an id appears where they are");
            frame[0] = Snap(7, new Vector3(45f, 0f, 0f), instance: 300);
            table.Update(frame, 1, dt);
            Check(Near(table[IndexOf(table, 7)].SmoothPos.x, 45f), "even when only 5 m away from the old one");

            // NoGrowthInSteadyState
            table = new PlayerTable();
            int capacity = table.Capacity;
            for (int n = 0; n < 100; n++)
            {
                for (int p = 0; p < 12; p++) frame[p] = Snap(p, new Vector3(p, 0f, n * 0.1f));
                table.Update(frame, 12, dt);
            }
            Check(table.Count == 12 && table.Capacity == capacity, "12 players for 100 frames: no new storage");
            for (int p = 0; p < 32; p++) frame[p] = Snap(100 + p, Vector3.zero);
            var big = new PlayerSnapshot[40];
            for (int p = 0; p < 40; p++) big[p] = Snap(200 + p, Vector3.zero);
            table.Update(big, 40, dt);
            Check(table.Count == 40, "more than 32 players still all tracked");

            OthersOnMapTests();
        }

        private static void OthersOnMapTests()
        {
            const float dt = 1f / 60f;
            var table = new PlayerTable();
            var frame = new PlayerSnapshot[8];
            frame[0] = Snap(1, new Vector3(0f, 0f, 20f), team: Team.Red);   // teammate, ahead
            frame[1] = Snap(2, new Vector3(10f, 0f, 0f), team: Team.Blue);  // opponent, near
            frame[2] = Snap(3, new Vector3(0f, 0f, 300f), team: Team.Blue); // opponent, far (off map)
            frame[2].HasBall = true;
            frame[2].Ball = new Vector3(5f, 0f, 5f);
            table.Update(frame, 3, dt);

            var options = new OthersOptions { LocalTeam = Team.Red, ShowOthers = true, TeammatesOnly = false, ShowOtherBalls = false, EdgePointers = true };
            var state = new ViewState();
            ViewInputs inputs = BaseInputs();
            inputs.CameraYawDeg = 0f;
            inputs.OwnBall = null;
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, table, options, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.Teammate) == 1, "a teammate is shown");
            Check(CountKind(state, MarkerKind.Opponent) == 1, "the near opponent is shown; an off-map opponent is not pinned");
            Check(CountKind(state, MarkerKind.OtherBall) == 0, "other balls are off by default");
            Check(Find(state, MarkerKind.Teammate).TeamColour == (byte)Team.Red, "the teammate carries their team colour");

            options.ShowOtherBalls = true;
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, table, options, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.OtherBall) == 1, "other balls when switched on");

            options.TeammatesOnly = true;
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, table, options, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.Opponent) == 0 && CountKind(state, MarkerKind.Teammate) == 1, "teammates only hides opponents");

            options.ShowOthers = false;
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, table, options, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.Teammate) == 0 && CountKind(state, MarkerKind.Opponent) == 0, "other players switched off");

            // Alpha fades with distance; overlap shrinks opponents under a higher marker.
            Check(Near(ViewModel.OpponentAlpha(40f), 1f) && Near(ViewModel.OpponentAlpha(300f), 0.6f) && Near(ViewModel.OpponentAlpha(175f), 0.8f), "opponents fade to 0.6 over 50 to 300 m");
            var crowd = new PlayerTable();
            frame[0] = Snap(9, new Vector3(0f, 0f, 0.5f), team: Team.Blue);
            crowd.Update(frame, 1, dt);
            options = new OthersOptions { LocalTeam = Team.Red, ShowOthers = true, EdgePointers = true };
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, crowd, options, inputs.LocalPos));
            Check(Near(Find(state, MarkerKind.Opponent).Scale, 0.8f), "an opponent under the local arrow shrinks");

            // Hidden (respawning, spectating) players are not drawn.
            frame[0] = Snap(10, new Vector3(5f, 0f, 5f), team: Team.Blue);
            frame[0].Visible = false;
            var ghosts = new PlayerTable();
            ghosts.Update(frame, 1, dt);
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, ghosts, options, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.Opponent) == 0, "a hidden player is not drawn");

            // Smoke-bombed (invisible) opponents are never drawn; teammates still are; their balls keep the usual rules.
            frame[0] = Snap(11, new Vector3(5f, 0f, 5f), team: Team.Blue);
            frame[0].Invisible = true;
            frame[0].HasBall = true;
            frame[0].Ball = new Vector3(3f, 0f, 3f);
            frame[1] = Snap(12, new Vector3(-5f, 0f, 5f), team: Team.Red);
            frame[1].Invisible = true;
            var smoke = new PlayerTable();
            smoke.Update(frame, 2, dt);
            var all = new OthersOptions { LocalTeam = Team.Red, ShowOthers = true, ShowOtherBalls = true };
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, smoke, all, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.Opponent) == 0, "an invisible opponent is not drawn");
            Check(CountKind(state, MarkerKind.Teammate) == 1, "an invisible teammate is still drawn");
            Check(CountKind(state, MarkerKind.OtherBall) == 1, "an invisible player's ball still follows the other-balls setting");
            var teamOnly = new OthersOptions { LocalTeam = Team.Red, ShowOthers = true, TeammatesOnly = true };
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, smoke, teamOnly, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.Teammate) == 1, "an invisible teammate is drawn with teammates-only on");

            // Without teams (free for all) everyone is an opponent, so a smoke-bombed player stays hidden.
            frame[0] = Snap(13, new Vector3(5f, 0f, 5f), team: Team.None);
            frame[0].Invisible = true;
            var solo = new PlayerTable();
            solo.Update(frame, 1, dt);
            var noTeams = new OthersOptions { LocalTeam = Team.None, ShowOthers = true };
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, solo, noTeams, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.Opponent) == 0 && CountKind(state, MarkerKind.Teammate) == 0, "without teams an invisible player is not drawn");

            // Teammates-only applies in team matches only: without a team (free for all, or while spectating) everyone shows.
            frame[0] = Snap(14, new Vector3(5f, 0f, 5f), team: Team.None);
            frame[0].HasBall = true;
            frame[0].Ball = new Vector3(3f, 0f, 3f);
            var ffa = new PlayerTable();
            ffa.Update(frame, 1, dt);
            var ffaTeamOnly = new OthersOptions { LocalTeam = Team.None, ShowOthers = true, TeammatesOnly = true, ShowOtherBalls = true };
            ViewModel.Build(inputs, state, s => ViewModel.AddOthers(s, ffa, ffaTeamOnly, inputs.LocalPos));
            Check(CountKind(state, MarkerKind.Opponent) == 1 && CountKind(state, MarkerKind.OtherBall) == 1,
                  "teammates-only does nothing outside team matches: other players and balls still show");
        }
    }
}
