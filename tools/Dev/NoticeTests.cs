namespace Minimap.Dev
{
    /// <summary>What the minimap says in the chat box, or on a line at the top of the screen where there is no chat.</summary>
    internal static partial class Tests
    {
        /// <summary>The game's chat: seven lines at most, each fading by its age, the oldest reused for the next.</summary>
        private sealed class PretendChat : KeptLine.IChat
        {
            private readonly System.Collections.Generic.Queue<Line> _lines = new System.Collections.Generic.Queue<Line>();
            internal double Now;
            internal int Posts;
            internal bool Here = true, CanKeep = true;
            internal Line Ours;

            internal sealed class Line { internal string Text; internal double Stamp; }

            public double FadeIn => 0.5;
            public double Stay => 5;
            public double? Stamp
            {
                get => CanKeep && Ours != null && Alpha(Ours) >= 0 ? Ours.Stamp : (double?)null;
                set => Ours.Stamp = value.Value;
            }

            public bool Post(string text)
            {
                if (!Here)
                    return false;
                Posts++;
                Ours = Add(text);
                return true;
            }

            internal Line Add(string text)
            {
                Line l = _lines.Count < 7 ? new Line() : _lines.Dequeue();
                l.Text = text;
                l.Stamp = Now;
                _lines.Enqueue(l);
                return l;
            }

            /// <summary>-1 once it has gone.</summary>
            internal double Alpha(Line l)
            {
                double age = Now - l.Stamp;
                return age < 0.5 ? age / 0.5 : age <= 5 ? 1 : age < 6.5 ? 1 - (age - 5) / 1.5 : -1;
            }
        }

        private static void KeptLineTests()
        {
            const double frame = 1.0 / 240;
            var chat = new PretendChat();
            var kept = new KeptLine(chat);
            bool fadesIn = true, stays = true;
            for (; chat.Now < 30; chat.Now += frame)
            {
                Check(kept.Keep("help", chat.Now), "the help is in the chat");
                double alpha = chat.Alpha(chat.Ours);
                fadesIn &= chat.Now > 0.4 || alpha < 0.9;
                stays &= chat.Now < 0.6 || alpha > 0.99;
            }
            Check(fadesIn && stays && chat.Posts == 1, $"kept: fades in as any line, then stays for as long as it is needed, posted once ({chat.Posts})");

            kept.LetGo(chat.Now);
            chat.Now += 0.75;
            double half = chat.Alpha(chat.Ours);
            Check(half > 0.45 && half < 0.55, $"let go: it starts to fade at once ({half:0.00})");
            Check(kept.Keep("help", chat.Now) && chat.Alpha(chat.Ours) > 0.99 && chat.Posts == 1, "needed again before it is gone: the same line is back");
            kept.LetGo(chat.Now);
            chat.Now += 2;
            Check(chat.Alpha(chat.Ours) < 0 && kept.Keep("help", chat.Now) && chat.Posts == 2, "needed again after it is gone: posted again");

            // Others chat meanwhile: after seven lines the game reuses the help's for the newest.
            for (int k = 0; k < 7; k++)
            {
                chat.Now += 1;
                kept.Keep("help", chat.Now);
                chat.Add("hello " + k);
            }
            PretendChat.Line theirs = chat.Ours;
            double stamp = theirs.Stamp;
            chat.Now += 0.1;
            kept.Keep("help", chat.Now);
            Check(theirs.Text == "hello 6" && theirs.Stamp == stamp && chat.Ours != theirs && chat.Ours.Text == "help" && chat.Posts == 3, "a line reused for someone's message is left alone, and the help posted again");

            // Should the line be impossible to keep, it must not be posted every frame.
            chat = new PretendChat { CanKeep = false };
            kept = new KeptLine(chat);
            for (; chat.Now < 30; chat.Now += frame)
                kept.Keep("help", chat.Now);
            Check(chat.Posts == 1, $"a line that can't be kept is posted once and fades as usual ({chat.Posts})");
            kept.LetGo(chat.Now);
            kept.Keep("help", chat.Now);
            Check(chat.Posts == 2, "and once more the next time");

            // Nor when something else keeps changing the line's age.
            chat = new PretendChat();
            kept = new KeptLine(chat);
            for (; chat.Now < 30; chat.Now += frame)
            {
                kept.Keep("help", chat.Now);
                chat.Ours.Stamp -= 0.001;
            }
            Check(chat.Posts <= 7, $"never posted again and again in a row ({chat.Posts} times in 30 s)");

            chat = new PretendChat { Here = false };
            Check(!new KeptLine(chat).Keep("help", 0), "no chat: it has to be said elsewhere");
        }

        private static void NoticeTests()
        {
            Check(NoticeText.Style(MapView.Satellite, true) == "Map style: Satellite", "the style key names the style");
            Check(NoticeText.Style(MapView.Drawn, false) == "Map style: Drawn (not available here, so the map shows Plain)" && NoticeText.Style(MapView.Plain, false) == "Map style: Plain",
                  "and says so when that style can't be shown");
            string editing = NoticeText.Editing("F8");
            foreach (string part in new[] { "Drag the map to move it.", "Drag the yellow dot to resize it.", "Scroll over the map to zoom.", "Right-click the map to reset", "Press F8 when" })
                Check(editing.Contains(part), $"layout editing explains itself: {part} ({editing})");

            // Stepping through the styles says only the one it ends on.
            var last = new LastWord();
            Check(last.Take(0f) == null, "nothing said: nothing to post");
            last.Say("Satellite", 10f);
            Check(last.Take(10.2f) == null, "not yet: the key may be pressed again");
            last.Say("Plain", 10.3f);
            Check(last.Take(10.3f + LastWord.WaitSeconds - 0.01f) == null && last.Take(10.3f + LastWord.WaitSeconds) == "Plain", "only the last one, once the key has been left alone");
            Check(last.Take(20f) == null, "and only once");

            KeptLineTests();

            var line = new NoticeLine();
            Check(line.Text(null, null, 0f) == null, "nothing to say: no line");
            line.Flash("style", 10f);
            Check(line.Text(null, null, 10.1f) == "style" && line.Text(null, null, 10f + NoticeLine.FlashSeconds - 0.1f) == "style" && line.Text(null, null, 10f + NoticeLine.FlashSeconds + 0.1f) == null,
                  "a short message goes by itself");
            line.Flash("first", 20f);
            line.Flash("second", 21f);
            Check(line.Text(null, null, 20f + NoticeLine.FlashSeconds + 0.5f) == "second", "a newer one takes its place, for its whole time");
            Check(line.Text("editing", "saving", 21f) == "editing" && line.Text(null, "saving", 21f) == "second" && line.Text(null, "saving", 60f) == "saving",
                  "layout editing first, then the short message, then saving every hole");
        }
    }
}
