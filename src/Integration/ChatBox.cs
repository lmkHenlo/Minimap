using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Minimap
{
    /// <summary>
    /// Adds the minimap's own lines to the game's chat box, looking like a player's: "Minimap: Map style: Satellite". On this
    /// screen only: the game adds its own notes there the same way, and nothing is sent to anyone.
    /// </summary>
    internal static class ChatBox
    {
        private static bool _broken;
        private static KeptLine _kept;

        /// <summary>Adds a line that fades like any other. False when there is no chat box right now, or it can't be used in this version of the game.</summary>
        internal static bool TryPost(string text) => Try(() => Post(text));

        /// <summary>Adds a line that stays: call it every frame while it should, then <see cref="LetGo"/>. False as for <see cref="TryPost"/>.</summary>
        internal static bool Keep(string text)
        {
            if (_broken)
                return false;
            _keptText = text;
            return Try(KeepNow);
        }

        /// <summary>The line kept until now fades out.</summary>
        internal static void LetGo()
        {
            if (!_broken && _kept != null)
                Try(LetGoNow);
        }

        private static string _keptText;
        private static readonly Func<bool> KeepNow = () => (_kept ??= MakeKept()).Keep(_keptText, Time.timeAsDouble);
        private static readonly Func<bool> LetGoNow = () => { _kept.LetGo(Time.timeAsDouble); return true; };

        private static bool Try(Func<bool> say)
        {
            if (_broken)
                return false;
            try { return say(); }
            catch (Exception e) when (!(e is MissingMemberException || e is TypeLoadException))
            {
                return false; // something isn't there yet, say while a level loads: only this message goes elsewhere
            }
            catch (Exception e)
            {
                _broken = true;
                Plugin.Log?.LogWarning($"The minimap's messages show at the top of the screen: the game's chat could not be used ({e.GetType().Name}).");
                return false;
            }
        }

        // Not inlined, here and below: a type missing after a game update shows only when one of these is called.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool Post(string text)
        {
            if (!TextChatUi.HasInstance)
                return false;
            UiSettings ui = GameManager.UiSettings;
            string name = ui != null ? ui.ApplyColorTag("Minimap", TextHighlight.Regular) : "Minimap";
            TextChatUi.ShowMessage(name + ": " + GameManager.RichTextNoParse(text));
            return true;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static KeptLine MakeKept() => new KeptLine(new GameChat());

        /// <summary>The line posted last, and its age.</summary>
        private sealed class GameChat : KeptLine.IChat
        {
            private AccessTools.FieldRef<TextChatUi, Queue<TextChatMessageUi>> _lines;
            private AccessTools.FieldRef<TextChatMessageUi, double> _stamp;
            private TextChatMessageUi _line;
            private bool _unreadable;

            internal GameChat()
            {
                try
                {
                    _lines = AccessTools.FieldRefAccess<TextChatUi, Queue<TextChatMessageUi>>("newMessagesQueue");
                    _stamp = AccessTools.FieldRefAccess<TextChatMessageUi, double>("initializationTimestamp");
                }
                catch (Exception e)
                {
                    _unreadable = true;
                    Plugin.Log?.LogWarning($"The help for editing the layout fades from the chat after a few seconds: its line could not be kept ({e.GetType().Name}).");
                }
            }

            public double FadeIn => TextChatUi.MessageFadeInDuration;

            public double Stay => TextChatUi.NewMessageDurationBeforeFadeOut;

            public double? Stamp
            {
                get => _line != null && _line.gameObject.activeSelf ? _stamp(_line) : (double?)null; // the game turns a line off once it has faded
                set => _stamp(_line) = value.Value;
            }

            public bool Post(string text)
            {
                _line = null;
                if (!ChatBox.Post(text))
                    return false;
                if (!_unreadable)
                    foreach (TextChatMessageUi line in _lines(TextChatUi.Instance))
                        _line = line; // the newest is the last
                return true;
            }
        }
    }
}
