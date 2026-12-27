using OrchardCore.Security.Permissions;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Core.AI;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.AI.Suggestions;

/// <summary>
/// Time entry suggestions: a person's day from their own activity (the replies they wrote, and any other activity
/// source), minus what they already logged. Nothing is logged until they accept; accepting logs the entries as them, on the
/// records they worked on, as the modules that keep the records log time.
/// </summary>
public sealed class TimeEntrySuggestionKind : AISuggestionKindBase
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "TimeEntries";

    /// <summary>The kind of the record a time suggestion is about: a person's day, by its date.</summary>
    public const string DaySubjectKind = "TimeDay";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TimeEntrySuggestionKind>("Time entries for the day");

    private readonly IEnumerable<ITimeActivitySource> _sources;
    private readonly IEnumerable<ITimeEntryRecordOwner> _owners;
    private readonly ITimeTrackerService _tracker;
    private readonly ITimeStageManager _stages;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAISuggestionService _suggestions;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeEntrySuggestionKind"/> class.
    /// </summary>
    public TimeEntrySuggestionKind(
        IEnumerable<ITimeActivitySource> sources,
        IEnumerable<ITimeEntryRecordOwner> owners,
        ITimeTrackerService tracker,
        ITimeStageManager stages,
        IAuthorizationService authorizationService,
        IAISuggestionService suggestions,
        ILocalClock localClock,
        IClock clock,
        IStringLocalizer<TimeEntrySuggestionKind> stringLocalizer)
    {
        _sources = sources;
        _owners = owners;
        _tracker = tracker;
        _stages = stages;
        _authorizationService = authorizationService;
        _suggestions = suggestions;
        _localClock = localClock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => KindName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public override string SubjectKind => DaySubjectKind;

    /// <inheritdoc/>
    public override string ToolDescription => "Suggests the user's own time entries for a day (id: the date as yyyy-MM-dd, or today) from the work they did, minus what they already logged. Nothing is logged until they accept.";

    /// <inheritdoc/>
    public override Permission ToolPermission => TimeTrackerPermissions.TrackOwnTime;

    /// <inheritdoc/>
    public override async Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The entries are the signed-in user's own.
        return !string.IsNullOrEmpty(context.User?.FindFirstValue(ClaimTypes.NameIdentifier))
            && await _authorizationService.AuthorizeAsync(context.User, TimeTrackerPermissions.TrackOwnTime);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var userId = context.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        // The entries are the signed-in user's own.
        if (string.IsNullOrEmpty(userId) || context.CheckAccess && !await _authorizationService.AuthorizeAsync(context.User, TimeTrackerPermissions.TrackOwnTime))
        {
            return AISuggestionResult.Fail(S["You may not track time."]);
        }

        var zone = await ZoneAsync();
        var day = ParseDay(context.SubjectId, TimeZoneInfo.ConvertTimeFromUtc(_clock.UtcNow, zone));

        if (day is null)
        {
            return AISuggestionResult.Fail(S["Give the day as yyyy-MM-dd."]);
        }

        var (fromUtc, toUtc) = TimeSuggestionComposer.Day(day.Value, zone);
        var activity = new List<TimeActivity>();

        // Each source returns the person's own work only; the composer keeps the day's.
        foreach (var source in _sources)
        {
            activity.AddRange(await source.ListAsync(userId, fromUtc, toUtc, cancellationToken));
        }

        var logged = (await _tracker.ListAsync(new TimeEntryQuery { UserIds = [userId], FromUtc = fromUtc, ToUtc = toUtc }, cancellationToken))
            .Select(entry => new LoggedTime(RecordOf(entry), entry.StartUtc, entry.EndUtc));

        var stages = (await _stages.GetAllAsync(cancellationToken))
            .Where(stage => stage.Enabled && stage.SelfService)
            .OrderBy(stage => stage.Position)
            .Select(stage => new TimeSuggestionStage(stage.ItemId, stage.Name, stage.Code))
            .ToList();

        return await SuggestAsync(userId, day.Value, activity, logged, stages, zone, cancellationToken);
    }

    /// <summary>
    /// Suggests a day's entries from activity already gathered.
    /// </summary>
    public async Task<AISuggestionResult> SuggestAsync(string userId, DateOnly day, IEnumerable<TimeActivity> activity, IEnumerable<LoggedTime> logged, IReadOnlyList<TimeSuggestionStage> stages, TimeZoneInfo zone, CancellationToken cancellationToken = default)
    {
        var candidates = TimeSuggestionComposer.Candidates(userId, activity, logged, day, zone);
        var nothing = S["No work to suggest for this day: nothing found that isn't logged yet."].Value;
        var request = new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(DaySubjectKind, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            UserId = userId,
            TemplateId = TimeSuggestionComposer.Template,
            Input = TimeSuggestionComposer.Input(candidates, stages),
            Read = answer => TimeSuggestionComposer.Read(answer, candidates, stages, nothing),
        };

        foreach (var candidate in candidates)
        {
            request.Sources.Add(candidate.Subject);
        }

        return await _suggestions.SuggestAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        var userId = user?.FindFirstValue(ClaimTypes.NameIdentifier);

        // Only the person whose day it is logs it.
        if (userId != suggestion.UserId || !await _authorizationService.AuthorizeAsync(user, TimeTrackerPermissions.TrackOwnTime))
        {
            return AISuggestionApplyResult.Fail(S["Only the person whose day it is may log these entries."]);
        }

        var created = new JsonArray();
        var errors = new List<string>();

        foreach (var entry in (suggestion.Result?["entries"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (!DateTime.TryParse(AISuggestionGuards.String(entry, "startUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var startUtc)
                || !DateTime.TryParse(AISuggestionGuards.String(entry, "endUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var endUtc))
            {
                continue;
            }

            var subject = RecordRef.TryParse(AISuggestionGuards.String(entry, "subject"), out var parsed) ? parsed : default;

            var time = new TimeEntry
            {
                UserId = userId,
                UserName = user.Identity?.Name,
                StageId = AISuggestionGuards.String(entry, "stage"),
                StartUtc = startUtc,
                EndUtc = endUtc,
                Source = TimeTrackerConstants.Sources.Self,
                SourceRef = subject.IsEmpty ? suggestion.ItemId : subject.ToString(),
                Note = AISuggestionGuards.String(entry, "note"),
            };

            // The record's owner says how its time is saved, so it counts in the record's totals; what it is charged to is
            // left to the charge resolvers, as for time logged by hand.
            if (!subject.IsEmpty && _owners.FirstOrDefault(owner => string.Equals(owner.RecordKind, subject.Kind, StringComparison.Ordinal)) is { } owner)
            {
                await owner.FillAsync(time, subject.Id, cancellationToken);
            }

            var result = await _tracker.AddAsync(time, userId, S["Accepted from an AI time suggestion."], cancellationToken);

            if (result.Succeeded && result.Entry is { } added)
            {
                created.Add(added.ItemId);
            }
            else
            {
                errors.AddRange(result.Errors);
            }
        }

        // When nothing could be logged, the suggestion stays open and says why.
        if (created.Count == 0 && errors.Count > 0)
        {
            return AISuggestionApplyResult.Fail(string.Join(" ", errors.Distinct(StringComparer.Ordinal)));
        }

        return new AISuggestionApplyResult
        {
            Route = GetSubjectRoute(suggestion.Subject),
            Result = new JsonObject { ["createdEntries"] = created.Count, ["entryIds"] = created },
        };
    }

    /// <inheritdoc/>
    public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
        => new Dictionary<string, object>
        {
            ["area"] = TimeTrackerConstants.Features.TimeTracker,
            ["controller"] = "MyTime",
            ["action"] = "Index",
        };

    // The record an entry was logged on: what its source ref names. What it is charged to, such as a ticket's agreement,
    // is only used for an entry that names no record.
    private static string RecordOf(TimeEntry entry)
        => RecordRef.TryParse(entry.SourceRef, out var record) ? record.ToString()
            : entry.ChargedTo.IsEmpty ? null : entry.ChargedTo.ToString();

    private async Task<TimeZoneInfo> ZoneAsync()
    {
        var zone = await _localClock.GetLocalTimeZoneAsync();

        try
        {
            return string.IsNullOrEmpty(zone?.TimeZoneId) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(zone.TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static DateOnly? ParseDay(string value, DateTime localNow)
        => string.IsNullOrWhiteSpace(value) || string.Equals(value, "today", StringComparison.OrdinalIgnoreCase)
            ? DateOnly.FromDateTime(localNow)
            : DateOnly.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
}
