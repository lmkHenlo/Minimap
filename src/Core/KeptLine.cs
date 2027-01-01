using System;

namespace Minimap
{
    /// <summary>
    /// A chat line that stays for as long as it is needed. The game fades a line by its age, so this keeps it young. The
    /// game has only a few lines and reuses the oldest for the next message: a line whose age was set by anyone else since
    /// is no longer this one.
    /// </summary>
    internal sealed class KeptLine
    {
        internal interface IChat
        {
            /// <summary>Seconds a line takes to appear.</summary>
            double FadeIn { get; }
            /// <summary>Age in seconds at which a line starts to fade.</summary>
            double Stay { get; }
            /// <summary>When the line posted last was new; null once it is gone, or when that can't be read.</summary>
            double? Stamp { get; set; }
            /// <summary>Adds a line; false when there is no chat.</summary>
            bool Post(string text);
        }

        /// <summary>At least this long between posting a line and posting it again, whatever goes wrong with it.</summary>
        private const double SecondsBetweenPosts = 5;

        private readonly IChat _chat;
        private double _written = double.NaN, _notBefore;
        private bool _posted, _keepable;

        internal KeptLine(IChat chat) => _chat = chat;

        private bool IsOurs(out double stamp)
        {
            double? now = _chat.Stamp;
            stamp = now ?? double.NaN;
            return now.HasValue && stamp == _written;
        }

        /// <summary>Call every frame while the line is needed. False when there is no chat to show it in.</summary>
        internal bool Keep(string text, double now)
        {
            if (!IsOurs(out double stamp))
            {
                if (_posted && (!_keepable || now < _notBefore))
                    return true; // posting it again would only repeat it
                if (!_chat.Post(text))
                    return false;
                _posted = true;
                _notBefore = now + SecondsBetweenPosts;
                _keepable = _chat.Stamp.HasValue;
                if (!_keepable)
                    return true;
                stamp = _chat.Stamp.Value;
            }
            _written = Math.Max(stamp, now - _chat.FadeIn);
            _chat.Stamp = _written;
            return true;
        }

        /// <summary>No longer needed: it fades out from now on.</summary>
        internal void LetGo(double now)
        {
            if (IsOurs(out _))
            {
                _written = now - _chat.Stay;
                _chat.Stamp = _written;
            }
            _posted = false;
        }
    }
}
