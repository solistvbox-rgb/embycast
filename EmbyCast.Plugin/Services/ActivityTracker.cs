using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.Session;

namespace EmbyCast.Plugin.Services
{
    /// <summary>
    /// Tells whether an Emby app is clearly being used right now. Emby clients don't report
    /// whether they're in the foreground or in the background, so this goes by what the server
    /// can see (tested with "Emby for Android TV" and "Emby for Android" on an Nvidia Shield):
    ///  - something is playing (video or music),
    ///  - the user just saved something (watched / favorite / rating - IUserDataManager), or
    ///  - the app keeps talking to the server: at least BurstUpdates changes of the session's
    ///    LastActivityDate spanning BurstSpan, the last one within RecentWindow. Opening
    ///    screens, lists and details does that within seconds.
    /// A single request after a break is NOT enough: an app in the background occasionally
    /// sends one on its own (background sync of "Emby for Android"), and waking the Shield from
    /// standby makes the Android TV home screen load the Emby rows with the app's token. And
    /// bringing an app back from the background sends nothing at all - the server only notices
    /// once the user clicks further.
    ///
    /// Fed by <see cref="Observe"/> (called every PollInterval by EmbyCastEntryPoint) and
    /// <see cref="NoteUserAction"/>. Thread-safe.
    /// </summary>
    public class ActivityTracker
    {
        public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);
        private const int BurstUpdates = 3;
        /// <summary>From the first to the last update of a burst - after a cold start "Emby for
        /// Android TV" first shows its server / user selection (already talking to the server,
        /// but not displaying messages) and reaches its home screen within ~6 s.</summary>
        private static readonly TimeSpan BurstSpan = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan RecentWindow = TimeSpan.FromSeconds(45);
        private static readonly TimeSpan KeepWindow = TimeSpan.FromSeconds(90);

        private readonly object _lock = new object();
        private class SessionActivity
        {
            /// <summary>LastActivityDate at the last poll.</summary>
            public DateTimeOffset Last;
            /// <summary>The values it changed to since (ascending, last KeepWindow only) - the
            /// value seen at the first poll is not in here: it may be hours old.</summary>
            public readonly List<DateTimeOffset> Changes = new List<DateTimeOffset>();
        }

        private readonly Dictionary<string, SessionActivity> _updates = new Dictionary<string, SessionActivity>(StringComparer.Ordinal);
        /// <summary>Per normalized user id: when they last saved something.</summary>
        private readonly Dictionary<string, DateTimeOffset> _userActions = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        public void Observe(IEnumerable<SessionInfo> sessions)
        {
            var now = DateTimeOffset.UtcNow;
            lock (_lock)
            {
                var live = new HashSet<string>(StringComparer.Ordinal);
                foreach (var session in sessions ?? Enumerable.Empty<SessionInfo>())
                {
                    if (string.IsNullOrEmpty(session?.Id)) continue;
                    live.Add(session.Id);
                    if (!_updates.TryGetValue(session.Id, out var activity))
                    {
                        _updates[session.Id] = new SessionActivity { Last = session.LastActivityDate };
                        continue;
                    }
                    var current = session.LastActivityDate;
                    if (current > activity.Last)
                    {
                        activity.Last = current;
                        activity.Changes.Add(current);
                    }
                    activity.Changes.RemoveAll(t => now - t > KeepWindow);
                }
                foreach (var gone in _updates.Keys.Where(id => !live.Contains(id)).ToList())
                    _updates.Remove(gone);
                foreach (var old in _userActions.Where(kv => now - kv.Value > KeepWindow).Select(kv => kv.Key).ToList())
                    _userActions.Remove(old);
            }
        }

        /// <summary>IUserDataManager.UserDataSaved for a deliberate action of the user (marked
        /// watched / favorite, rated) - not playback progress, which is covered by
        /// NowPlayingItem anyway.</summary>
        public void NoteUserAction(string normalizedUserId)
        {
            if (string.IsNullOrEmpty(normalizedUserId)) return;
            lock (_lock) _userActions[normalizedUserId] = DateTimeOffset.UtcNow;
        }

        public bool IsPlaying(SessionInfo session) => session?.NowPlayingItem != null;

        /// <summary>See the class comment. <paramref name="userSessions"/> are all live sessions
        /// of the session's user - a saved item counts for the one that was used last.</summary>
        public bool IsClearlyInUse(SessionInfo session, IEnumerable<SessionInfo> userSessions = null)
        {
            if (session == null || string.IsNullOrEmpty(session.Id)) return false;
            if (IsPlaying(session)) return true;
            var now = DateTimeOffset.UtcNow;
            lock (_lock)
            {
                if (_updates.TryGetValue(session.Id, out var activity))
                {
                    var recent = activity.Changes.Where(t => now - t <= KeepWindow).ToList();
                    if (recent.Count >= BurstUpdates
                        && now - recent[recent.Count - 1] <= RecentWindow
                        && recent[recent.Count - 1] - recent[0] >= BurstSpan)
                        return true;
                }

                var userId = IdNormalization.Normalize(session.UserId);
                if (!string.IsNullOrEmpty(userId) && _userActions.TryGetValue(userId, out var at) && now - at <= RecentWindow)
                {
                    var latest = (userSessions ?? new[] { session })
                        .OrderByDescending(s => s.LastActivityDate)
                        .FirstOrDefault();
                    if (latest == null || latest.Id == session.Id) return true;
                }
            }
            return false;
        }
    }
}
