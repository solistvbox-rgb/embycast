using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EmbyCast.Plugin.Models;
using EmbyCast.Plugin.Services;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Services;

namespace EmbyCast.Plugin.Api
{
    // =====================================================================
    // Request / response DTOs
    // =====================================================================

    public class SendResultDto
    {
        public int Delivered { get; set; }
        public int Pending { get; set; }
        public int Failed { get; set; }
        public string HistoryEntryId { get; set; }
        public string Error { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Send", "POST", Summary = "Send an instant message")]
    public class SendInstant : IReturn<SendResultDto>
    {
        public string Header { get; set; }
        public string Text { get; set; }
        public int TimeoutMs { get; set; }
        /// <summary>"Active" | "All" | "Specific"</summary>
        public string RecipientMode { get; set; } = "Active";
        public List<string> UserIds { get; set; } = new List<string>();
        /// <summary>Selected user-group ids (see Models.UserGroup) - only meaningful when
        /// RecipientMode is "Specific". Resolved to member user ids at send time.</summary>
        public List<string> GroupIds { get; set; } = new List<string>();
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Schedule", "POST", Summary = "Schedule a message for a future date/time")]
    public class CreateScheduled : IReturn<ScheduledMessageRecord>
    {
        public string Header { get; set; }
        public string Text { get; set; }
        public int TimeoutMs { get; set; }
        public DateTime SendAtUtc { get; set; }
        public string RecipientMode { get; set; } = "All";
        public List<string> UserIds { get; set; } = new List<string>();
        public List<string> GroupIds { get; set; } = new List<string>();
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Schedule", "GET", Summary = "List pending scheduled messages")]
    public class GetScheduled : IReturn<List<ScheduledMessageRecord>> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Schedule/{Id}", "DELETE", Summary = "Cancel a pending scheduled message")]
    public class CancelScheduled : IReturn<object>
    {
        public string Id { get; set; }
    }

    // POST rather than PUT, same reasoning as UpdateGroup below.
    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Schedule/{Id}", "POST", Summary = "Update a still-pending scheduled message")]
    public class UpdateScheduled : IReturn<ScheduledMessageRecord>
    {
        public string Id { get; set; }
        public string Header { get; set; }
        public string Text { get; set; }
        public int TimeoutMs { get; set; }
        public DateTime SendAtUtc { get; set; }
        public string RecipientMode { get; set; } = "All";
        public List<string> UserIds { get; set; } = new List<string>();
        public List<string> GroupIds { get; set; } = new List<string>();
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Timer/Start", "POST", Summary = "Start a countdown/timer broadcast")]
    public class StartTimer : IReturn<TimerStatusDto>
    {
        public string Header { get; set; }
        public string TextTemplate { get; set; }
        public int TotalMinutes { get; set; }
        public List<int> PresetMinutes { get; set; } = new List<int>();
        /// <summary>"None" | "RestartServer" | "ShutdownServer"</summary>
        public string PostAction { get; set; } = "None";
        public string RecipientMode { get; set; } = "Active";
        public List<string> UserIds { get; set; } = new List<string>();
        public List<string> GroupIds { get; set; } = new List<string>();
        public int TimeoutMs { get; set; }
        /// <summary>Optional. When set (and in the future), the timer is stored as pending and
        /// only actually starts once this UTC time is reached, instead of immediately - the
        /// "Start later" checkbox on the dashboard. Null/omitted (the default) preserves the
        /// original "start right now" behavior.</summary>
        public DateTime? ScheduledStartUtc { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Timer/Cancel", "POST", Summary = "Cancel the active countdown/timer")]
    public class CancelTimer : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Timer/Status", "GET", Summary = "Get the active countdown/timer status")]
    public class GetTimerStatus : IReturn<TimerStatusDto> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/MediaNews/Send", "POST", Summary = "Build and send the media news broadcast now")]
    public class SendMediaNews : IReturn<MediaNewsSendResult>
    {
        public int LookbackDays { get; set; } = 7;
        public List<string> LibraryIds { get; set; } = new List<string>();
        public string RecipientMode { get; set; } = "All";
        public List<string> UserIds { get; set; } = new List<string>();
        public List<string> GroupIds { get; set; } = new List<string>();
        public string Header { get; set; }
        public string Language { get; set; } = "en";
        /// <summary>Independent flags - see PluginConfiguration.MediaNewsIncludeNewSeries
        /// / MediaNewsIncludeNewEpisodes. Both, either, or neither may be true.</summary>
        public bool IncludeNewSeries { get; set; } = true;
        public bool IncludeNewEpisodes { get; set; } = false;
        public string EpisodeTemplate { get; set; }
        /// <summary>"Send only to web-browser sessions" - see DeliveryService.IsWebSession.
        /// Offered only for Media News (long messages non-web clients often display badly). A user
        /// active only on a non-web client is kept for offline delivery instead of being skipped,
        /// so the message arrives once they open a browser - see DeliveryService.SendAsync.</summary>
        public bool WebOnly { get; set; } = false;
    }

    public class MediaNewsPreviewDto
    {
        public string Text { get; set; }
        public bool Empty { get; set; }
        public int MovieCount { get; set; }
        public int SeriesCount { get; set; }
        public int EpisodeCount { get; set; }
        public string Error { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/MediaNews/Preview", "POST", Summary = "Build the media news message text without sending it")]
    public class PreviewMediaNews : IReturn<MediaNewsPreviewDto>
    {
        public int LookbackDays { get; set; } = 7;
        public List<string> LibraryIds { get; set; } = new List<string>();
        public string Header { get; set; }
        public string Language { get; set; } = "en";
        public bool IncludeNewSeries { get; set; } = true;
        public bool IncludeNewEpisodes { get; set; } = false;
        public string EpisodeTemplate { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/MediaNews/PreviewSaved", "POST", Summary = "Build the media news message text from the currently SAVED settings, ignoring any unsaved changes in the form above")]
    public class PreviewSavedMediaNews : IReturn<MediaNewsPreviewDto>
    {
        public string Language { get; set; } = "en";
    }

    public class MediaNewsAutoStatusDto
    {
        public bool Enabled { get; set; }
        /// <summary>Day/Hour/Minute here are UTC, same as PluginConfiguration.MediaNewsAutoSendDay
        /// /Hour/Minute - the dashboard converts to/from the admin's local time (app.js
        /// localDayTimeToUtc/utcDayTimeToLocal); nothing server-side deals in local time.</summary>
        public DayOfWeek Day { get; set; }
        public int Hour { get; set; }
        public int Minute { get; set; }
        public DateTime? LastSentUtc { get; set; }
        public DateTime NextRunUtc { get; set; }
        /// <summary>Echoes the currently-saved MediaNewsHeader/MediaNewsRecipientMode/
        /// MediaNewsLookbackDays, purely so the dashboard's "upcoming auto-send" card can show
        /// them without relying on possibly-stale/unsaved values from the form fields above -
        /// those are shared, single instances of Header/Days/etc. used by both the manual send
        /// and the auto-send sections, so what's currently in them may not match what's actually
        /// saved and about to run.</summary>
        public string Header { get; set; }
        /// <summary>"Active" | "All" | "Specific" - see PluginConfiguration.MediaNewsRecipientMode.</summary>
        public string RecipientMode { get; set; }
        public int LookbackDays { get; set; }
        /// <summary>Echoes MediaNewsIncludeNewSeries/MediaNewsIncludeNewEpisodes so the
        /// dashboard's preview of the SAVED auto-send job (app.js
        /// buildMediaNewsStructurePreviewText) doesn't depend on unsaved form checkboxes.</summary>
        public bool IncludeNewSeries { get; set; }
        public bool IncludeNewEpisodes { get; set; }
        /// <summary>True when at least one saved library (MediaNewsLibraryIdsCsv) is typed
        /// "movies" or "mixed"/unset, i.e. could contribute a movie. Lets the preview (app.js
        /// buildMediaNewsStructurePreviewTextFromStatus) leave out "New Movies" when only TV
        /// libraries are selected.</summary>
        public bool HasMovieLibrarySelected { get; set; }
        /// <summary>Same as HasMovieLibrarySelected above, but for series/episodes: true when at
        /// least one saved library is typed "tvshows" or "mixed"/unset. A library typed "movies"
        /// can never contain a Series/Episode item, so "New TV Shows"/"New Episodes" should not
        /// be shown in the structural preview just because the "Series entries" checkboxes are
        /// on and SOME library (possibly movies-only) is selected.</summary>
        public bool HasSeriesLibrarySelected { get; set; }
        /// <summary>Echoes MediaNewsAutoWebOnly, same reasoning as Header/RecipientMode/
        /// LookbackDays above - lets the dashboard's "upcoming auto-send" card show whether the
        /// SAVED job is web-browser-only, without relying on the (possibly different, unsaved)
        /// "Send only to web-browser sessions" checkbox currently sitting in the form above.</summary>
        public bool WebOnly { get; set; }
        /// <summary>Set only when Post(SaveMediaNewsAutoConfig) rejects the request (e.g. Header
        /// or EpisodeTemplate too long) - nothing is saved then. Still a 200 response, like every
        /// "Error" field in this file.</summary>
        public string Error { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/MediaNews/AutoStatus", "GET", Summary = "Get auto-send status and next scheduled run")]
    public class GetMediaNewsAutoStatus : IReturn<MediaNewsAutoStatusDto> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/MediaNews/AutoConfig", "POST", Summary = "Save automatic media-news send settings")]
    public class SaveMediaNewsAutoConfig : IReturn<MediaNewsAutoStatusDto>
    {
        public bool Enabled { get; set; }
        /// <summary>UTC, already converted client-side from the admin's local wall-clock
        /// weekday/time - see PluginConfiguration.MediaNewsAutoSendDay.</summary>
        public DayOfWeek Day { get; set; } = DayOfWeek.Friday;
        public int Hour { get; set; } = 18;
        public int Minute { get; set; }
        public int LookbackDays { get; set; } = 7;
        public string LibraryIdsCsv { get; set; } = "";
        public string RecipientMode { get; set; } = "All";
        public string SpecificUserIdsCsv { get; set; } = "";
        public string SpecificGroupIdsCsv { get; set; } = "";
        public bool SkipWhenEmpty { get; set; } = true;
        public string Header { get; set; } = "What's New";
        public bool IncludeNewSeries { get; set; } = true;
        public bool IncludeNewEpisodes { get; set; } = false;
        public string EpisodeTemplate { get; set; }
        /// <summary>"Send only to web-browser sessions" for the recurring weekly job - see
        /// PluginConfiguration.MediaNewsAutoWebOnly's doc comment.</summary>
        public bool WebOnly { get; set; } = false;
        /// <summary>Dashboard language at the time of saving - stored as
        /// PluginConfiguration.Language, the language of the weekly job's texts.</summary>
        public string Language { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Libraries", "GET", Summary = "List libraries (virtual folders) for the media-news filter")]
    public class GetLibraries : IReturn<List<LibraryOption>> { }

    public class ActiveSessionDto
    {
        public string SessionId { get; set; }
        public string UserId { get; set; }
        public string UserName { get; set; }
        public string Client { get; set; }
        public string DeviceName { get; set; }
        public string NowPlaying { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Sessions/Active", "GET", Summary = "List active sessions, including now-playing title")]
    public class GetActiveSessions : IReturn<List<ActiveSessionDto>> { }

    public class UserOptionDto
    {
        public string Id { get; set; }
        public string Name { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Users/All", "GET", Summary = "List all users for the recipient checkbox list")]
    public class GetAllUsers : IReturn<List<UserOptionDto>> { }

    // ---- User groups ---------------------------------------------------

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Groups", "GET", Summary = "List all user groups")]
    public class GetGroups : IReturn<List<UserGroup>> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Groups", "POST", Summary = "Create a new user group")]
    public class CreateGroup : IReturn<UserGroup>
    {
        public string Name { get; set; }
        public List<string> UserIds { get; set; } = new List<string>();
    }

    // POST rather than PUT, like every other write endpoint of this plugin.
    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Groups/{Id}", "POST", Summary = "Rename a user group and/or replace its member list")]
    public class UpdateGroup : IReturn<UserGroup>
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public List<string> UserIds { get; set; } = new List<string>();
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Groups/{Id}", "DELETE", Summary = "Delete a user group")]
    public class DeleteGroup : IReturn<object>
    {
        public string Id { get; set; }
    }

    // ---- System Message -------------------------------------------------------

    public class SystemMessagesDto
    {
        public List<SystemNotificationEntry> Entries { get; set; } = new List<SystemNotificationEntry>();
        /// <summary>Administrators that can be chosen as recipients.</summary>
        public List<UserOptionDto> Administrators { get; set; } = new List<UserOptionDto>();
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/SystemMessages", "GET", Summary = "List System Message entries and the administrators that can receive them")]
    public class GetSystemMessages : IReturn<SystemMessagesDto> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/SystemMessages", "POST", Summary = "Create (no Id) or update a System Message entry")]
    public class SaveSystemMessage : IReturn<object>
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool Enabled { get; set; } = true;
        public string DisplayMode { get; set; }
        public List<string> EventIds { get; set; } = new List<string>();
        public List<string> RecipientUserIds { get; set; } = new List<string>();
        public bool LimitUsers { get; set; }
        public List<string> UserFilterIds { get; set; } = new List<string>();
        public List<string> UserFilterGroupIds { get; set; } = new List<string>();
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/SystemMessages/{Id}", "DELETE", Summary = "Delete a System Message entry")]
    public class DeleteSystemMessage : IReturn<object>
    {
        public string Id { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/SystemMessages/{Id}/Test", "POST", Summary = "Send a test System Message to the entry's administrators")]
    public class TestSystemMessage : IReturn<object>
    {
        public string Id { get; set; }
        /// <summary>Dashboard language - the test text is written in it.</summary>
        public string Language { get; set; }
    }

    // ---- Welcome message: save Enabled/Header/Text ------------------------

    /// <summary>Saves the Welcome message fields with server-side length validation (too long
    /// Header rejected, too long Text truncated) - Emby's generic updatePluginConfiguration() has
    /// no per-field validation and would overwrite the whole configuration.</summary>
    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Welcome/Save", "POST", Summary = "Save the welcome message (enabled/header/text)")]
    public class SaveWelcomeMessage : IReturn<WelcomeMessageDto>
    {
        public bool Enabled { get; set; }
        public string Header { get; set; }
        public string Text { get; set; }
        /// <summary>Also stores PluginConfiguration.Language (as does saving the Media News
        /// auto-send settings): the weekly Media News job uses it for its texts.</summary>
        public string Language { get; set; }
    }

    public class WelcomeMessageDto
    {
        public bool Enabled { get; set; }
        public string Header { get; set; }
        public string Text { get; set; }
        /// <summary>Set (only) when the request is rejected - e.g. Header over its length limit -
        /// instead of anything being persisted. Same "Error field, still 200 OK" convention as
        /// SendResultDto.Error elsewhere in this file.</summary>
        public string Error { get; set; }
    }

    // ---- Welcome message: bulk-mark existing users -----------------------

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Welcome/MarkExisting", "POST", Summary = "Marks every current user as already welcomed, without sending them the welcome message - so only users created from now on receive it automatically")]
    public class MarkExistingUsersWelcomed : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Welcome/MarkExistingStatus", "GET", Summary = "Reads back when \"Mark existing users\" was last run and how many users were marked, if ever - backs the persistent dashboard hint (as opposed to POST MarkExisting, which performs the action itself)")]
    public class GetMarkExistingUsersWelcomedStatus : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Welcome/UnmarkAll", "POST", Summary = "Clears the welcomed-users list and turns off \"Enable welcome message\" (so nothing is sent until the admin turns it back on) - every current user will then receive the welcome message again once re-enabled, the next time each of them logs in")]
    public class UnmarkAllWelcomed : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Welcome/UnmarkExistingStatus", "GET", Summary = "Reads back when \"Reset welcomed users\" was last run and how many users were affected, if ever - backs the persistent dashboard hint (as opposed to POST UnmarkAll, which performs the action itself)")]
    public class GetUnmarkExistingWelcomedStatus : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Welcome/Users", "GET", Summary = "Welcome status of every Emby user: Shown, Held (kept until the app is in use), Sent (shown status unknown), Marked (marked as welcomed, nothing sent), Welcomed (welcomed before 1.4.0, no details) or None")]
    public class GetWelcomeUsers : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Welcome/User", "POST", Summary = "Per-user welcome action: Action \"Reset\" (gets the welcome message again at the next login) or \"Mark\" (marked as welcomed without sending anything)")]
    public class SetWelcomeUser : IReturn<object>
    {
        public string UserId { get; set; }
        /// <summary>"Reset" | "Mark"</summary>
        public string Action { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/History", "GET", Summary = "List sent-message history with delivery status")]
    public class GetHistory : IReturn<List<HistoryEntry>> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/History/{Id}/Users/{UserId}", "DELETE", Summary = "Cancel the kept delivery of a history entry to one user - everyone else still gets it")]
    public class CancelHistoryDelivery : IReturn<object>
    {
        public string Id { get; set; }
        public string UserId { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/History/{Id}", "DELETE", Summary = "Dismiss a history entry")]
    public class DismissHistory : IReturn<object>
    {
        public string Id { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/History/ClearAll", "POST", Summary = "Clear the entire message history")]
    public class ClearAllHistory : IReturn<object> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Stats", "GET", Summary = "Small summary counters for the dashboard header")]
    public class GetStats : IReturn<StatsDto> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/CheckUpdate", "POST", Summary = "Force a fresh GitHub check for the latest plugin release, bypassing the cache - used by the manual \"Check for Updates\" button, which should always reflect the current state when explicitly clicked")]
    public class CheckUpdate : IReturn<UpdateCheckResult> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/CheckUpdate/Cached", "GET", Summary = "Read-only update check for the dashboard's silent per-page-load badge - reads UpdateChecker's existing cache (see CacheTtl) and never invalidates it, unlike POST CheckUpdate")]
    public class GetCachedUpdateCheck : IReturn<UpdateCheckResult> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/InstallUpdate", "POST", Summary = "Download and atomically install the latest plugin release")]
    public class InstallUpdate : IReturn<InstallUpdateResult> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/PluginVersion", "GET", Summary = "The plugin version actually running on the server right now - lightweight, no GitHub call (unlike CheckUpdate). Used by the dashboard to detect a stale cached copy of config.html/config.js and force a fresh reload.")]
    public class GetPluginVersion : IReturn<PluginVersionDto> { }

    public class PluginVersionDto
    {
        public string Version { get; set; }
        /// <summary>Version of the dashboard shell (config.html + config.js) this plugin build
        /// expects - see EmbyCastApi.ShellVersion. The shell compares it with its own
        /// SHELL_VERSION and asks the admin to clear the browser cache if it is older.</summary>
        public int ShellVersion { get; set; }
    }

    // ---- Dashboard content behind the stable shell -------------------------------
    // config.html/config.js are only a loader shell (see their header comments): Emby caches plugin
    // pages under a URL that carries only the SERVER version, so browsers kept running stale
    // dashboards after plugin updates. The shell fetches the real markup and controller from these
    // two endpoints with ?v=<plugin version>, i.e. a new URL for every plugin version. V is not
    // read by the server - it only makes each version's URL unique.

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Client/Page", "GET", Summary = "Dashboard markup (app.html) for the config page shell")]
    public class GetClientPage : IReturn<object>
    {
        public string V { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Client/Script", "GET", Summary = "Dashboard controller (app.js) for the config page shell")]
    public class GetClientScript : IReturn<object>
    {
        public string V { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Client/Strings", "GET", Summary = "Dashboard texts of one language (strings.<lang>.json)")]
    public class GetClientStrings : IReturn<object>
    {
        /// <summary>One of the dashboard languages except "en", which is built into app.js.</summary>
        public string Lang { get; set; }
    }

    public class StatsDto
    {
        public int PendingOfflineMessages { get; set; }
        public int PendingScheduledMessages { get; set; }
        public bool TimerActive { get; set; }
    }

    // ---- Scheduled Cleanup ----------------------------------------------------

    public class CleanupStatsDto
    {
        public long TotalFileBytes { get; set; }
        public int HistoryCount { get; set; }
        public long HistoryBytes { get; set; }
        public int OfflineQueueCount { get; set; }
        public long OfflineQueueBytes { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Cleanup/Stats", "GET", Summary = "Storage size breakdown for the 'Geplante Reinigung' card")]
    public class GetCleanupStats : IReturn<CleanupStatsDto> { }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Cleanup/PurgeOffline", "POST", Summary = "'Alle nicht zugestellten Nachrichten löschen' - immediately expire every currently queued offline message")]
    public class PurgeOfflineNow : IReturn<object> { }

    /// <summary>Which MessageOrigin categories "History sofort löschen" (and the automatic
    /// Feld-2 purge) should affect - mirrors PluginConfiguration.HistoryCleanupInclude*.</summary>
    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Cleanup/PurgeHistory", "POST", Summary = "'History sofort löschen' - immediately delete history entries of the given message types")]
    public class PurgeHistoryNow : IReturn<object>
    {
        public bool IncludeInstant { get; set; } = true;
        public bool IncludeScheduled { get; set; } = true;
        public bool IncludeTimer { get; set; } = true;
        public bool IncludeMediaNews { get; set; } = true;
        public bool IncludeWelcome { get; set; } = true;
        public bool IncludeOffline { get; set; } = true;
        public bool IncludeSystem { get; set; } = true;
    }

    // ---- Targeted settings writes -------------------------------------------
    // These replace the dashboard's former use of Emby's generic updatePluginConfiguration(),
    // which posted back the ENTIRE PluginConfiguration as it was when the page was loaded -
    // silently reverting anything changed since by another tab or another endpoint (e.g. Media
    // News auto-send or Welcome settings). Each route below writes only its own fields, via
    // Plugin.MutateConfiguration.

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Cleanup/Settings", "POST", Summary = "Save the 'Geplante Reinigung' retention settings (days, max entries, included message types)")]
    public class SaveCleanupSettings : IReturn<object>
    {
        public int OfflineMessageMaxAgeDays { get; set; } = 7;
        public int HistoryMaxAgeDays { get; set; } = 14;
        public int HistoryMaxEntries { get; set; } = 300;
        public bool IncludeInstant { get; set; } = true;
        public bool IncludeScheduled { get; set; } = true;
        public bool IncludeTimer { get; set; } = true;
        public bool IncludeMediaNews { get; set; } = true;
        public bool IncludeWelcome { get; set; } = true;
        public bool IncludeOffline { get; set; } = true;
        public bool IncludeSystem { get; set; } = true;
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Cleanup/Enabled", "POST", Summary = "Turn the automatic daily cleanup pass on or off")]
    public class SaveCleanupEnabled : IReturn<object>
    {
        public bool Enabled { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/TileOrder", "POST", Summary = "Save the dashboard tile order")]
    public class SaveTileOrder : IReturn<object>
    {
        public string TileOrderCsv { get; set; }
    }

    [Authenticated(Roles = "Admin")]
    [Route("/EmbyCast/Settings", "POST", Summary = "Save the Settings tile (log level, offline delivery)")]
    public class SaveSettings : IReturn<object>
    {
        /// <summary>Nothing | ErrorsOnly | ErrorsAndWarnings | Verbose - see EmbyCastLogLevels.</summary>
        public string LogLevel { get; set; }
        public bool OfflineDeliveryEnabled { get; set; } = true;
        /// <summary>Default | Accent | Neutral | Pastel. Null keeps the saved value.</summary>
        public string TileColorScheme { get; set; }
        /// <summary>Tiles changed on top of the scheme. Null keeps the saved value.</summary>
        public List<TileColorDto> TileColors { get; set; }
        /// <summary>"Offer beta versions". Null keeps the saved value.</summary>
        public bool? IncludePreReleases { get; set; }
    }

    public class TileColorDto
    {
        public string Key { get; set; }
        /// <summary>"#rrggbb"</summary>
        public string Color { get; set; }
    }

    // =====================================================================
    // Service implementation
    //
    // Note on authorization: every route above is decorated with
    // [Authenticated(Roles = "Admin")], which is Emby's built-in, SDK-supported way of
    // requiring an authenticated session whose user has the Administrator flag before the
    // method below is even invoked - unauthorized/non-admin calls never reach this class.
    // No extra manual permission check is required inside the methods themselves.
    // =====================================================================

    public class EmbyCastApi : IService, IRequiresRequest
    {
        public IRequest Request { get; set; }

        // Bare "Plugin" resolves to EmbyCast.Plugin.Plugin here (this class lives in the
        // EmbyCast.Plugin.Api sub-namespace).
        private static Plugin P => Plugin.Instance;

        // ---- Text length limits ---------------------------------------------------------
        // Headers, the episode template and group names are short identifiers: too long values
        // are REJECTED (a cut-off header looks broken, a cut template could break a {token}).
        // Message texts are free-form: too long values are silently TRUNCATED rather than
        // blocking a broadcast. Rejections use this file's "Error field, still HTTP 200"
        // convention (see e.g. MediaNewsSendResult.Error).
        private const int MaxHeaderLength = 80;
        internal const int MaxMessageTextLength = 500;
        private const int MaxEpisodeTemplateLength = 200;
        private const int MaxGroupNameLength = 80;

        /// <summary>Cuts to at most maxLength UTF-16 code units without splitting a surrogate
        /// pair: characters outside the Basic Multilingual Plane (most emoji) take two code units,
        /// and cutting between them left a lone high surrogate - invalid UTF-16 that clients
        /// render as a replacement character or reject.</summary>
        internal static string TruncateText(string text, int maxLength)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLength) return text;
            var cut = maxLength;
            if (cut > 0 && char.IsHighSurrogate(text[cut - 1])) cut--;
            return text.Substring(0, cut);
        }

        private static string HeaderTooLongError =>
            $"Header must be {MaxHeaderLength} characters or fewer.";

        // ---- Input validation (M5/M7/M8) ---------------------------------------------------
        // Same limits the dashboard's own inputs use (timer-total max=1440); LookbackDays is
        // allowed up to MediaNewsService.MaxLookbackDays (more than the dashboard's max=90), so
        // no previously saved value is rejected. Invalid values are rejected with the usual
        // "Error field, still HTTP 200" response instead of being stored or silently replaced.
        private const int MaxTimerMinutes = 1440;
        private const int MaxLookbackDays = MediaNewsService.MaxLookbackDays;

        private static string LookbackError =>
            $"Lookback days must be between 1 and {MaxLookbackDays}.";

        /// <summary>Strict, case-insensitive enum parse by NAME only. Enum.TryParse would also
        /// accept any number ("7") and yield an undefined enum value, which then silently fell
        /// into whichever branch the caller happened to check last. Null/blank means "not
        /// specified" and yields <paramref name="fallback"/>; anything else unknown fails.</summary>
        private static bool TryParseEnumName<T>(string value, T fallback, out T result) where T : struct
        {
            result = fallback;
            if (string.IsNullOrWhiteSpace(value)) return true;
            var trimmed = value.Trim();
            foreach (T candidate in Enum.GetValues(typeof(T)))
            {
                if (string.Equals(candidate.ToString(), trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    result = candidate;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Same range as the dashboard's timeout inputs (0-600 seconds, sent as ms).
        /// 0 = the client's default behavior (no auto-dismiss).</summary>
        private const int MaxTimeoutMs = 600000;

        private static string TimeoutError =>
            $"Timeout must be between 0 and {MaxTimeoutMs / 1000} seconds.";

        private static bool IsValidTimeout(int timeoutMs) => timeoutMs >= 0 && timeoutMs <= MaxTimeoutMs;

        private static string InvalidModeError(string value) =>
            $"Unknown recipient mode '{value}' (expected Active, All or Specific).";

        /// <summary>All *Utc request fields are documented as UTC, but the JSON binder hands them
        /// over with whatever Kind the incoming string implied: "...Z" may arrive as Local
        /// (converted to server time), a string without offset as Unspecified. Comparing those
        /// against DateTime.UtcNow shifted the send time by the server's UTC offset. Local is
        /// converted properly; Unspecified is taken at its word as UTC, per the API contract.</summary>
        private static DateTime ToUtc(DateTime value)
        {
            switch (value.Kind)
            {
                case DateTimeKind.Utc: return value;
                case DateTimeKind.Local: return value.ToUniversalTime();
                default: return DateTime.SpecifyKind(value, DateTimeKind.Utc);
            }
        }

        public async Task<object> Post(SendInstant request)
        {
            if (!string.IsNullOrEmpty(request.Header) && request.Header.Length > MaxHeaderLength)
                return new SendResultDto { Error = HeaderTooLongError };

            if (!IsValidTimeout(request.TimeoutMs))
                return new SendResultDto { Error = TimeoutError };
            if (!TryParseEnumName(request.RecipientMode, RecipientMode.Active, out var mode))
                return new SendResultDto { Error = InvalidModeError(request.RecipientMode) };
            var outcome = await P.Delivery.SendAsync(
                request.Header, TruncateText(request.Text, MaxMessageTextLength), request.TimeoutMs, mode, request.UserIds, MessageOrigin.Instant,
                specificGroupIds: request.GroupIds,
                holdUnlessInUse: true
            ).ConfigureAwait(false);
            return ToDto(outcome);
        }

        public object Post(CreateScheduled request)
        {
            if (!string.IsNullOrEmpty(request.Header) && request.Header.Length > MaxHeaderLength)
                return new { Error = HeaderTooLongError };
            if (request.SendAtUtc == default(DateTime))
                return new { Error = "SendAtUtc is required." };
            if (!IsValidTimeout(request.TimeoutMs))
                return new { Error = TimeoutError };
            if (!TryParseEnumName(request.RecipientMode, RecipientMode.All, out var mode))
                return new { Error = InvalidModeError(request.RecipientMode) };

            var record = new ScheduledMessageRecord
            {
                Header = request.Header,
                Text = TruncateText(request.Text, MaxMessageTextLength),
                TimeoutMs = request.TimeoutMs,
                SendAtUtc = ToUtc(request.SendAtUtc),
                RecipientMode = mode.ToString(),
                SpecificUserIds = request.UserIds ?? new List<string>(),
                SpecificGroupIds = request.GroupIds ?? new List<string>()
            };
            return P.Store.AddScheduled(record);
        }

        public object Get(GetScheduled request) => P.Store.GetScheduled();

        // Returns null (200 OK, empty body) if the message no longer exists - e.g. it already
        // fired or was cancelled from another tab - same "not found" contract as
        // Post(UpdateGroup); the dashboard's .scheduled-create handler checks for this.
        public object Post(UpdateScheduled request)
        {
            if (!string.IsNullOrEmpty(request.Header) && request.Header.Length > MaxHeaderLength)
                return new { Error = HeaderTooLongError };
            if (request.SendAtUtc == default(DateTime))
                return new { Error = "SendAtUtc is required." };
            if (!IsValidTimeout(request.TimeoutMs))
                return new { Error = TimeoutError };
            if (!TryParseEnumName(request.RecipientMode, RecipientMode.All, out var mode))
                return new { Error = InvalidModeError(request.RecipientMode) };

            return P.Store.UpdateScheduled(
                request.Id, request.Header, TruncateText(request.Text, MaxMessageTextLength), request.TimeoutMs, ToUtc(request.SendAtUtc),
                mode.ToString(), request.UserIds, request.GroupIds);
        }

        public object Delete(CancelScheduled request)
        {
            var ok = P.Store.CancelScheduled(request.Id);
            return new { Success = ok };
        }

        public object Post(StartTimer request)
        {
            // Only one timer at a time: a new Start/Schedule is refused with a clear message
            // instead of replacing a running or pending one. This is a quick pre-check; the
            // atomic check is MessageStore.TryClaimTimerSlot (via TimerService), and the
            // InvalidOperationException catch below covers two near-simultaneous requests.
            if (!string.IsNullOrEmpty(request.Header) && request.Header.Length > MaxHeaderLength)
                return new { Error = HeaderTooLongError };

            // Validated up front so TimerService's own ArgumentException guard (totalMinutes > 0)
            // is never what reports a bad value - that used to surface as an HTTP 500.
            if (request.TotalMinutes < 1 || request.TotalMinutes > MaxTimerMinutes)
                return new { Success = false, Error = $"Countdown length must be between 1 and {MaxTimerMinutes} minutes." };
            if (!IsValidTimeout(request.TimeoutMs))
                return new { Success = false, Error = TimeoutError };
            if (!TryParseEnumName(request.PostAction, PostTimerAction.None, out var postAction))
                return new { Success = false, Error = $"Unknown post-timer action '{request.PostAction}'." };
            if (!TryParseEnumName(request.RecipientMode, RecipientMode.Active, out var mode))
                return new { Success = false, Error = InvalidModeError(request.RecipientMode) };

            if (P.Timer.HasActiveOrPendingTimer())
                return new { Success = false, AlreadyExists = true };

            var textTemplate = TruncateText(request.TextTemplate, MaxMessageTextLength);
            var scheduledStartUtc = request.ScheduledStartUtc.HasValue ? ToUtc(request.ScheduledStartUtc.Value) : (DateTime?)null;

            try
            {
                if (scheduledStartUtc.HasValue && scheduledStartUtc.Value > DateTime.UtcNow)
                {
                    return P.Timer.ScheduleTimer(
                        request.Header, textTemplate, request.TotalMinutes,
                        request.PresetMinutes, postAction, mode, request.UserIds,
                        scheduledStartUtc.Value, request.TimeoutMs, request.GroupIds);
                }

                // ScheduledStartUtc omitted, or set to a time that's already in the past (e.g.
                // clock skew between browser and server, or a stale form) - gracefully falls back
                // to starting immediately rather than erroring.
                return P.Timer.StartTimer(
                    request.Header, textTemplate, request.TotalMinutes,
                    request.PresetMinutes, postAction, mode, request.UserIds, request.TimeoutMs, request.GroupIds);
            }
            catch (InvalidOperationException)
            {
                return new { Success = false, AlreadyExists = true };
            }
            catch (ArgumentException ex)
            {
                // Backstop only - the checks above should already have caught any bad argument.
                return new { Success = false, Error = ex.Message };
            }
        }

        public object Post(CancelTimer request)
        {
            var ok = P.Timer.CancelTimer();
            return new { Success = ok };
        }

        public object Get(GetTimerStatus request) => P.Timer.GetStatus();

        public async Task<object> Post(SendMediaNews request)
        {
            if (!string.IsNullOrEmpty(request.Header) && request.Header.Length > MaxHeaderLength)
                return new MediaNewsSendResult { Error = HeaderTooLongError };
            if (!string.IsNullOrEmpty(request.EpisodeTemplate) && request.EpisodeTemplate.Length > MaxEpisodeTemplateLength)
                return new MediaNewsSendResult { Error = $"Episode template must be {MaxEpisodeTemplateLength} characters or fewer." };
            if (request.LookbackDays < 1 || request.LookbackDays > MaxLookbackDays)
                return new MediaNewsSendResult { Error = LookbackError };
            if (!TryParseEnumName(request.RecipientMode, RecipientMode.Active, out var mode))
                return new MediaNewsSendResult { Error = InvalidModeError(request.RecipientMode) };

            var libraryManager = P.ApplicationHost.Resolve<ILibraryManager>();
            if (libraryManager == null)
                return new MediaNewsSendResult { Error = "ILibraryManager not available" };

            // Deliberately does NOT touch/persist P.Configuration here. A manual "Send Media News
            // Now" is a one-off send with whatever is
            // currently in the form and must never silently change what the recurring weekly job
            // (saved only via the separate "Save Auto-send Settings" button below) will send next.
            // If the admin wants the weekly job to use different settings, the intended workflow
            // is to change the fields and explicitly click "Save Auto-send Settings" - not to
            // have a manual send do it as a side effect.
            var digest = P.MediaNews.BuildSinceDays(
                libraryManager, request.LookbackDays, request.LibraryIds,
                request.IncludeNewSeries, request.IncludeNewEpisodes, request.EpisodeTemplate);
            var result = new MediaNewsSendResult
            {
                MovieCount = digest.Movies.Count,
                SeriesCount = digest.Series.Count,
                EpisodeCount = digest.Episodes.Count
            };

            if (digest.IsEmpty)
            {
                result.Skipped = true;
                // "No library selected" gets its own message (shown red in the dashboard as an
                // actionable mistake), separate from the informational "nothing new" case.
                result.NoLibrarySelected = request.LibraryIds == null || request.LibraryIds.Count == 0;
                result.Message = result.NoLibrarySelected
                    ? ServerStrings.Get(request.Language, "serverNoLibrary")
                    : ServerStrings.Get(request.Language, "serverNothingNew");
                return result;
            }

            var header = string.IsNullOrWhiteSpace(request.Header) ? "What's New" : request.Header;
            var language = request.Language;

            // Personalized per recipient: the digest above is built without any user context, so
            // each user's copy is narrowed to the titles they may actually access (library access
            // + parental rating, see MediaNewsResult.FilterForUser) - otherwise a send to "All"
            // would list titles from restricted libraries to everyone. Users with nothing
            // accessible are skipped (counted in NoContent).
            var outcome = await P.Delivery.SendPersonalizedAsync(
                header, mode, request.UserIds, request.GroupIds, request.WebOnly, MessageOrigin.MediaNews,
                user =>
                {
                    var own = digest.FilterForUser(user);
                    return own.IsEmpty ? null : P.MediaNews.ToMessageText(own, language);
                }, holdUnlessInUse: true).ConfigureAwait(false);

            result.SendOutcome = outcome;
            // Series and Episodes are independent (both, either, or neither can be requested),
            // so only mention the parts that were actually requested - showing
            // "0 episode(s)" on every normal send when "New episodes" isn't even checked would
            // just be noise.
            var summaryParts = new List<string> { $"{digest.Movies.Count} movie(s)" };
            if (request.IncludeNewSeries) summaryParts.Add($"{digest.Series.Count} show(s)");
            if (request.IncludeNewEpisodes) summaryParts.Add($"{digest.Episodes.Count} episode(s)");
            var contentSummary = string.Join(", ", summaryParts);
            result.Message = $"Sent ({contentSummary}) - " +
                              $"{outcome.Delivered} delivered, {outcome.Pending} pending, {outcome.Failed} failed" +
                              (outcome.NoContent > 0 ? $", {outcome.NoContent} skipped (nothing new in libraries they can access)." : ".");
            return result;
        }

        /// <summary>Builds the exact message text a "Send Media News Now" click would produce,
        /// without calling DeliveryService - no history entry, no config persistence, no message
        /// actually sent anywhere. Always reflects whatever is currently in the dashboard's form
        /// fields (passed in the request), same as the real send.</summary>
        public object Post(PreviewMediaNews request)
        {
            if (request.LookbackDays < 1 || request.LookbackDays > MaxLookbackDays)
                return new MediaNewsPreviewDto { Error = LookbackError };

            var libraryManager = P.ApplicationHost.Resolve<ILibraryManager>();
            if (libraryManager == null)
                return new MediaNewsPreviewDto { Error = "ILibraryManager not available" };

            var digest = P.MediaNews.BuildSinceDays(
                libraryManager, request.LookbackDays, request.LibraryIds,
                request.IncludeNewSeries, request.IncludeNewEpisodes, request.EpisodeTemplate);

            var dto = new MediaNewsPreviewDto
            {
                Empty = digest.IsEmpty,
                MovieCount = digest.Movies.Count,
                SeriesCount = digest.Series.Count,
                EpisodeCount = digest.Episodes.Count
            };

            if (digest.IsEmpty)
            {
                dto.Text = "";
                return dto;
            }

            var header = string.IsNullOrWhiteSpace(request.Header) ? "What's New" : request.Header;
            dto.Text = "[" + header + "]\n" + P.MediaNews.ToMessageText(digest, request.Language);
            return dto;
        }

        /// <summary>Same idea as Post(PreviewMediaNews) above, but built entirely from the
        /// currently SAVED PluginConfiguration instead of request fields - used by the "upcoming
        /// auto-send" card's own Preview button, which must show what the automatic weekly send
        /// would actually produce right now, not whatever the admin currently has typed/checked
        /// in the (shared, unsaved) form fields above. Read-only, same as PreviewMediaNews - no
        /// config persistence, no history entry, no message sent.</summary>
        public object Post(PreviewSavedMediaNews request)
        {
            var libraryManager = P.ApplicationHost.Resolve<ILibraryManager>();
            if (libraryManager == null)
                return new MediaNewsPreviewDto { Error = "ILibraryManager not available" };

            var config = P.Configuration;
            var libraryIds = string.IsNullOrWhiteSpace(config.MediaNewsLibraryIdsCsv)
                ? new List<string>()
                : config.MediaNewsLibraryIdsCsv.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0).ToList();

            var digest = P.MediaNews.BuildSinceDays(
                libraryManager, config.MediaNewsLookbackDays, libraryIds,
                config.MediaNewsIncludeNewSeries, config.MediaNewsIncludeNewEpisodes, config.MediaNewsEpisodeTemplate);

            var dto = new MediaNewsPreviewDto
            {
                Empty = digest.IsEmpty,
                MovieCount = digest.Movies.Count,
                SeriesCount = digest.Series.Count,
                EpisodeCount = digest.Episodes.Count
            };

            if (digest.IsEmpty)
            {
                dto.Text = "";
                return dto;
            }

            var header = string.IsNullOrWhiteSpace(config.MediaNewsHeader) ? "What's New" : config.MediaNewsHeader;
            dto.Text = "[" + header + "]\n" + P.MediaNews.ToMessageText(digest, request.Language);
            return dto;
        }

        public object Get(GetMediaNewsAutoStatus request)
        {
            var config = P.Configuration;
            var typeFlags = ResolveMediaNewsLibraryTypeFlags(config.MediaNewsLibraryIdsCsv);
            return new MediaNewsAutoStatusDto
            {
                Enabled = config.MediaNewsAutoSendEnabled,
                Day = config.MediaNewsAutoSendDay,
                Hour = config.MediaNewsAutoSendHour,
                Minute = config.MediaNewsAutoSendMinute,
                LastSentUtc = P.Store.GetMediaNewsLastAutoSentUtc(),
                NextRunUtc = MediaNewsAutoScheduler.GetNextOccurrence(
                    DateTime.UtcNow, config.MediaNewsAutoSendDay, config.MediaNewsAutoSendHour, config.MediaNewsAutoSendMinute),
                Header = config.MediaNewsHeader,
                RecipientMode = config.MediaNewsRecipientMode,
                LookbackDays = config.MediaNewsLookbackDays,
                IncludeNewSeries = config.MediaNewsIncludeNewSeries,
                IncludeNewEpisodes = config.MediaNewsIncludeNewEpisodes,
                HasMovieLibrarySelected = typeFlags.HasMovieLibrary,
                HasSeriesLibrarySelected = typeFlags.HasSeriesLibrary,
                WebOnly = config.MediaNewsAutoWebOnly
            };
        }

        public object Post(SaveMediaNewsAutoConfig request)
        {
            if (!string.IsNullOrEmpty(request.Header) && request.Header.Length > MaxHeaderLength)
                return new MediaNewsAutoStatusDto { Error = HeaderTooLongError };
            if (!string.IsNullOrEmpty(request.EpisodeTemplate) && request.EpisodeTemplate.Length > MaxEpisodeTemplateLength)
                return new MediaNewsAutoStatusDto { Error = $"Episode template must be {MaxEpisodeTemplateLength} characters or fewer." };
            // An undefined weekday (e.g. 9) used to be stored as-is: GetLastOccurrence then never
            // matched and fell back to "7 days ago", so auto-send silently never ran.
            if (!Enum.IsDefined(typeof(DayOfWeek), request.Day))
                return new MediaNewsAutoStatusDto { Error = "Day must be a valid weekday." };
            if (request.Hour < 0 || request.Hour > 23 || request.Minute < 0 || request.Minute > 59)
                return new MediaNewsAutoStatusDto { Error = "Time must be between 00:00 and 23:59." };
            if (request.LookbackDays < 1 || request.LookbackDays > MaxLookbackDays)
                return new MediaNewsAutoStatusDto { Error = LookbackError };
            if (!TryParseEnumName(request.RecipientMode, RecipientMode.All, out var autoMode))
                return new MediaNewsAutoStatusDto { Error = InvalidModeError(request.RecipientMode) };

            P.MutateConfiguration(c =>
            {
                c.MediaNewsAutoSendEnabled = request.Enabled;
                c.MediaNewsAutoSendDay = request.Day;
                c.MediaNewsAutoSendHour = request.Hour;
                c.MediaNewsAutoSendMinute = request.Minute;
                c.MediaNewsLookbackDays = request.LookbackDays;
                c.MediaNewsLibraryIdsCsv = request.LibraryIdsCsv ?? "";
                c.MediaNewsRecipientMode = autoMode.ToString();
                c.MediaNewsSpecificUserIdsCsv = request.SpecificUserIdsCsv ?? "";
                c.MediaNewsSpecificGroupIdsCsv = request.SpecificGroupIdsCsv ?? "";
                c.MediaNewsSkipWhenEmpty = request.SkipWhenEmpty;
                c.MediaNewsHeader = string.IsNullOrWhiteSpace(request.Header) ? "What's New" : request.Header;
                c.MediaNewsIncludeNewSeries = request.IncludeNewSeries;
                c.MediaNewsIncludeNewEpisodes = request.IncludeNewEpisodes;
                c.MediaNewsEpisodeTemplate = request.EpisodeTemplate;
                c.MediaNewsAutoWebOnly = request.WebOnly;
                if (!string.IsNullOrEmpty(request.Language)) c.Language = ServerStrings.Normalize(request.Language);
            });
            var config = P.Configuration;

            var typeFlags = ResolveMediaNewsLibraryTypeFlags(config.MediaNewsLibraryIdsCsv);
            return new MediaNewsAutoStatusDto
            {
                Enabled = config.MediaNewsAutoSendEnabled,
                Day = config.MediaNewsAutoSendDay,
                Hour = config.MediaNewsAutoSendHour,
                Minute = config.MediaNewsAutoSendMinute,
                LastSentUtc = P.Store.GetMediaNewsLastAutoSentUtc(),
                NextRunUtc = MediaNewsAutoScheduler.GetNextOccurrence(
                    DateTime.UtcNow, config.MediaNewsAutoSendDay, config.MediaNewsAutoSendHour, config.MediaNewsAutoSendMinute),
                Header = config.MediaNewsHeader,
                RecipientMode = config.MediaNewsRecipientMode,
                LookbackDays = config.MediaNewsLookbackDays,
                IncludeNewSeries = config.MediaNewsIncludeNewSeries,
                IncludeNewEpisodes = config.MediaNewsIncludeNewEpisodes,
                HasMovieLibrarySelected = typeFlags.HasMovieLibrary,
                HasSeriesLibrarySelected = typeFlags.HasSeriesLibrary,
                WebOnly = config.MediaNewsAutoWebOnly
            };
        }

        /// <summary>Which content categories (movies / series) the saved library selection can
        /// contribute, by library content type ("mixed"/unset counts for both). Only used for the
        /// dashboard's auto-send preview, never for the real send. Returns (false, false) when
        /// nothing is selected, the library manager is unavailable or no saved id still matches a
        /// library.</summary>
        private static (bool HasMovieLibrary, bool HasSeriesLibrary) ResolveMediaNewsLibraryTypeFlags(string libraryIdsCsv)
        {
            if (string.IsNullOrWhiteSpace(libraryIdsCsv))
                return (false, false);

            var wanted = new HashSet<string>(
                libraryIdsCsv.Split(',').Select(s => s.Trim()).Where(s => s.Length > 0),
                StringComparer.OrdinalIgnoreCase);
            if (wanted.Count == 0)
                return (false, false);

            var libraryManager = P.ApplicationHost.Resolve<ILibraryManager>();
            if (libraryManager == null)
                return (false, false);

            var hasMovie = false;
            var hasSeries = false;
            foreach (var lib in P.MediaNews.GetLibraries(libraryManager))
            {
                if (string.IsNullOrEmpty(lib.Id) || !wanted.Contains(lib.Id)) continue;
                var type = (lib.ContentType ?? "").Trim().ToLowerInvariant();
                if (type == "movies" || type == "mixed" || type == "") hasMovie = true;
                if (type == "tvshows" || type == "mixed" || type == "") hasSeries = true;
            }
            return (hasMovie, hasSeries);
        }

        public object Get(GetLibraries request)
        {
            var libraryManager = P.ApplicationHost.Resolve<ILibraryManager>();
            return libraryManager == null ? new List<LibraryOption>() : P.MediaNews.GetLibraries(libraryManager);
        }

        public object Get(GetActiveSessions request)
        {
            var sessionManager = P.ApplicationHost.Resolve<ISessionManager>();
            var sessions = sessionManager?.Sessions ?? Enumerable.Empty<SessionInfo>();

            return sessions.Where(s => s.IsActive).Select(s => new ActiveSessionDto
            {
                SessionId = s.Id,
                // Normalized so the dashboard's "now playing" annotation reliably matches the
                // user ids returned by GetAllUsers - see IdNormalization.cs.
                UserId = IdNormalization.Normalize(s.UserId),
                UserName = s.UserName,
                Client = s.Client,
                DeviceName = s.DeviceName,
                NowPlaying = FormatNowPlaying(s)
            }).ToList();
        }

        private static string FormatNowPlaying(SessionInfo session)
        {
            var item = session.NowPlayingItem;
            if (item == null) return null;

            // SeriesName + episode numbering is only populated for TV episodes; for movies
            // (and anything else) we just fall back to the plain item name.
            if (!string.IsNullOrEmpty(item.SeriesName))
            {
                var season = item.ParentIndexNumber;
                var episode = item.IndexNumber;
                if (season.HasValue && episode.HasValue)
                    return $"{item.SeriesName} - S{season.Value:00}E{episode.Value:00} - {item.Name}";
                return $"{item.SeriesName} - {item.Name}";
            }

            return item.Name;
        }

        public object Get(GetAllUsers request)
        {
            var userManager = P.ApplicationHost.Resolve<IUserManager>();
            var users = UserLookup.GetAllUsers(userManager);
            return users.Select(u => new UserOptionDto { Id = IdNormalization.Normalize(u.Id), Name = u.Name })
                        .OrderBy(u => u.Name)
                        .ToList();
        }

        // ---- User groups ---------------------------------------------------

        public object Get(GetGroups request) => P.Store.GetGroups();

        public object Post(CreateGroup request)
        {
            if (!string.IsNullOrEmpty(request.Name) && request.Name.Length > MaxGroupNameLength)
                return new { Error = $"Group name must be {MaxGroupNameLength} characters or fewer." };
            return P.Store.CreateGroup(request.Name, request.UserIds);
        }

        public object Post(UpdateGroup request)
        {
            if (!string.IsNullOrEmpty(request.Name) && request.Name.Length > MaxGroupNameLength)
                return new { Error = $"Group name must be {MaxGroupNameLength} characters or fewer." };
            return P.Store.UpdateGroup(request.Id, request.Name, request.UserIds);
        }

        public object Delete(DeleteGroup request)
        {
            var ok = P.Store.DeleteGroup(request.Id);
            return new { Success = ok };
        }

        // ---- System Message -------------------------------------------------------

        private const int MaxSystemEventIds = 100;
        private const int MaxEventIdLength = 100;

        private List<UserOptionDto> GetAdministrators() =>
            UserLookup.GetAllUsers(P.ApplicationHost.Resolve<IUserManager>())
                .Where(u => u.Policy != null && u.Policy.IsAdministrator)
                .Select(u => new UserOptionDto { Id = IdNormalization.Normalize(u.Id), Name = u.Name })
                .OrderBy(u => u.Name)
                .ToList();

        public object Get(GetSystemMessages request) => new SystemMessagesDto
        {
            Entries = P.Store.GetSystemNotifications(),
            Administrators = GetAdministrators()
        };

        public object Post(SaveSystemMessage request)
        {
            var name = (request.Name ?? "").Trim();
            if (name.Length == 0) return new { Error = "Name is required." };
            if (name.Length > MaxGroupNameLength) return new { Error = $"Name must be {MaxGroupNameLength} characters or fewer." };

            string displayMode;
            if (string.Equals(request.DisplayMode, SystemMessageService.DisplayDialog, StringComparison.OrdinalIgnoreCase)) displayMode = SystemMessageService.DisplayDialog;
            else if (string.Equals(request.DisplayMode, SystemMessageService.DisplayToast, StringComparison.OrdinalIgnoreCase)) displayMode = SystemMessageService.DisplayToast;
            else return new { Error = "Display must be Toast or Dialog." };

            var eventIds = (request.EventIds ?? new List<string>())
                .Where(e => !string.IsNullOrWhiteSpace(e)).Select(e => e.Trim())
                .Where(e => !SystemMessageService.HiddenEventIds.Contains(e))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (eventIds.Count == 0) return new { Error = "Select at least one event." };
            if (eventIds.Count > MaxSystemEventIds || eventIds.Any(e => e.Length > MaxEventIdLength))
                return new { Error = "Invalid event selection." };

            var admins = new HashSet<string>(GetAdministrators().Select(a => a.Id), StringComparer.OrdinalIgnoreCase);
            var recipients = (request.RecipientUserIds ?? new List<string>())
                .Select(IdNormalization.Normalize)
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (recipients.Count == 0) return new { Error = "Select at least one administrator." };
            if (recipients.Any(id => !admins.Contains(id))) return new { Error = "Only administrators can receive System Messages." };

            var knownUsers = new HashSet<string>(
                UserLookup.GetAllUsers(P.ApplicationHost.Resolve<IUserManager>()).Select(u => IdNormalization.Normalize(u.Id)),
                StringComparer.OrdinalIgnoreCase);
            var userFilter = (request.UserFilterIds ?? new List<string>())
                .Select(IdNormalization.Normalize)
                .Where(id => !string.IsNullOrEmpty(id) && knownUsers.Contains(id))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var knownGroups = new HashSet<string>(P.Store.GetGroups().Select(g => g.Id), StringComparer.OrdinalIgnoreCase);
            var groupFilter = (request.UserFilterGroupIds ?? new List<string>())
                .Where(id => !string.IsNullOrEmpty(id) && knownGroups.Contains(id))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (request.LimitUsers && userFilter.Count == 0 && groupFilter.Count == 0)
                return new { Error = "Select at least one user or group to limit the user events to." };

            var saved = P.Store.SaveSystemNotification(new SystemNotificationEntry
            {
                Id = request.Id,
                Name = name,
                Enabled = request.Enabled,
                DisplayMode = displayMode,
                EventIds = eventIds,
                RecipientUserIds = recipients,
                LimitUsers = request.LimitUsers,
                UserFilterIds = request.LimitUsers ? userFilter : new List<string>(),
                UserFilterGroupIds = request.LimitUsers ? groupFilter : new List<string>()
            });
            return new { Success = true, Entry = saved };
        }

        public object Delete(DeleteSystemMessage request) => new { Success = P.Store.DeleteSystemNotification(request.Id) };

        public async Task<object> Post(TestSystemMessage request)
        {
            var entry = P.Store.GetSystemNotification(request.Id);
            if (entry == null) return new { Error = "System Message not found." };

            var language = string.IsNullOrEmpty(request.Language) ? P.Configuration.Language : request.Language;
            var title = ServerStrings.Get(language, "systemTestTitle");
            var description = ServerStrings.Format(language, "systemTestText", entry.Name);

            var outcome = await P.SystemMessages.DeliverAsync(entry, title, "", description, null).ConfigureAwait(false);
            if (outcome.Error != null) return new { Error = outcome.Error };
            return new { Success = true, Delivered = outcome.Delivered, Failed = outcome.Failed };
        }

        // ---- Welcome message: save Enabled/Header/Text ------------------------

        public object Post(SaveWelcomeMessage request)
        {
            if (!string.IsNullOrEmpty(request.Header) && request.Header.Length > MaxHeaderLength)
                return new WelcomeMessageDto { Error = HeaderTooLongError };

            P.MutateConfiguration(c =>
            {
                c.WelcomeMessageEnabled = request.Enabled;
                c.WelcomeMessageHeader = string.IsNullOrWhiteSpace(request.Header) ? "Welcome!" : request.Header.Trim();
                c.WelcomeMessageText = TruncateText((request.Text ?? "").Trim(), MaxMessageTextLength);
                if (!string.IsNullOrEmpty(request.Language)) c.Language = ServerStrings.Normalize(request.Language);
            });
            var config = P.Configuration;

            return new WelcomeMessageDto
            {
                Enabled = config.WelcomeMessageEnabled,
                Header = config.WelcomeMessageHeader,
                Text = config.WelcomeMessageText
            };
        }

        // ---- Welcome message: bulk-mark existing users -----------------------

        public object Post(MarkExistingUsersWelcomed request)
        {
            var userManager = P.ApplicationHost.Resolve<IUserManager>();
            var ids = UserLookup.GetAllUsers(userManager).Select(u => IdNormalization.Normalize(u.Id));
            var count = P.Store.MarkWelcomedBulk(ids);
            P.Store.GetLastMarkExistingWelcomed(out var lastRunUtc, out _);
            return new { Success = true, Count = count, LastRunUtc = lastRunUtc };
        }

        // Deliberately separate from the POST above: this only reads back the last-run info
        // (for the persistent dashboard hint, shown again on every page load) without performing
        // the mark-existing action itself - same "read vs. do" split already used for
        // CheckUpdate/CheckUpdate/Cached above.
        public object Get(GetMarkExistingUsersWelcomedStatus request)
        {
            P.Store.GetLastMarkExistingWelcomed(out var lastRunUtc, out var count);
            return new { LastRunUtc = lastRunUtc, Count = count };
        }

        // Deliberately the opposite of MarkExistingUsersWelcomed above: clears the welcomed-users
        // list entirely, so every current user is treated as never-welcomed again. Does not send
        // anything itself - see MessageStore.UnmarkAllWelcomed's doc comment for why that matters
        // (the welcome message only actually goes out the next time each affected user logs in).
        // Also turns "Enable welcome message" off as part of the reset - otherwise every current
        // user would receive the welcome message the moment they next log in, which reads as an
        // accidental mass-send rather than the deliberate re-opt-in a "reset" implies. The admin
        // turns it back on explicitly (same switch as always) once they're ready.
        public object Post(UnmarkAllWelcomed request)
        {
            var count = P.Store.UnmarkAllWelcomed();
            P.Store.GetLastUnmarkExistingWelcomed(out var lastRunUtc, out _);

            var wasEnabled = false;
            P.MutateConfiguration(c =>
            {
                wasEnabled = c.WelcomeMessageEnabled;
                c.WelcomeMessageEnabled = false;
            });

            return new { Success = true, Count = count, LastRunUtc = lastRunUtc, WasEnabled = wasEnabled };
        }

        public object Get(GetWelcomeUsers request)
        {
            var userManager = P.ApplicationHost.Resolve<IUserManager>();
            var users = UserLookup.GetAllUsers(userManager)
                .Select(u => new { Id = IdNormalization.Normalize(u.Id), u.Name })
                .Where(u => !string.IsNullOrEmpty(u.Id))
                .GroupBy(u => u.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .OrderBy(u => u.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            var states = P.Store.GetWelcomeStates(users.Select(u => u.Id))
                .ToDictionary(s => s.UserId, StringComparer.OrdinalIgnoreCase);
            return users.Select(u => new
            {
                UserId = u.Id,
                u.Name,
                states[u.Id].Status,
                states[u.Id].AtUtc
            }).ToList();
        }

        public object Post(SetWelcomeUser request)
        {
            var id = IdNormalization.Normalize(request.UserId);
            if (string.IsNullOrEmpty(id)) return new { Error = "UserId is required." };
            if (string.Equals(request.Action, "Reset", StringComparison.OrdinalIgnoreCase))
                return new { Success = true, Changed = P.Store.ResetWelcomedSingle(id) };
            if (string.Equals(request.Action, "Mark", StringComparison.OrdinalIgnoreCase))
                return new { Success = true, Changed = P.Store.MarkWelcomedSingle(id) };
            return new { Error = "Unknown action (expected Reset or Mark)." };
        }

        // Deliberately separate from the POST above: this only reads back the last-run info (for
        // the persistent dashboard hint, shown again on every page load) without performing the
        // reset action itself - same "read vs. do" split as GetMarkExistingUsersWelcomedStatus.
        public object Get(GetUnmarkExistingWelcomedStatus request)
        {
            P.Store.GetLastUnmarkExistingWelcomed(out var lastRunUtc, out var count);
            return new { LastRunUtc = lastRunUtc, Count = count };
        }

        public object Get(GetHistory request) => P.Store.GetHistory();

        public object Delete(CancelHistoryDelivery request)
        {
            var ok = P.Store.CancelDelivery(request.Id, IdNormalization.Normalize(request.UserId) ?? request.UserId);
            return new { Success = ok };
        }

        public object Delete(DismissHistory request)
        {
            var cancelled = P.Store.DismissHistory(request.Id);
            return new { Success = true, CancelledOfflineCount = cancelled };
        }

        public object Post(ClearAllHistory request)
        {
            var cancelled = P.Store.ClearHistory();
            return new { Success = true, CancelledOfflineCount = cancelled };
        }

        public object Get(GetStats request)
        {
            return new StatsDto
            {
                PendingOfflineMessages = P.Store.CountPendingOffline(),
                PendingScheduledMessages = P.Store.GetScheduled().Count,
                TimerActive = P.Timer.GetStatus().Active
            };
        }

        public object Get(GetCleanupStats request)
        {
            var stats = P.Store.GetStorageStats();
            return new CleanupStatsDto
            {
                TotalFileBytes = stats.TotalFileBytes,
                HistoryCount = stats.HistoryCount,
                HistoryBytes = stats.HistoryBytes,
                OfflineQueueCount = stats.OfflineQueueCount,
                OfflineQueueBytes = stats.OfflineQueueBytes
            };
        }

        public object Post(PurgeOfflineNow request)
        {
            var count = P.Store.PurgeAllOffline();
            return new { Success = true, Count = count };
        }

        public object Post(PurgeHistoryNow request)
        {
            var includedTypes = ToIncludedTypes(request);
            var count = P.Store.PurgeHistoryNow(includedTypes);
            return new { Success = true, Count = count };
        }

        // Same limits the dashboard enforces - re-checked so a direct API call can't store values
        // the cleanup pass would misbehave with.
        private const int MinHistoryMaxEntries = 20;
        private const int MaxHistoryMaxEntries = 5000;

        public object Post(SaveCleanupSettings request)
        {
            if (request.OfflineMessageMaxAgeDays < 1 || request.HistoryMaxAgeDays < 1)
                return new { Success = false, Error = "Retention days must be at least 1." };
            if (request.HistoryMaxAgeDays < request.OfflineMessageMaxAgeDays)
                return new { Success = false, Error = "History retention must not be shorter than offline-message retention." };
            if (request.HistoryMaxEntries < MinHistoryMaxEntries || request.HistoryMaxEntries > MaxHistoryMaxEntries)
                return new { Success = false, Error = $"Max history entries must be between {MinHistoryMaxEntries} and {MaxHistoryMaxEntries}." };

            P.MutateConfiguration(c =>
            {
                c.OfflineMessageMaxAgeDays = request.OfflineMessageMaxAgeDays;
                c.HistoryMaxAgeDays = request.HistoryMaxAgeDays;
                c.HistoryMaxEntries = request.HistoryMaxEntries;
                c.HistoryCleanupIncludeInstant = request.IncludeInstant;
                c.HistoryCleanupIncludeScheduled = request.IncludeScheduled;
                c.HistoryCleanupIncludeTimer = request.IncludeTimer;
                c.HistoryCleanupIncludeMediaNews = request.IncludeMediaNews;
                c.HistoryCleanupIncludeWelcome = request.IncludeWelcome;
                c.HistoryCleanupIncludeOffline = request.IncludeOffline;
                c.HistoryCleanupIncludeSystem = request.IncludeSystem;
            });
            return new { Success = true };
        }

        public object Post(SaveCleanupEnabled request)
        {
            P.MutateConfiguration(c => c.CleanupEnabled = request.Enabled);
            return new { Success = true, Enabled = request.Enabled };
        }

        public object Post(SaveTileOrder request)
        {
            P.MutateConfiguration(c => c.TileOrderCsv = request.TileOrderCsv ?? "");
            return new { Success = true };
        }

        public object Post(SaveSettings request)
        {
            if (!EmbyCastLogLevels.IsValid(request.LogLevel))
                return new { Success = false, Error = $"Unknown log level '{request.LogLevel}'." };

            var level = EmbyCastLogLevels.Normalize(request.LogLevel);

            string scheme = null;
            if (request.TileColorScheme != null)
            {
                scheme = TileColorSchemes.FirstOrDefault(s => string.Equals(s, request.TileColorScheme, StringComparison.OrdinalIgnoreCase));
                if (scheme == null) return new { Success = false, Error = $"Unknown tile colour scheme '{request.TileColorScheme}'." };
            }

            string colorsCsv = null;
            if (request.TileColors != null)
            {
                var colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in request.TileColors)
                {
                    if (item == null || !TileKeys.Contains(item.Key ?? "") || !IsHexColor(item.Color))
                        return new { Success = false, Error = "Invalid tile colour." };
                    colors[item.Key.ToLowerInvariant()] = item.Color.ToLowerInvariant();
                }
                colorsCsv = string.Join(",", colors.Select(kv => kv.Key + "=" + kv.Value));
            }

            P.MutateConfiguration(c =>
            {
                c.LogLevel = level;
                c.OfflineDeliveryEnabled = request.OfflineDeliveryEnabled;
                if (scheme != null) c.TileColorScheme = scheme;
                if (colorsCsv != null) c.TileColorsCsv = colorsCsv;
                if (request.IncludePreReleases.HasValue) c.IncludePreReleases = request.IncludePreReleases.Value;
            });
            // The update check caches per channel, but a fresh check right after switching is
            // what the admin expects.
            if (request.IncludePreReleases.HasValue) UpdateChecker.InvalidateCache();
            return new { Success = true, LogLevel = level, OfflineDeliveryEnabled = request.OfflineDeliveryEnabled };
        }

        private static readonly string[] TileColorSchemes = { "Default", "Accent", "Neutral", "Pastel" };

        /// <summary>The dashboard's tile keys (TILE_KEYS in app.js).</summary>
        private static readonly HashSet<string> TileKeys = new HashSet<string>(new[]
        {
            "updates", "instant", "scheduled", "timer", "medianews", "welcome",
            "groups", "history", "cleanup", "settings", "system"
        }, StringComparer.OrdinalIgnoreCase);

        private static bool IsHexColor(string value) =>
            value != null && value.Length == 7 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);

        private static HashSet<MessageOrigin> ToIncludedTypes(PurgeHistoryNow request)
        {
            var includedTypes = new HashSet<MessageOrigin>();
            if (request.IncludeInstant) includedTypes.Add(MessageOrigin.Instant);
            if (request.IncludeScheduled) includedTypes.Add(MessageOrigin.Scheduled);
            if (request.IncludeTimer) includedTypes.Add(MessageOrigin.Timer);
            if (request.IncludeMediaNews) includedTypes.Add(MessageOrigin.MediaNews);
            if (request.IncludeWelcome) includedTypes.Add(MessageOrigin.Welcome);
            if (request.IncludeOffline) includedTypes.Add(MessageOrigin.Offline);
            if (request.IncludeSystem) includedTypes.Add(MessageOrigin.System);
            return includedTypes;
        }

        public async Task<object> Post(CheckUpdate request)
        {
            UpdateChecker.InvalidateCache();
            return await UpdateChecker.CheckAsync().ConfigureAwait(false);
        }

        // Deliberately does NOT call InvalidateCache(): called on every dashboard page load
        // (app.js silentCheckForUpdateBadge) for the tile's dot badge, so it must use the cache
        // (UpdateChecker.CacheTtl) instead of hitting GitHub each time.
        public async Task<object> Get(GetCachedUpdateCheck request)
        {
            return await UpdateChecker.CheckAsync().ConfigureAwait(false);
        }

        // Deliberately not via UpdateChecker.CheckAsync()/its cache: must always report the
        // assembly loaded right now - the dashboard shell (config.js) uses it to load the matching
        // app.html/app.js and to detect an outdated shell.
        public object Get(GetPluginVersion request) => new PluginVersionDto
        {
            Version = UpdateChecker.GetCurrentVersion(),
            ShellVersion = ShellVersion
        };

        /// <summary>Must match SHELL_VERSION in Configuration/Web/config.js. Bump both together
        /// whenever config.html or config.js change - see the header comment in config.js.</summary>
        private const int ShellVersion = 1;

        public object Get(GetClientPage request) => EmbeddedClientFile("app.html", "text/html; charset=utf-8");

        public object Get(GetClientScript request) => EmbeddedClientFile("app.js", "application/javascript; charset=utf-8");

        public object Get(GetClientStrings request)
        {
            // Only the known language codes - never a file name taken from the request.
            var lang = ServerStrings.Normalize(request.Lang);
            if (lang == "en" || !string.Equals(lang, request.Lang, StringComparison.Ordinal))
                throw new ArgumentException("Unknown language: " + request.Lang);
            return EmbeddedClientFile("strings." + lang + ".json", "application/json; charset=utf-8");
        }

        /// <summary>Serves a dashboard file (app.html / app.js / strings.*.json) embedded in the plugin assembly.
        /// no-store as an extra safeguard - the versioned URL already prevents stale copies, and
        /// the shell requests these only once per page visit.</summary>
        private object EmbeddedClientFile(string fileName, string contentType)
        {
            var bytes = ClientFileCache.GetOrAdd(fileName, EmbeddedWebFiles.Load);
            var resultFactory = P.ApplicationHost.Resolve<IHttpResultFactory>();
            return resultFactory.GetResult(Request, new System.IO.MemoryStream(bytes, false), contentType, new Dictionary<string, string>
            {
                ["Cache-Control"] = "no-store"
            });
        }

        /// <summary>Decompressed dashboard files, loaded once per plugin load (the content can
        /// only change with a new DLL, which needs a server restart anyway).</summary>
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> ClientFileCache =
            new System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);

        public async Task<object> Post(InstallUpdate request)
        {
            return await P.InstallUpdateAsync().ConfigureAwait(false);
        }

        private static SendResultDto ToDto(SendOutcome outcome) => new SendResultDto
        {
            Delivered = outcome.Delivered,
            Pending = outcome.Pending,
            Failed = outcome.Failed,
            HistoryEntryId = outcome.HistoryEntryId,
            Error = outcome.Error
        };
    }
}
