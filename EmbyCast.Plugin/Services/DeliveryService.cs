using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmbyCast.Plugin.Configuration;
using EmbyCast.Plugin.Models;
using EmbyCast.Plugin.Storage;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Session;

namespace EmbyCast.Plugin.Services
{
    public class SendOutcome
    {
        public string HistoryEntryId { get; set; }
        public int Delivered { get; set; }
        public int Pending { get; set; }
        public int Failed { get; set; }
        /// <summary>SendPersonalizedAsync only: targeted users who got nothing because there was
        /// nothing for them (e.g. Media News with no new media in any library they can access).</summary>
        public int NoContent { get; set; }
        public string Error { get; set; }
    }

    /// <summary>
    /// Central place that actually talks to <see cref="ISessionManager"/>. Every message type
    /// (instant, scheduled, timer, media news, welcome) funnels through <see cref="SendAsync"/>
    /// so recipient resolution, offline queueing and history logging behave identically
    /// everywhere.
    ///
    /// Recipient resolution rules:
    ///  - Active:   only currently active sessions get the message; nothing is queued for
    ///              anyone else (that's the point of "active users only").
    ///  - All:      every known user is targeted. Users with an active session get the
    ///              message immediately; users without one get it queued as an offline
    ///              message (delivered by SessionEventListener on their next login), unless
    ///              offline delivery is disabled in the configuration.
    ///  - Specific: same as All, but restricted to the given list of user ids.
    ///
    /// IMPORTANT: this class always resolves ISessionManager/IUserManager fresh via
    /// IServerApplicationHost.Resolve&lt;T&gt;() on every call instead of caching them in the
    /// constructor. That is what guarantees timer/countdown messages always see users who
    /// logged in after the timer was started (see TimerService).
    /// </summary>
    public class DeliveryService
    {
        private readonly IServerApplicationHost _appHost;
        private readonly MessageStore _store;
        private readonly EmbyCastLogger _logger;
        private readonly Func<PluginConfiguration> _getConfig;
        private readonly ActivityTracker _activity;

        public DeliveryService(
            IServerApplicationHost appHost,
            MessageStore store,
            ILogManager logManager,
            Func<PluginConfiguration> getConfig,
            ActivityTracker activity)
        {
            _appHost = appHost;
            _store = store;
            _logger = new EmbyCastLogger(logManager.GetLogger(nameof(DeliveryService)));
            _getConfig = getConfig;
            _activity = activity;
        }

        /// <summary>Client-name check behind Media News "Send only to web-browser sessions"
        /// (see webOnly below). Emby's own web client
        /// reports SessionInfo.Client as "Emby Web" regardless of the device it's running on, so
        /// this also matches a narrow mobile-browser window, and does NOT match the separate
        /// desktop "Emby Theater" app - it's an approximation of "has room to show a long
        /// message", not a true screen-size check.</summary>
        internal static bool IsWebSession(SessionInfo session) =>
            session != null && !string.IsNullOrEmpty(session.Client) &&
            session.Client.IndexOf("Web", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>History title of short pop-ups (TimeoutMs &gt; 0), which carry no header of
        /// their own. Same in every dashboard language, by request.</summary>
        public const string ToastHistoryTitle = "Toast-Message";

        public async Task<SendOutcome> SendAsync(
            string header,
            string text,
            int timeoutMs,
            RecipientMode mode,
            IEnumerable<string> specificUserIds,
            MessageOrigin origin,
            DateTime? scheduledForUtc = null,
            bool webOnly = false,
            // Only used when mode == RecipientMode.Specific - selected user-group ids (see
            // UserGroup), expanded to member user ids and unioned with specificUserIds below.
            // Optional/nullable so every pre-existing positional call site (e.g. the Welcome
            // message send, which never offers group selection) keeps compiling unchanged.
            IEnumerable<string> specificGroupIds = null,
            // Only used when mode == RecipientMode.Active: if set, only active sessions of these
            // (normalized) user ids are messaged - lets SendPersonalizedAsync send different text
            // to different active users while keeping Active's "never queue offline" semantics.
            IEnumerable<string> activeUserFilter = null,
            // Only used when mode == RecipientMode.Active: session ids that must not get the
            // message - System Message skips the session that caused the event.
            IEnumerable<string> excludeSessionIds = null,
            // false = never keep this message for users without a matching active session (they
            // are skipped like with RecipientMode.Active), regardless of the Offline delivery
            // setting. Used by Timer & Server Countdown: a reminder delivered at a later login
            // ("5 minutes left") would long be out of date.
            bool keepForOfflineUsers = true,
            // true = a recipient whose app would show it as a short pop-up (toast message, or
            // "Emby for Android TV", which shows every message as one) only gets it now if that
            // app is clearly in use (see ActivityTracker) - a pop-up arriving while the app is in
            // the background is gone before anyone looks. Otherwise it is held and shown as soon
            // as one of their apps is clearly in use, or at their next login (independent of the
            // Offline delivery setting). Dialogs to other apps go out right away: they stay on
            // screen until "Got it" is pressed. Not used for Timer & Server Countdown and System
            // Messages: a late reminder would be out of date.
            bool holdUnlessInUse = false)
        {
            var outcome = new SendOutcome();
            try
            {
                var sessionManager = _appHost.Resolve<ISessionManager>();
                var userManager = _appHost.Resolve<IUserManager>();
                if (sessionManager == null)
                {
                    outcome.Error = "ISessionManager not available";
                    return outcome;
                }

                // Any TimeoutMs > 0 makes Emby's clients show a short pop-up ("toast", ~3 s) instead
                // of a dialog - and a toast never shows a title and keeps no line breaks (verified
                // in the Emby web client; same behaviour reported for the Android and Android TV
                // apps). So a toast is sent without a header and with its lines joined, and the
                // history records it under ToastHistoryTitle - what users actually saw.
                var isToast = timeoutMs > 0;
                var bodyText = isToast ? TextFormatting.JoinLinesForToast(text) : text;
                var displayHeader = string.IsNullOrWhiteSpace(header) ? "Announcement" : header;

                var normalizedHeader = isToast ? "" : TextFormatting.PrepareForEmbyDisplay(displayHeader);
                var normalizedText = TextFormatting.PrepareForEmbyDisplay(bodyText);

                var config = _getConfig();

                var entry = new HistoryEntry
                {
                    MessageType = origin.ToString(),
                    // Use the same "Announcement" fallback as the actual MessageCommand so the
                    // history/status view never shows a blank header for a message users saw
                    // titled "Announcement".
                    Header = isToast ? ToastHistoryTitle : TextFormatting.NormalizeMessageText(displayHeader),
                    Text = TextFormatting.NormalizeMessageText(bodyText),
                    RecipientMode = mode.ToString(),
                    ScheduledForUtc = scheduledForUtc,
                    RequestedUserIds = (specificUserIds ?? Enumerable.Empty<string>()).ToList()
                };
                _store.AddHistory(entry, config.HistoryMaxEntries);
                outcome.HistoryEntryId = entry.Id;

                var command = new MessageCommand
                {
                    Header = normalizedHeader,
                    Text = normalizedText,
                    TimeoutMs = timeoutMs
                };

                var liveSessions = (sessionManager.Sessions ?? Enumerable.Empty<SessionInfo>()).ToList();

                // Everything this send decides is collected here and written to the store ONCE at
                // the end (MessageStore.RecordSendResults) instead of one full store-file rewrite
                // per recipient.
                var deliveries = new List<DeliveryRecord>();
                var offline = new List<OfflineMessageRecord>();
                try
                {
                    if (mode == RecipientMode.Active)
                    {
                        // webOnly here just narrows which currently-active sessions get it - "Active"
                        // never queues for anyone regardless (that's the whole point of choosing
                        // Active), so a non-web-active user is simply skipped, exactly like an
                        // inactive user already is.
                        var userFilter = activeUserFilter == null
                            ? null
                            : new HashSet<string>(activeUserFilter, StringComparer.OrdinalIgnoreCase);
                        var excluded = excludeSessionIds == null
                            ? null
                            : new HashSet<string>(excludeSessionIds, StringComparer.OrdinalIgnoreCase);
                        var sessions = liveSessions.Where(s => s.IsActive && (!webOnly || IsWebSession(s))
                            && (userFilter == null || userFilter.Contains(IdNormalization.Normalize(s.UserId) ?? ""))
                            && (excluded == null || !excluded.Contains(s.Id ?? "")));

                        // Counted per USER (like All/Specific), not per session: a user with two
                        // active sessions is one "delivered", not two. Sessions without a user
                        // (e.g. some DLNA/device sessions) count individually.
                        foreach (var group in sessions.GroupBy(s => IdNormalization.Normalize(s.UserId) ?? "", StringComparer.OrdinalIgnoreCase))
                        {
                            if (group.Key.Length == 0)
                            {
                                foreach (var device in GroupByDevice(group))
                                {
                                    if (await TrySendToDeviceAsync(sessionManager, device, command).ConfigureAwait(false)) outcome.Delivered++;
                                    else outcome.Failed++;
                                }
                                continue;
                            }
                            var userSessions = group.ToList();
                            List<SessionInfo> readyNow = null;
                            var reachable = userSessions.Count(CanDisplayMessages);
                            List<string> keptDevices = null;
                            if (holdUnlessInUse && (reachable == 0 || SelectDevicesForNow(userSessions, liveSessions, isToast, out readyNow, out keptDevices) == 0))
                            {
                                offline.Add(HeldRecord(entry.Id, group.Key, normalizedHeader, normalizedText, timeoutMs, webOnly));
                                deliveries.Add(PendingDelivery(group.Key, userSessions.Select(s => s.UserName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? group.Key));
                                outcome.Pending++;
                                continue;
                            }
                            await SendToUserSessionsAsync(sessionManager, group.Key, readyNow ?? userSessions, command, deliveries, outcome).ConfigureAwait(false);
                            if (keptDevices != null && keptDevices.Count > 0)
                                offline.Add(HeldRecord(entry.Id, group.Key, normalizedHeader, normalizedText, timeoutMs, webOnly, keptDevices));
                        }
                        return outcome;
                    }

                    // All / Specific: resolve the target user id set.
                    List<string> targetUserIds;
                    if (mode == RecipientMode.All)
                    {
                        if (userManager == null)
                        {
                            outcome.Error = "IUserManager not available";
                            return outcome;
                        }
                        targetUserIds = UserLookup.GetAllUsers(userManager).Select(u => IdNormalization.Normalize(u.Id)).ToList();
                    }
                    else
                    {
                        targetUserIds = ResolveSpecificUserIds(specificUserIds, specificGroupIds);
                    }

                    // Built once per send - ResolveUsername used to enumerate every user again for
                    // each offline/failed recipient (O(n^2) for an "All users" broadcast).
                    var usernames = BuildUsernameLookup(userManager);

                    // "Specific" ids can point at users that were deleted in Emby since they were
                    // picked (directly, or as a stale group member). Those must not be treated as
                    // "offline": their queued message could never be delivered and would show as
                    // Pending until expiry. Only checked when the user list actually loaded - an
                    // empty lookup (failed user query) must not turn every recipient into "deleted".
                    var checkExistence = mode == RecipientMode.Specific && usernames.Count > 0;

                    foreach (var userId in targetUserIds)
                    {
                        if (checkExistence && !usernames.ContainsKey(userId))
                        {
                            deliveries.Add(new DeliveryRecord
                            {
                                UserId = userId,
                                Username = userId,
                                Status = DeliveryStatus.Failed.ToString(),
                                Note = DeliveryNotes.UserDeleted
                            });
                            outcome.Failed++;
                            continue;
                        }

                        var allActiveForUser = liveSessions
                            .Where(s => s.IsActive && string.Equals(IdNormalization.Normalize(s.UserId), userId, StringComparison.OrdinalIgnoreCase))
                            .ToList();
                        // Only sessions that can receive it right now (see CanDisplayMessages) - a
                        // web tab without its live connection still shows up as active.
                        var activeSessionsForUser = allActiveForUser.Where(CanDisplayMessages).ToList();

                        // IMPORTANT: the webOnly filter is applied here, BEFORE deciding whether this
                        // user counts as "has an active session" - not just at send time. A user whose
                        // only active session is a phone/TV app must fall through to the offline-queue
                        // branch below (so the message waits for them to open a web browser instead),
                        // not be silently dropped by filtering it out only when actually sending.
                        var matchingSessionsForUser = webOnly
                            ? activeSessionsForUser.Where(IsWebSession).ToList()
                            : activeSessionsForUser;

                        List<SessionInfo> readyNow = null;
                        List<string> keptDevices = null;
                        if (matchingSessionsForUser.Count > 0 && holdUnlessInUse
                            && SelectDevicesForNow(matchingSessionsForUser, liveSessions, isToast, out readyNow, out keptDevices) == 0)
                        {
                            offline.Add(HeldRecord(entry.Id, userId, normalizedHeader, normalizedText, timeoutMs, webOnly));
                            deliveries.Add(PendingDelivery(userId, LookupUsername(usernames, userId)));
                            outcome.Pending++;
                        }
                        else if (matchingSessionsForUser.Count > 0)
                        {
                            await SendToUserSessionsAsync(sessionManager, userId, readyNow ?? matchingSessionsForUser, command, deliveries, outcome).ConfigureAwait(false);
                            if (keptDevices != null && keptDevices.Count > 0)
                                offline.Add(HeldRecord(entry.Id, userId, normalizedHeader, normalizedText, timeoutMs, webOnly, keptDevices));
                        }
                        else if (holdUnlessInUse && (webOnly ? allActiveForUser.Any(IsWebSession) : allActiveForUser.Count > 0))
                        {
                            // Online, but none of their apps can receive it right now: kept until
                            // one of them can and is in use (or the next login), like a held pop-up.
                            offline.Add(HeldRecord(entry.Id, userId, normalizedHeader, normalizedText, timeoutMs, webOnly));
                            deliveries.Add(PendingDelivery(userId, LookupUsername(usernames, userId)));
                            outcome.Pending++;
                        }
                        else if (!keepForOfflineUsers)
                        {
                            // skipped - not kept, not counted as failed (same as an inactive user
                            // with RecipientMode.Active)
                        }
                        else if (config.OfflineDeliveryEnabled)
                        {
                            offline.Add(new OfflineMessageRecord
                            {
                                HistoryEntryId = entry.Id,
                                UserId = userId,
                                Header = normalizedHeader,
                                Text = normalizedText,
                                TimeoutMs = timeoutMs,
                                WebOnly = webOnly
                            });
                            deliveries.Add(new DeliveryRecord
                            {
                                UserId = userId,
                                Username = LookupUsername(usernames, userId),
                                Status = DeliveryStatus.Pending.ToString()
                            });
                            outcome.Pending++;
                        }
                        else
                        {
                            deliveries.Add(new DeliveryRecord
                            {
                                UserId = userId,
                                Username = LookupUsername(usernames, userId),
                                Status = DeliveryStatus.Failed.ToString()
                            });
                            outcome.Failed++;
                        }
                    }
                }
                finally
                {
                    // In finally so that whatever was already sent/queued is still recorded if
                    // the loop above is interrupted by an unexpected exception.
                    if (deliveries.Count > 0 || offline.Count > 0)
                        _store.RecordSendResults(entry.Id, deliveries, offline);
                }
            }
            catch (Exception ex)
            {
                _logger.ErrorException("EmbyCast: SendAsync failed.", ex);
                outcome.Error = "Internal error while sending - see the Emby server log for details.";
            }

            return outcome;
        }

        /// <summary>For holdUnlessInUse: the user's sessions on devices that can take the message
        /// now - a dialog to an app that keeps dialogs on screen, or any app that is clearly in
        /// use (see ActivityTracker). Returns how many sessions that is (0 = hold it).</summary>
        private int SelectDevicesForNow(List<SessionInfo> userSessions, List<SessionInfo> liveSessions, bool isToast, out List<SessionInfo> ready)
            => SelectDevicesForNow(userSessions, liveSessions, isToast, out ready, out _);

        /// <summary>Same, plus the DeviceIds of the devices that can't take it now.</summary>
        private int SelectDevicesForNow(List<SessionInfo> userSessions, List<SessionInfo> liveSessions, bool isToast, out List<SessionInfo> ready, out List<string> keptDeviceIds)
        {
            ready = new List<SessionInfo>();
            keptDeviceIds = new List<string>();
            var userId = IdNormalization.Normalize(userSessions.Select(s => s.UserId).FirstOrDefault());
            var allOfUser = liveSessions
                .Where(s => string.Equals(IdNormalization.Normalize(s.UserId), userId, StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var device in GroupByDevice(userSessions))
            {
                var popupOnly = isToast || IsSharedTvSession(device[0]);
                if (!popupOnly || _activity == null || device.Any(s => _activity.IsClearlyInUse(s, allOfUser)))
                    ready.AddRange(device);
                else if (!string.IsNullOrEmpty(device[0].DeviceId))
                    keptDeviceIds.Add(device[0].DeviceId);
            }
            return ready.Count;
        }

        private static OfflineMessageRecord HeldRecord(string historyEntryId, string userId, string header, string text, int timeoutMs, bool webOnly, List<string> deviceIds = null) =>
            new OfflineMessageRecord
            {
                HistoryEntryId = historyEntryId,
                UserId = userId,
                Header = header,
                Text = text,
                TimeoutMs = timeoutMs,
                WebOnly = webOnly,
                WaitForUse = true,
                DeviceIds = deviceIds ?? new List<string>()
            };

        private static DeliveryRecord PendingDelivery(string userId, string username) =>
            new DeliveryRecord { UserId = userId, Username = username, Status = DeliveryStatus.Pending.ToString() };

        private List<string> ResolveSpecificUserIds(IEnumerable<string> specificUserIds, IEnumerable<string> specificGroupIds)
        {
            // Groups are expanded to their current member ids here, at send time - not when the
            // message/schedule/timer was created - so editing a group's membership later still
            // affects any future send that references it. Unknown group ids (e.g. a group deleted
            // since) simply resolve to nothing extra.
            var fromGroups = _store.ExpandGroupsToUserIds(specificGroupIds ?? Enumerable.Empty<string>());

            // Normalize here too: ids arriving from the dashboard's checkbox list are already GUID
            // strings, but normalizing keeps this list in the exact same canonical form as the
            // session/user ids it gets compared against - see IdNormalization.cs for why that
            // matters. A user picked both directly and via a group is naturally de-duplicated by
            // the trailing Distinct().
            return (specificUserIds ?? Enumerable.Empty<string>())
                .Concat(fromGroups)
                .Select(IdNormalization.Normalize)
                .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        }

        /// <summary>Like SendAsync, but every recipient gets text built for them specifically by
        /// <paramref name="textForUser"/> - used by Media News so each user is only told about
        /// titles they can actually access (see MediaNewsResult.FilterForUser). A null/empty text
        /// means "nothing for this user": they're skipped and counted in SendOutcome.NoContent.
        ///
        /// Recipients are resolved exactly like SendAsync (Active = users with an active - and,
        /// if webOnly, web - session; All = every user; Specific = users + expanded groups), then
        /// grouped by identical text, and each group is sent through the normal SendAsync path -
        /// so offline queueing, webOnly and history behave as usual. Users with the same access
        /// get one shared history entry; users with different access get separate entries, each
        /// showing exactly the text those users received. Users that can't be resolved to an
        /// Emby user (e.g. deleted since being picked) are skipped, since there is no way to
        /// check what they may see.</summary>
        public async Task<SendOutcome> SendPersonalizedAsync(
            string header,
            RecipientMode mode,
            IEnumerable<string> specificUserIds,
            IEnumerable<string> specificGroupIds,
            bool webOnly,
            MessageOrigin origin,
            Func<User, string> textForUser,
            bool holdUnlessInUse = false)
        {
            var total = new SendOutcome();
            try
            {
                var userManager = _appHost.Resolve<IUserManager>();
                if (userManager == null)
                {
                    total.Error = "IUserManager not available";
                    return total;
                }

                var usersById = new Dictionary<string, User>(StringComparer.OrdinalIgnoreCase);
                foreach (var u in UserLookup.GetAllUsers(userManager))
                {
                    var id = IdNormalization.Normalize(u.Id);
                    if (!string.IsNullOrEmpty(id) && !usersById.ContainsKey(id)) usersById[id] = u;
                }

                List<string> targetUserIds;
                if (mode == RecipientMode.Active)
                {
                    var sessionManager = _appHost.Resolve<ISessionManager>();
                    if (sessionManager == null)
                    {
                        total.Error = "ISessionManager not available";
                        return total;
                    }
                    targetUserIds = (sessionManager.Sessions ?? Enumerable.Empty<SessionInfo>())
                        .Where(s => s.IsActive && (!webOnly || IsWebSession(s)))
                        .Select(s => IdNormalization.Normalize(s.UserId))
                        .Where(id => !string.IsNullOrEmpty(id))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                }
                else if (mode == RecipientMode.All)
                {
                    targetUserIds = usersById.Keys.ToList();
                }
                else
                {
                    targetUserIds = ResolveSpecificUserIds(specificUserIds, specificGroupIds);
                }

                // Ordinal key: two users get the same history entry only if their text is
                // byte-for-byte identical.
                var byText = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var userId in targetUserIds)
                {
                    if (!usersById.TryGetValue(userId, out var user))
                    {
                        total.NoContent++;
                        continue;
                    }
                    var text = textForUser(user);
                    if (string.IsNullOrEmpty(text))
                    {
                        total.NoContent++;
                        continue;
                    }
                    if (!byText.TryGetValue(text, out var ids)) byText[text] = ids = new List<string>();
                    ids.Add(userId);
                }

                foreach (var group in byText)
                {
                    var outcome = mode == RecipientMode.Active
                        ? await SendAsync(header, group.Key, 0, RecipientMode.Active, null, origin,
                            webOnly: webOnly, activeUserFilter: group.Value, holdUnlessInUse: holdUnlessInUse).ConfigureAwait(false)
                        : await SendAsync(header, group.Key, 0, RecipientMode.Specific, group.Value, origin,
                            webOnly: webOnly, holdUnlessInUse: holdUnlessInUse).ConfigureAwait(false);

                    total.Delivered += outcome.Delivered;
                    total.Pending += outcome.Pending;
                    total.Failed += outcome.Failed;
                    if (total.HistoryEntryId == null) total.HistoryEntryId = outcome.HistoryEntryId;
                    if (outcome.Error != null)
                        total.Error = total.Error == null ? outcome.Error : total.Error + "; " + outcome.Error;
                }
            }
            catch (Exception ex)
            {
                _logger.ErrorException("EmbyCast: SendPersonalizedAsync failed.", ex);
                total.Error = "Internal error while sending - see the Emby server log for details.";
            }
            return total;
        }

        /// <summary>Sends to all of one user's matching sessions and records ONE outcome for the
        /// user: Delivered if at least one session got it, otherwise Failed (the old code counted
        /// every session separately and never recorded a failed live send in the history).</summary>
        private async Task SendToUserSessionsAsync(
            ISessionManager sessionManager,
            string userId,
            List<SessionInfo> sessions,
            MessageCommand command,
            List<DeliveryRecord> deliveries,
            SendOutcome outcome)
        {
            var anyDelivered = false;
            foreach (var device in GroupByDevice(sessions))
            {
                if (await TrySendToDeviceAsync(sessionManager, device, command).ConfigureAwait(false))
                    anyDelivered = true;
            }

            if (anyDelivered) outcome.Delivered++;
            else outcome.Failed++;

            deliveries.Add(new DeliveryRecord
            {
                UserId = userId,
                Username = sessions.Select(s => s.UserName).FirstOrDefault(n => !string.IsNullOrEmpty(n)) ?? userId,
                Status = (anyDelivered ? DeliveryStatus.Delivered : DeliveryStatus.Failed).ToString()
            });
        }

        /// <summary>Groups sessions by device: some apps (e.g. Emby for Android TV, which shows up
        /// as both "Emby for Android" and "AndroidTv") hold two sessions with the same DeviceId,
        /// and sending to both shows the message twice on the same screen. Within a device the
        /// most suitable session comes first (remote control supported, then most recently
        /// active). Sessions without a DeviceId are kept on their own.</summary>
        internal static IEnumerable<List<SessionInfo>> GroupByDevice(IEnumerable<SessionInfo> sessions)
        {
            return sessions
                .Where(CanDisplayMessages)
                .GroupBy(s => string.IsNullOrEmpty(s.DeviceId) ? "session:" + s.Id : "device:" + s.DeviceId, StringComparer.OrdinalIgnoreCase)
                .Select(g => g
                    .OrderByDescending(s => s.SupportsRemoteControl)
                    .ThenByDescending(s => IsSharedTvSession(s))
                    .ThenByDescending(s => s.LastActivityDate)
                    .ToList());
        }

        /// <summary>False for sessions that can't show a message right now:
        ///  - SupportsRemoteControl false: the app has no live connection to the server (e.g. a
        ///    web tab that was put to sleep or closed, a browser whose connection is blocked, an
        ///    Android app that was closed). Emby accepts the message without an error, but it
        ///    never arrives - it used to be counted as delivered.
        ///  - sessions that report their commands and don't list DisplayMessage (e.g. API clients
        ///    like Seerr).</summary>
        internal static bool CanDisplayMessages(SessionInfo session)
        {
            if (session == null || !session.SupportsRemoteControl) return false;
            var commands = session.SupportedCommands;
            return commands == null || commands.Length == 0
                || commands.Any(c => string.Equals(c, "DisplayMessage", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>On an Android TV device (e.g. Nvidia Shield) with both "Emby for Android TV"
        /// and "Emby" installed, both apps register with the same DeviceId: "Emby" shows messages
        /// sent to either session, "Emby for Android TV" only those sent to the "AndroidTv"
        /// session (tested on a Shield). So that session reaches whichever app is open.</summary>
        internal static bool IsSharedTvSession(SessionInfo session) =>
            string.Equals(session.Client, "AndroidTv", StringComparison.OrdinalIgnoreCase);

        /// <summary>The sessions to try for a message meant for the app behind sessionId: the
        /// best session of the same device first (see GroupByDevice), then that session itself.</summary>
        private static List<string> SessionsForSameDevice(ISessionManager sessionManager, string sessionId, string userId)
        {
            var live = (sessionManager.Sessions ?? Enumerable.Empty<SessionInfo>()).ToList();
            var own = live.FirstOrDefault(s => s.Id == sessionId);
            var ids = new List<string>();
            if (own != null && !string.IsNullOrEmpty(own.DeviceId))
            {
                var sameDevice = live.Where(s => string.Equals(s.DeviceId, own.DeviceId, StringComparison.OrdinalIgnoreCase)
                                                 && string.Equals(IdNormalization.Normalize(s.UserId), userId, StringComparison.OrdinalIgnoreCase));
                foreach (var group in GroupByDevice(sameDevice))
                    ids.AddRange(group.Select(s => s.Id));
            }
            // The session itself only if it can receive it now - otherwise the message stays kept
            // (see DeliverOfflineQueueForUserAsync) instead of being sent into the void.
            if (!ids.Contains(sessionId) && own != null && CanDisplayMessages(own)) ids.Add(sessionId);
            return ids;
        }

        /// <summary>Shows the message once per device: tries the device's sessions in order and
        /// stops at the first one that accepts it.</summary>
        private async Task<bool> TrySendToDeviceAsync(ISessionManager sessionManager, List<SessionInfo> deviceSessions, MessageCommand command)
        {
            foreach (var session in deviceSessions)
            {
                if (await TrySendToSessionAsync(sessionManager, session.Id, command).ConfigureAwait(false)) return true;
            }
            return false;
        }

        private async Task<bool> TrySendToSessionAsync(ISessionManager sessionManager, string sessionId, MessageCommand command)
        {
            try
            {
                await SendMessageToSessionAsync(sessionManager, sessionId, command).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn("EmbyCast: failed to message session {0}: {1}: {2}", sessionId, ex.GetType().Name, ex.Message);
                return false;
            }
        }

        /// <summary>The first argument of SendMessageCommand is the CONTROLLING session - the
        /// session on whose behalf a command is sent, which the server checks remote-control
        /// permission for. A server-originated message has no controlling session, so null is
        /// passed (the server skips that check when it's empty); the old code passed the target
        /// session as its own controller. Should a server build ever reject a null controller,
        /// this falls back to that previous, known-working call once.</summary>
        internal static async Task SendMessageToSessionAsync(ISessionManager sessionManager, string sessionId, MessageCommand command)
        {
            try
            {
                await sessionManager.SendMessageCommand(null, sessionId, command, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NullReferenceException)
            {
                await sessionManager.SendMessageCommand(sessionId, sessionId, command, CancellationToken.None).ConfigureAwait(false);
            }
        }

        private static Dictionary<string, string> BuildUsernameLookup(IUserManager userManager)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var u in UserLookup.GetAllUsers(userManager))
                {
                    var id = IdNormalization.Normalize(u.Id);
                    if (!string.IsNullOrEmpty(id) && !map.ContainsKey(id)) map[id] = u.Name;
                }
            }
            catch
            {
                // Best-effort only - names are cosmetic; LookupUsername falls back to the id.
            }
            return map;
        }

        private static string LookupUsername(Dictionary<string, string> usernames, string userId) =>
            usernames.TryGetValue(userId, out var name) && !string.IsNullOrEmpty(name) ? name : userId;

        /// <summary>Delivers any queued offline messages for a user whose session just started,
        /// and updates the originating history entry's delivery status. Called from
        /// SessionEventListener. <paramref name="userId"/> must already be normalized via
        /// IdNormalization.Normalize() - the offline queue is keyed by that canonical form.
        /// <paramref name="isWebSession"/> must reflect the CLIENT of THIS specific newly-started
        /// session (see IsWebSession) - a WebOnly-flagged message only gets taken/delivered when
        /// this is true; otherwise it's left queued for a future, more suitable login.
        ///
        /// Messages are taken from the queue up front (atomically, so two sessions of the same
        /// user starting at once can't both deliver them), and every message that then fails to
        /// send - or is never attempted because of an unexpected error - is put back via
        /// MessageStore.RequeueOffline for the next login instead of being lost.</summary>
        public async Task DeliverOfflineQueueForUserAsync(string userId, string username, string sessionId, bool isWebSession)
        {
            var sessionManager = _appHost.Resolve<ISessionManager>();
            if (sessionManager == null) return;
            var own = (sessionManager.Sessions ?? Enumerable.Empty<SessionInfo>()).FirstOrDefault(s => s.Id == sessionId);
            var pending = _store.TakePendingForUser(userId, isWebSession, own?.DeviceId);
            if (pending.Count == 0) return;

            var undelivered = new List<OfflineMessageRecord>(pending);
            try
            {
                var previousWasPopup = false;
                foreach (var message in pending)
                {
                    var sessionIds = SessionsForSameDevice(sessionManager, sessionId, userId);
                    // Several kept messages at once: a pop-up replaces the previous one right away
                    // (only the last one would be seen), so they are shown one after the other.
                    var isPopup = message.TimeoutMs > 0 || IsSharedTvSessionId(sessionManager, sessionIds.FirstOrDefault());
                    if (previousWasPopup || (isPopup && message != pending[0]))
                        await Task.Delay(PopupSpacing).ConfigureAwait(false);
                    var before = undelivered.Count;
                    await TryDeliverOfflineMessageAsync(sessionManager, message, userId, username, sessionIds, undelivered)
                        .ConfigureAwait(false);
                    previousWasPopup = isPopup && undelivered.Count < before;
                }
            }
            finally
            {
                if (undelivered.Count > 0)
                {
                    var requeued = _store.RequeueOffline(undelivered);
                    _logger.Warn("EmbyCast: {0} offline message(s) for {1} could not be delivered to session {2}; {3} re-queued for the next login.",
                        undelivered.Count, username ?? userId, sessionId, requeued);
                }
            }
        }

        /// <summary>Pause between kept messages shown one after the other as pop-ups - a bit
        /// longer than the ~3.3 s the apps show one for.</summary>
        private static readonly TimeSpan PopupSpacing = TimeSpan.FromSeconds(4.5);

        private static bool IsSharedTvSessionId(ISessionManager sessionManager, string sessionId)
        {
            if (string.IsNullOrEmpty(sessionId)) return false;
            var session = (sessionManager.Sessions ?? Enumerable.Empty<SessionInfo>()).FirstOrDefault(s => s.Id == sessionId);
            return session != null && IsSharedTvSession(session);
        }

        private async Task TryDeliverOfflineMessageAsync(
            ISessionManager sessionManager, OfflineMessageRecord message, string userId, string username,
            List<string> sessionIds, List<OfflineMessageRecord> undelivered)
        {
            try
            {
                var command = new MessageCommand
                {
                    Header = message.Header,
                    Text = message.Text,
                    TimeoutMs = message.TimeoutMs
                };
                // First session that takes it wins (once per device - see SessionsForSameDevice).
                Exception lastError = null;
                var sent = false;
                foreach (var sessionId in sessionIds)
                {
                    try
                    {
                        await SendMessageToSessionAsync(sessionManager, sessionId, command).ConfigureAwait(false);
                        sent = true;
                        break;
                    }
                    catch (Exception ex) { lastError = ex; }
                }
                if (!sent) throw lastError ?? new InvalidOperationException("no session");
                // Counted as delivered as soon as the send itself succeeded - before the
                // history update below, so a problem there can never cause a re-queue (and a
                // duplicate delivery on the next login).
                undelivered.Remove(message);

                if (!string.IsNullOrEmpty(message.HistoryEntryId))
                {
                    _store.UpdateHistoryDelivery(message.HistoryEntryId, userId, new DeliveryRecord
                    {
                        UserId = userId,
                        Username = username ?? userId,
                        Status = DeliveryStatus.Delivered.ToString()
                    });
                }

                _logger.Info("EmbyCast: delivered queued offline message '{0}' to {1}", message.Header, username);
            }
            catch (Exception ex)
            {
                _logger.Warn("EmbyCast: failed to deliver offline message to {0}: {1}", username, ex.Message);
            }
        }
    }
}
