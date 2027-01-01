using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Saves every hole's map ahead of time when <see cref="Settings.CacheAllHoles"/> is on: plays the holes that aren't
    /// saved yet as one course, with the game's own host functions, and skips on from each as soon as it is saved
    /// (<see cref="CacheRun"/> decides when). The only part of the mod that makes the game do anything, and only alone in a
    /// lobby you host. No hole is finished, so nothing is scored or won.
    /// Also notes the holes saved in ordinary play, so a run skips them.
    /// </summary>
    internal static class HoleCaching
    {
        /// <summary>Milliseconds per frame for building a map while nobody is playing.</summary>
        private const float GoingBudgetMs = 25f;
        private const float CheckSeconds = 0.25f, NoticeSeconds = 15f;

        private static readonly CacheRun Run = new CacheRun();
        private static HoleIndex _index;
        private static MethodInfo _skip;
        private static bool _saved;
        private static int _savedGeneration = -1;
        private static float _nextCheck, _noticeUntil;
        private static CacheState _lastState;

        /// <summary>Going through the holes: only what is kept on disk is worth making.</summary>
        internal static bool Going => Run.State == CacheState.Going;

        /// <summary>Going through the holes as fast as can be; with LogTimings on they are made as in play instead, to see what that costs.</summary>
        internal static bool Hurrying => Going && !Hitches.Enabled;

        /// <summary>Milliseconds per frame for building a map.</summary>
        internal static float BudgetMs => Hurrying ? GoingBudgetMs : Settings.MapBudgetMs.Value;

        /// <summary>What to tell the player on screen now, or null.</summary>
        internal static string Notice { get; private set; }

        internal static void Tick()
        {
            float now = Time.unscaledTime;
            NoteSavedHole(now);
            if (Run.State == CacheState.Off && !Settings.CacheAllHoles.Value)
            {
                Notice = now < _noticeUntil ? Run.Ending : null;
                return;
            }
            if (!GameAccess.FeatureWorks(GameAccess.CacheRunFeature))
            {
                Settings.CacheAllHoles.Value = false;
                Plugin.Log.LogWarning("Every hole can't be saved ahead of time in this version of the game; each is still saved when you play it.");
                return;
            }
            CacheFacts facts = ReadGame();
            facts.Wanted = Settings.CacheAllHoles.Value;
            facts.StopPressed = Keys.Pressed("Backspace");
            facts.Saved = _saved && _savedGeneration == HoleContext.Generation && (!Hitches.Enabled || VisitReport.Written);
            facts.Now = now;
            switch (Run.Tick(facts))
            {
                case CacheAction.Start:
                    Run.Began(StartCourse(), now);
                    break;
                case CacheAction.NextHole:
                    SkipHole();
                    break;
                case CacheAction.EndCourse:
                    EndCourse();
                    break;
            }
            if (Run.State != _lastState)
            {
                _lastState = Run.State;
                _noticeUntil = now + NoticeSeconds;
                if (Run.State == CacheState.Waiting)
                    Plugin.Log.LogInfo("Saving every hole is on: it starts once you are hosting a lobby by yourself and on the driving range.");
                if (Run.State == CacheState.Countdown)
                    Plugin.Log.LogInfo($"Saving every hole starts in {CacheRun.CountdownSeconds:0} seconds; Backspace cancels.");
                if (Run.State == CacheState.Going)
                    Plugin.Log.LogInfo($"Saving hole maps: going through {Run.Total} holes.");
                if (Run.State == CacheState.Off)
                {
                    Settings.CacheAllHoles.Value = false;
                    Plugin.Log.LogInfo(Run.Ending);
                }
            }
            // Turned on somewhere it can't start yet: said once, not over whatever else you do meanwhile.
            Notice = Run.State == CacheState.Off ? Run.Ending
                   : Run.State == CacheState.Waiting && now > _noticeUntil ? null
                   : Run.Notice(HoleContext.SceneName, now);
        }

        /// <summary>The step failed: the run ends where it is.</summary>
        internal static void TurnOff()
        {
            Run.Abandon("Saving every hole stopped after an error.");
            Notice = null;
            Settings.CacheAllHoles.Value = false;
        }

        /// <summary>The saved maps were deleted, and the list with them.</summary>
        internal static void Forget()
        {
            _index = null;
            _saved = false;
        }

        /// <summary>Once a hole's files are all on disk, notes it in the list.</summary>
        private static void NoteSavedHole(float now)
        {
            int generation = HoleContext.Generation;
            if (_savedGeneration != generation)
            {
                _savedGeneration = generation;
                _saved = false;
            }
            if (_saved || now < _nextCheck)
                return;
            _nextCheck = now + (Going ? CheckSeconds : 1f);
            if (HoleContext.Hole == null)
                return;
            HoleFiles files = MapBuilder.SavedFiles();
            if (files == null)
                return;
            _saved = true;
            if (!GameAccess.FeatureWorks(GameAccess.CacheRunFeature))
                return;
            string hole = CurrentHole();
            if (hole != null && Index.Add(MapBuilder.PendingLook(), hole, files))
                Index.SaveInBackground(MapCache.Folder);
        }

        private static HoleIndex Index => _index ??= HoleIndex.Load(MapCache.Folder);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static CacheFacts ReadGame() => new CacheFacts
        {
            Hosting = Mirror.NetworkServer.activeHost,
            Alone = Mirror.NetworkServer.connections.Count <= 1,
            OnRange = SingletonBehaviour<DrivingRangeManager>.HasInstance,
            Changing = BNetworkManager.IsChangingSceneOrShuttingDown,
            Paused = PauseMenu.IsPaused,
            Hole = CourseManager.CurrentHoleCourseIndex,
            Begun = CourseManager.MatchState >= MatchState.HoleOverview,
        };

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string CurrentHole()
        {
            int k = CourseManager.CurrentHoleGlobalIndex;
            List<HoleData> all = GameManager.AllCourses?.allHoles;
            return all == null || k < 0 || k >= all.Count || all[k] == null ? null : NameOf(all[k]);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string NameOf(HoleData hole) => hole.name + "#" + hole.GlobalIndex;

        /// <summary>
        /// Starts the holes that aren't saved yet as a course, in the slot the game keeps for its random ones (made anew each
        /// time, so none of your own course choices change). Returns how many there are.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int StartCourse()
        {
            _skip ??= AccessTools.Method(typeof(CourseManager), "SkipHole") ?? throw new MissingMethodException("CourseManager.SkipHole");
            CourseData course = MatchSetupMenu.RandomCourseData;
            if (course == null)
                throw new InvalidOperationException("the game's match setup isn't there");
            string look = MapBuilder.Look(), folder = MapCache.Folder, renders = RenderCache.Folder;
            var left = new List<HoleData>();
            foreach (HoleData hole in GameManager.AllCourses.allHoles) // those the game's own "all holes" course has
                if (hole != null && hole.Difficulty != HoleData.DifficultyLevel.None && !Index.IsSaved(look, NameOf(hole), folder, renders, File.Exists, SceneRender.Works))
                    left.Add(hole);
            if (left.Count == 0)
                return 0;
            course.OverrideHoles(left.ToArray());
            CourseManager.ServerSetCourse(course);
            CourseManager.StartCourse();
            return left.Count;
        }

        /// <summary>The game's own console command for this.</summary>
        private static void SkipHole() => _skip.Invoke(null, null);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void EndCourse() => CourseManager.EndCourse();
    }
}
