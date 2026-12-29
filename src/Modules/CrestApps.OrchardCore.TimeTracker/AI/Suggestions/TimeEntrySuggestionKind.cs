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
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.AI.Suggestions;

/// <summary>
/// Time entry suggestions: a person's day from their own activity (the replies they wrote, and any other activity
/// source), minus what they already logged. Nothing is logged until they accept; accepting logs the entries as them, on the
/// records they may log time on.
/// </summary>
public sealed class TimeEntrySuggestionKind : AISuggestionKindBase
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "TimeEntries";

    /// <summary>The kind of the record a time suggestion is about: a person's day, by its date.</summary>
    public const string DaySubjectKind = "TimeDay";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TimeEntrySuggestionKind>("Time entries for the day");

    private readonly IEnumerable<ITimeActivitySource> _sources;
    private readonly IEnumerable<ITimeActivityTextRule> _textRules;
    private readonly ITimeTrackerService _tracker;
    private readonly ITimeStageManager _stages;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAISuggestionService _suggestions;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly TimeEntryRecordSourceOptions _recordSources;
    private readonly IEnumerable<ITimeEntryRecordAccess> _recordAccess;
    private readonly IEnumerable<IExternalTimeClock> _externalClocks;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeEntrySuggestionKind"/> class.
    /// </summary>
    public TimeEntrySuggestionKind(
        IEnumerable<ITimeActivitySource> sources,
        IEnumerable<ITimeActivityTextRule> textRules,
        ITimeTrackerService tracker,
        ITimeStageManager stages,
        IAuthorizationService authorizationService,
        IAISuggestionService suggestions,
        ILocalClock localClock,
        IClock clock,
        IOptions<TimeEntryRecordSourceOptions> recordSources,
        IEnumerable<ITimeEntryRecordAccess> recordAccess,
        IEnumerable<IExternalTimeClock> externalClocks,
        IStringLocalizer<TimeEntrySuggestionKind> stringLocalizer)
    {
        _sources = sources;
        _textRules = textRules;
        _tracker = tracker;
        _stages = stages;
        _authorizationService = authorizationService;
        _suggestions = suggestions;
        _localClock = localClock;
        _clock = clock;
        _recordSources = recordSources.Value;
        _recordAccess = recordAccess;
        _externalClocks = externalClocks;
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
        if (string.IsNullOrEmpty(userId) || !await _authorizationService.AuthorizeAsync(context.User, TimeTrackerPermissions.TrackOwnTime))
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
            .Select(entry => new LoggedTime(LoggedOn(entry), entry.StartUtc, entry.EndUtc));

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
        var candidates = TimeSuggestionComposer.Candidates(userId, await ReadableAsync(activity, cancellationToken), logged, day, zone);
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

        // Someone whose time another clock keeps records none here by hand, so none from a suggestion either.
        foreach (var externalClock in _externalClocks)
        {
            if (await externalClock.FindAsync(userId, cancellationToken) is { } keeper)
            {
                return AISuggestionApplyResult.Fail(S["Your time is kept by {0}.", keeper.Name]);
            }
        }

        // The stages a person may still choose: one may have been turned off since the entries were suggested.
        var choosable = (await _stages.GetAllAsync(cancellationToken))
            .Where(stage => stage.Enabled && stage.SelfService)
            .Select(stage => stage.ItemId)
            .ToHashSet(StringComparer.Ordinal);

        var created = new JsonArray();
        var refused = 0;
        var reasons = new List<string>();

        foreach (var entry in (suggestion.Result?["entries"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if (!DateTime.TryParse(AISuggestionGuards.String(entry, "startUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var startUtc)
                || !DateTime.TryParse(AISuggestionGuards.String(entry, "endUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var endUtc))
            {
                continue;
            }

            var subject = RecordRef.TryParse(AISuggestionGuards.String(entry, "subject"), out var parsed) ? parsed : default;

            // Time on a ticket or a task is logged as if on its own page, so what it counts against and who it is billed
            // to are worked out the same way.
            var recordSource = _recordSources.SourceOf(subject);

            // Only where the person could log it by hand: the record may have closed since it was suggested, or they may
            // no longer work on it.
            if (await FindRefusalAsync(user, subject, cancellationToken) is { } refusal)
            {
                refused++;
                reasons.Add(refusal);

                continue;
            }

            var stageId = AISuggestionGuards.String(entry, "stage");

            if (stageId is null || !choosable.Contains(stageId))
            {
                refused++;
                reasons.Add(S["The work stage it was suggested with is no longer in use."]);

                continue;
            }

            var result = await _tracker.AddAsync(new TimeEntry
            {
                UserId = userId,
                UserName = user.Identity?.Name,
                StageId = stageId,
                StartUtc = startUtc,
                EndUtc = endUtc,
                Source = recordSource ?? TimeTrackerConstants.Sources.Self,
                SourceRef = recordSource is null ? suggestion.ItemId : subject.ToString(),
                ChargedTo = recordSource is null ? subject : default,
                Note = AISuggestionGuards.String(entry, "note"),
            }, userId, S["Accepted from an AI time suggestion."], cancellationToken);

            if (result.Succeeded && result.Entry is { } added)
            {
                created.Add(added.ItemId);
            }
            else
            {
                refused++;
                reasons.AddRange(result.Errors);
            }
        }

        var why = string.Join(" ", reasons.Distinct(StringComparer.Ordinal));

        // When nothing could be logged, the suggestion stays open and says why.
        if (created.Count == 0 && refused > 0)
        {
            return AISuggestionApplyResult.Fail(why);
        }

        return new AISuggestionApplyResult
        {
            Warning = refused == 0 ? null : S.Plural(refused, "1 entry wasn't logged: {1}", "{0} entries weren't logged: {1}", why),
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

    private async Task<string> FindRefusalAsync(ClaimsPrincipal user, RecordRef record, CancellationToken cancellationToken)
    {
        if (record.IsEmpty)
        {
            return null;
        }

        foreach (var rule in _recordAccess)
        {
            if (await rule.FindRefusalAsync(user, record, cancellationToken) is { } refusal)
            {
                return refusal;
            }
        }

        return null;
    }

    // The record time was logged on: a ticket stays the ticket, also when its time is charged to an agreement.
    private string LoggedOn(TimeEntry entry)
        => entry.ChargedTo.IsEmpty || (RecordRef.TryParse(entry.SourceRef, out var record) && _recordSources.SourceOf(record) is not null)
            ? entry.SourceRef
            : entry.ChargedTo.ToString();

    // The work on a record a model may not read still counts, without its title.
    private async Task<List<TimeActivity>> ReadableAsync(IEnumerable<TimeActivity> activity, CancellationToken cancellationToken)
    {
        var items = (activity ?? []).ToList();

        foreach (var subject in items.Where(item => !string.IsNullOrEmpty(item.Title)).Select(item => item.Subject).Distinct().ToList())
        {
            foreach (var rule in _textRules)
            {
                if (!await rule.MayReadAsync(subject, cancellationToken))
                {
                    items = [.. items.Select(item => item.Subject == subject ? item with { Title = null } : item)];

                    break;
                }
            }
        }

        return items;
    }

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
