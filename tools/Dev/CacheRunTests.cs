using System.Collections.Generic;
using System.IO;

namespace Minimap.Dev
{
    /// <summary>Going through every hole to save its map: what the game is asked, and when it is left alone.</summary>
    internal static partial class Tests
    {
        /// <summary>A pretend game that does what the run asks, a tenth of a second at a time.</summary>
        private sealed class PretendGame
        {
            internal readonly CacheRun Run = new CacheRun();
            internal readonly List<CacheAction> Asked = new List<CacheAction>();
            internal CacheFacts F = new CacheFacts { Wanted = true, Hosting = true, Alone = true, OnRange = true, Hole = -1 };
            internal int Holes = 3;
            /// <summary>Seconds a hole takes to be saved (by its place); too long for those that never are.</summary>
            internal System.Func<int, float> SaveTime = _ => 8f;
            /// <summary>Seconds from a level being there to the game beginning the hole.</summary>
            internal float BeginTime = 0.5f;
            /// <summary>How long the last hole was stayed on.</summary>
            internal float Stayed;
            private float _loadUntil = -1f, _holeSince;
            private int _next = -1;

            internal CacheAction Step()
            {
                F.Now += 0.1f;
                if (_loadUntil >= 0f)
                {
                    F.Changing = F.Now > _loadUntil - 1f; // the loading screen fades in first, with the old level still there
                    if (F.Now >= _loadUntil)
                    {
                        _loadUntil = -1f;
                        F.Changing = false;
                        F.Hole = _next;
                        F.OnRange = _next < 0;
                        _holeSince = F.Now;
                    }
                }
                F.Begun = !F.OnRange && F.Now - _holeSince > BeginTime;
                F.Saved = !F.OnRange && F.Now - _holeSince > SaveTime(F.Hole);
                CacheAction action = Run.Tick(F);
                if (action == CacheAction.None)
                    return action;
                Asked.Add(action);
                Stayed = F.Now - _holeSince;
                Check(_loadUntil < 0f, "caching: the game is never asked for a level while it loads another");
                if (action == CacheAction.Start)
                    Run.Began(Holes, F.Now);
                if (action != CacheAction.Start || Holes > 0)
                {
                    _next = action == CacheAction.EndCourse ? -1 : F.Hole + 1;
                    _loadUntil = F.Now + 1.6f;
                }
                return action;
            }

            internal void Play(float seconds, System.Func<bool> until = null)
            {
                for (float t = 0f; t < seconds && (until == null || !until()); t += 0.1f)
                {
                    Step();
                    if (Run.State == CacheState.Off && Run.Ending != null)
                    {
                        F.Wanted = false; // the setting turns itself off
                        return;
                    }
                }
            }

            internal string Order => string.Join(" ", Asked);
        }

        private static void CacheRunTests()
        {
            var game = new PretendGame();
            game.Play(9f);
            Check(game.Asked.Count == 0 && game.Run.State == CacheState.Countdown && game.Run.Notice(null, game.F.Now).Contains("Backspace cancels"), "caching: a countdown first");
            game.Play(200f);
            Check(game.Order == "Start NextHole NextHole EndCourse" && game.Run.Saved == 3 && game.Run.Ending == "Done. 3 holes saved.", $"caching: every hole once, then back to the range ({game.Order}; {game.Run.Ending})");
            game.Play(30f);
            Check(game.Asked.Count == 4 && game.Run.State == CacheState.Off && game.F.OnRange, "caching: and then it is over");

            // A hole is left as soon as it is saved, in the middle of its fly-over (10 s).
            game = new PretendGame { SaveTime = _ => 2f };
            game.Play(100f, () => game.Asked.Count == 2);
            Check(game.Stayed > 1.9f && game.Stayed < 2.4f, $"caching: on to the next hole as soon as one is saved ({game.Stayed:0.0} s)");
            game = new PretendGame { SaveTime = _ => 0f, BeginTime = 3f };
            game.Play(100f, () => game.Asked.Count == 2);
            Check(game.Stayed > 2.9f && game.Stayed < 3.4f, $"caching: but not before the game has begun the hole ({game.Stayed:0.0} s)");

            // Where it must not start.
            game = new PretendGame();
            game.F.Alone = false;
            game.Play(60f);
            Check(game.Asked.Count == 0 && game.Run.State == CacheState.Waiting, "caching: never with anyone else in the lobby");
            Check(game.Run.Notice(null, game.F.Now).Contains("invite-only"), $"caching: says how to keep others out ({game.Run.Notice(null, game.F.Now)})");
            game.F.Alone = true;
            game.F.Hosting = false;
            game.Play(60f);
            Check(game.Asked.Count == 0, "caching: nor in someone else's lobby or the menu");
            game.F.Hosting = true;
            game.Play(5f);
            game.F.Alone = false;
            game.Play(1f);
            game.F.Alone = true;
            game.Play(6f);
            Check(game.Asked.Count == 0, "caching: someone looking in starts the countdown over");
            game.F.Paused = true;
            game.Play(30f);
            Check(game.Asked.Count == 0 && game.Run.State == CacheState.Countdown, "caching: nor while the menu is open");
            game.F.StopPressed = true;
            game.Play(1f);
            Check(game.Asked.Count == 0 && game.Run.Ending.Contains("cancelled"), "caching: Backspace cancels the countdown");

            // Someone joins, a stop, or the menu, partway.
            game = new PretendGame();
            game.Play(100f, () => game.F.Hole == 1);
            game.F.Alone = false;
            game.Play(60f);
            Check(game.Order == "Start NextHole EndCourse" && game.Run.Ending.Contains("someone joined") && game.Run.Ending.Contains("invite-only") && game.Run.Ending.Contains("1 hole saved"), $"caching: someone joining brings everyone back ({game.Run.Ending})");
            foreach (string when in new[] { "fading", "loading" })
            {
                game = new PretendGame();
                game.Play(100f, () => game.Asked.Count == 2 && (when == "fading" || game.F.Changing));
                game.F.StopPressed = true;
                game.Step();
                game.F.StopPressed = false;
                game.Play(60f);
                Check(game.Order == "Start NextHole EndCourse" && game.F.OnRange, $"caching: Backspace while a hole is {when} ends it once that hole is there ({game.Order})");
            }
            game = new PretendGame();
            game.Play(100f, () => game.F.Hole == 0);
            game.F.Paused = true;
            game.Play(100f);
            Check(game.Order == "Start" && game.Run.State == CacheState.Going, "caching: the open menu holds it");
            game.F.OnRange = true;
            game.F.Hole = -1;
            game.Play(1f);
            Check(game.Order == "Start" && game.Run.Ending.Contains("went back"), "caching: going back by the menu ends it");
            game = new PretendGame();
            game.Play(100f, () => game.F.Hole == 0);
            game.F.Hosting = false;
            game.Play(1f);
            Check(game.Order == "Start" && game.Run.Ending.Contains("left the lobby"), "caching: so does leaving the lobby, and nothing more is asked");

            // Holes that can't be saved, and levels that don't load.
            game = new PretendGame { Holes = 4, SaveTime = h => h == 1 ? 1e9f : 8f };
            game.Play(1000f);
            Check(game.Run.Saved == 3 && game.Run.Missed == 1 && game.Run.Ending == "Done. 3 holes saved, 1 could not be.", $"caching: one hole that can't be saved is passed over ({game.Run.Ending})");
            game = new PretendGame { Holes = 9, SaveTime = _ => 1e9f };
            game.Play(3000f);
            Check(game.Asked.Count == 4 && game.Run.Ending.Contains("3 holes in a row"), "caching: three in a row end it");
            game = new PretendGame { Holes = 0 };
            game.Play(30f);
            Check(game.Order == "Start" && game.Run.State == CacheState.Off && game.Run.Ending.Contains("saved already"), "caching: nothing to do when all are saved");
            var stuck = new CacheRun();
            var f = new CacheFacts { Wanted = true, Hosting = true, Alone = true, OnRange = true, Hole = -1 };
            for (f.Now = 0f; f.Now < 11f; f.Now += 1f) stuck.Tick(f);
            stuck.Began(5, f.Now);
            for (; f.Now < 100f && stuck.State != CacheState.Off; f.Now += 1f)
                Check(stuck.Tick(f) == CacheAction.None, "caching: nothing is asked while the course starts");
            Check(stuck.State == CacheState.Off && stuck.Ending.Contains("didn't load"), "caching: a course that never starts is given up on");

            // What the player reads.
            game = new PretendGame { Holes = 40 };
            game.Play(1000f, () => game.F.Hole == 3);
            string notice = game.Run.Notice("Arena", game.F.Now);
            Check(notice.StartsWith("Saving hole maps: 4 of 40 (Arena).") && notice.Contains("minutes left") && notice.EndsWith("Backspace stops."), $"caching: progress ({notice})");

            // The list of saved holes.
            var index = new HoleIndex();
            Check(index.Add("1.5|a", "Arena#3", new HoleFiles("m.png", "m.samples", "r.png", "r_dry.png", "r_lava.png")) && !index.Add("1.5|a", "Arena#3", new HoleFiles("m.png", "m.samples", "r.png", "r_dry.png", "r_lava.png")), "saved holes: noted once");
            index.Add("1.5|a", "Odd\tname#4", new HoleFiles("n.png", null, null));
            HoleIndex read = HoleIndex.Read(index.Write() + "damaged line\n\t\t\n");
            var files = new HashSet<string> { Path.Combine("d", "m.png"), Path.Combine("d", "m.samples"), Path.Combine("r", "r.png"), Path.Combine("r", "r_dry.png"), Path.Combine("r", "r_lava.png"), Path.Combine("d", "n.png") };
            bool Saved(string look, string hole) => read.IsSaved(look, hole, "d", "r", files.Contains, false);
            Check(read.Count == 2 && Saved("1.5|a", "Arena#3") && Saved("1.5|a", "Odd\tname#4"), "saved holes: read back, damaged lines left out");
            Check(!Saved("1.6|a", "Arena#3") && !Saved("1.5|a", "Ruins#5"), "saved holes: only for the same game version and look");
            files.Remove(Path.Combine("r", "r_lava.png"));
            Check(!Saved("1.5|a", "Arena#3"), "saved holes: nor without its lava");
            files.Add(Path.Combine("r", "r_lava.png"));
            files.Remove(Path.Combine("r", "r.png"));
            Check(!Saved("1.5|a", "Arena#3"), "saved holes: not once one of its files is gone");
            Check(HoleIndex.Read(null).Count == 0, "saved holes: no list yet");
        }
    }
}
