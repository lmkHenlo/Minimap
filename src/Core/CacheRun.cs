using System;
using System.Globalization;

namespace Minimap
{
    /// <summary>Where a run through every hole is (see <see cref="CacheRun"/>).</summary>
    internal enum CacheState { Off, Waiting, Countdown, Going, Returning }

    /// <summary>What the game is asked to do next.</summary>
    internal enum CacheAction { None, Start, NextHole, EndCourse }

    /// <summary>What <see cref="CacheRun"/> goes by, read once a frame.</summary>
    internal struct CacheFacts
    {
        /// <summary>The setting is on.</summary>
        internal bool Wanted;
        internal bool Hosting;
        /// <summary>Nobody else is connected.</summary>
        internal bool Alone;
        internal bool OnRange;
        /// <summary>The game is loading a level.</summary>
        internal bool Changing;
        internal bool Paused;
        internal bool StopPressed;
        /// <summary>The hole's place in the course, or -1.</summary>
        internal int Hole;
        /// <summary>The game has begun the hole: its fly-over shows. Its map is made from then on, and the rest of the 10
        /// seconds is nothing to wait for.</summary>
        internal bool Begun;
        /// <summary>Everything kept of this hole is on disk.</summary>
        internal bool Saved;
        /// <summary>Seconds.</summary>
        internal float Now;
    }

    /// <summary>
    /// The run that saves every hole's map ahead of time: from the driving range, alone in a lobby you host, through the
    /// holes one by one, moving on as each is saved, and back. Decides only; <see cref="HoleCaching"/> reads the game and
    /// does what it says. Never acts with anyone else in the lobby, except to bring everyone back to the range.
    /// </summary>
    internal sealed class CacheRun
    {
        internal const float CountdownSeconds = 10f;
        /// <summary>How long a level may take to load, and a hole to be saved, before something is wrong.</summary>
        internal const float LoadSeconds = 60f, HoleSeconds = 180f;
        /// <summary>This many holes in a row that could not be saved end the run.</summary>
        internal const int MissesToStop = 3;

        private float _until, _asked, _since, _started;
        /// <summary>The hole being saved, and the last one done with (-1: none yet).</summary>
        private int _hole = -1, _handled = -1;
        private int _missesInRow;
        /// <summary>Asked to stop while the game can't be told to yet.</summary>
        private string _stopping;

        internal CacheState State { get; private set; }
        /// <summary>Holes in this run, those saved in it, and those given up on.</summary>
        internal int Total { get; private set; }
        internal int Saved { get; private set; }
        internal int Missed { get; private set; }
        /// <summary>How the last run ended, for the player; null until one has.</summary>
        internal string Ending { get; private set; }

        internal CacheAction Tick(in CacheFacts f)
        {
            switch (State)
            {
                case CacheState.Off:
                    if (f.Wanted)
                    {
                        Ending = null;
                        State = CacheState.Waiting;
                    }
                    return CacheAction.None;
                case CacheState.Waiting:
                    if (!f.Wanted)
                        return Finish("Saving every hole was cancelled.");
                    if (Ready(f))
                    {
                        State = CacheState.Countdown;
                        _until = f.Now + CountdownSeconds;
                    }
                    return CacheAction.None;
                case CacheState.Countdown:
                    if (!f.Wanted || f.StopPressed)
                        return Finish("Saving every hole was cancelled.");
                    if (!Ready(f))
                    {
                        State = CacheState.Waiting;
                        return CacheAction.None;
                    }
                    if (f.Paused)
                        _until = f.Now + CountdownSeconds; // starts once the menu is closed
                    return f.Now >= _until ? CacheAction.Start : CacheAction.None;
                case CacheState.Going:
                    return Go(f);
                default:
                    if (!f.Hosting || (f.OnRange && !f.Changing) || f.Now - _asked > LoadSeconds)
                        return Finish(_stopping);
                    return CacheAction.None;
            }
        }

        private static bool Ready(in CacheFacts f) => f.Hosting && f.Alone && f.OnRange && !f.Changing;

        /// <summary>After <see cref="CacheAction.Start"/>: how many holes the course has (0: nothing to do).</summary>
        internal void Began(int holes, float now)
        {
            Total = holes;
            Saved = Missed = _missesInRow = 0;
            _hole = _handled = -1;
            _stopping = null;
            _asked = _started = now;
            if (holes <= 0)
                Finish("Every hole's map is saved already.");
            else
                State = CacheState.Going;
        }

        private CacheAction Go(in CacheFacts f)
        {
            if (!f.Hosting)
                return Finish($"Saving every hole stopped: you left the lobby. {Tally()}");
            if (f.StopPressed || !f.Wanted)
                _stopping ??= $"Saving every hole stopped. {Tally()}";
            else if (!f.Alone)
                _stopping ??= $"Saving every hole stopped: someone joined the lobby (an invite-only lobby avoids that). {Tally()}";
            if (f.Changing)
                return CacheAction.None;
            if (f.OnRange)
            {
                if (_hole >= 0)
                    return Finish(_stopping ?? $"Saving every hole stopped: you went back to the driving range. {Tally()}");
                return f.Now - _asked > LoadSeconds ? Finish("Saving every hole stopped: the first hole didn't load.") : CacheAction.None;
            }
            if (f.Hole < 0 || f.Hole == _handled)
            {
                // The next hole was asked for: nothing else may be until it is there.
                if (f.Now - _asked <= LoadSeconds)
                    return CacheAction.None;
                return Leave(_stopping ?? $"Saving every hole stopped: the next hole didn't load. {Tally()}", f.Now);
            }
            if (f.Hole != _hole)
            {
                _hole = f.Hole;
                _since = f.Now;
            }
            if (_stopping != null)
                return Leave(_stopping, f.Now);
            if (f.Paused)
                return CacheAction.None; // the menu is open: leave the hole to the player
            bool late = f.Now - _since > HoleSeconds;
            if (!late && !(f.Saved && f.Begun))
                return CacheAction.None;
            if (f.Saved)
            {
                Saved++;
                _missesInRow = 0;
            }
            else
            {
                Missed++;
                if (++_missesInRow >= MissesToStop)
                    return Leave($"Saving every hole stopped: {MissesToStop} holes in a row could not be saved. {Tally()}", f.Now);
            }
            _handled = f.Hole;
            if (f.Hole + 1 >= Total)
                return Leave($"Done. {Tally()}", f.Now);
            _asked = f.Now;
            return CacheAction.NextHole;
        }

        private CacheAction Leave(string ending, float now)
        {
            _stopping = ending;
            _asked = now;
            State = CacheState.Returning;
            return CacheAction.EndCourse;
        }

        private CacheAction Finish(string ending)
        {
            Ending = ending;
            State = CacheState.Off;
            return CacheAction.None;
        }

        /// <summary>Ends it at once, wherever it is (a step failed).</summary>
        internal void Abandon(string why) => Finish(why);

        private string Tally() =>
            Missed == 0 ? $"{Count(Saved)} saved." : $"{Count(Saved)} saved, {Missed} could not be.";

        private static string Count(int holes) => holes == 1 ? "1 hole" : $"{holes} holes";

        /// <summary>What the player is told now, or null.</summary>
        internal string Notice(string holeName, float now)
        {
            switch (State)
            {
                case CacheState.Waiting:
                    return "To save every hole's map, host an invite-only lobby by yourself and stay on the driving range.";
                case CacheState.Countdown:
                    return $"Going through every hole to save its map, starting in {Math.Max(0, (int)Math.Ceiling(_until - now))}. Backspace cancels.";
                case CacheState.Going:
                    int done = Saved + Missed;
                    string left = done == 0 ? "" : TimeLeft((now - _started) / done * (Total - done));
                    return $"Saving hole maps: {Math.Min(done + 1, Total)} of {Total}{(string.IsNullOrEmpty(holeName) ? "" : $" ({holeName})")}.{left} Backspace stops.";
                case CacheState.Returning:
                    return "Going back to the driving range.";
                default:
                    return null;
            }
        }

        private static string TimeLeft(float seconds)
        {
            int minutes = (int)Math.Ceiling(seconds / 60f);
            return minutes <= 1 ? " About a minute left." : string.Format(CultureInfo.InvariantCulture, " About {0} minutes left.", minutes);
        }
    }
}
