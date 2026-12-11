using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Edits the collectors of a survey as the collectors pages do: who may change one, its window in the user's time zone,
/// its limits, variables and culture, its password and whether it is open. The admin pages and the AI tools both use it.
/// </summary>
public sealed class SurveyCollectorEditor
{
    private readonly ISurveyManager _surveys;
    private readonly SurveyCollectorStore _store;
    private readonly SurveyCollectorManager _manager;
    private readonly ISurveyAuthorizationService _authorization;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCollectorEditor"/> class.
    /// </summary>
    /// <param name="surveys">The survey manager.</param>
    /// <param name="store">The collector store.</param>
    /// <param name="manager">The collector manager.</param>
    /// <param name="authorization">The survey authorization service.</param>
    /// <param name="localClock">The local clock, which turns the times people enter into UTC and back.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public SurveyCollectorEditor(
        ISurveyManager surveys,
        SurveyCollectorStore store,
        SurveyCollectorManager manager,
        ISurveyAuthorizationService authorization,
        ILocalClock localClock,
        IStringLocalizer<SurveyCollectorEditor> stringLocalizer)
    {
        _surveys = surveys;
        _store = store;
        _manager = manager;
        _authorization = authorization;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the kind a new collector is made as: a kiosk when asked for one, otherwise a web link. Other kinds are made
    /// by their own pages (invitation lists, embeds).
    /// </summary>
    /// <param name="kind">The kind asked for.</param>
    /// <returns><see cref="SurveyCollectorKinds.Kiosk"/> or <see cref="SurveyCollectorKinds.WebLink"/>.</returns>
    public static string KindToCreate(string kind)
        => string.Equals(kind?.Trim(), SurveyCollectorKinds.Kiosk, StringComparison.OrdinalIgnoreCase)
            ? SurveyCollectorKinds.Kiosk
            : SurveyCollectorKinds.WebLink;

    /// <summary>
    /// Gets the name a new collector of a kind starts with.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The name.</returns>
    public string DefaultName(string kind)
        => KindToCreate(kind) == SurveyCollectorKinds.Kiosk ? S["Kiosk"] : S["Web link"];

    /// <summary>
    /// Finds a survey the user may manage the collectors of.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="surveyId">The survey's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey, or <see langword="null"/> when it doesn't exist or the user may not manage it.</returns>
    public async Task<Survey> FindManagedSurveyAsync(ClaimsPrincipal user, string surveyId, CancellationToken cancellationToken = default)
    {
        var survey = string.IsNullOrEmpty(surveyId) ? null : await _surveys.FindByIdAsync(surveyId, cancellationToken);

        return survey is not null && await _authorization.AuthorizeAsync(user, survey, SurveyOperation.Manage, cancellationToken) ? survey : null;
    }

    /// <summary>
    /// Finds a collector and its survey when the user may change the collector.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="collectorId">The collector's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The survey and the collector, or two <see langword="null"/> values.</returns>
    public async Task<(Survey Survey, SurveyCollector Collector)> FindManagedCollectorAsync(ClaimsPrincipal user, string collectorId, CancellationToken cancellationToken = default)
    {
        var collector = string.IsNullOrEmpty(collectorId) ? null : await _store.FindByIdAsync(collectorId, cancellationToken);
        var survey = collector is null ? null : await _surveys.FindByIdAsync(collector.SurveyId, cancellationToken);

        return await CanManageAsync(user, survey, collector, cancellationToken) ? (survey, collector) : (null, null);
    }

    /// <summary>
    /// Decides whether the user may change a collector of a survey: managing the survey, and for an invitation list also
    /// managing the survey's invitations.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="collector">The collector.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when allowed.</returns>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user, Survey survey, SurveyCollector collector, CancellationToken cancellationToken = default)
    {
        if (survey is null || collector is null || !string.Equals(collector.SurveyId, survey.ItemId, StringComparison.Ordinal))
        {
            return false;
        }

        if (!await _authorization.AuthorizeAsync(user, survey, SurveyOperation.Manage, cancellationToken))
        {
            return false;
        }

        // An invitation collector (its link, dates, password and status) is the invitations': changing it takes the right
        // to manage the survey's invitations too, as the invitations pages do.
        return collector.Kind != SurveyCollectorKinds.Invitation
            || await _authorization.AuthorizeAsync(user, survey, SurveyOperation.ManageInvitations, cancellationToken);
    }

    /// <summary>
    /// Reads a collector's values as its edit page shows them: its window in the user's or the site's time zone and its
    /// variables one per line. Never its password.
    /// </summary>
    /// <param name="collector">The collector.</param>
    /// <returns>The values.</returns>
    public async Task<SurveyCollectorChanges> ReadAsync(SurveyCollector collector)
    {
        ArgumentNullException.ThrowIfNull(collector);

        return new SurveyCollectorChanges
        {
            Name = collector.Name,
            Opens = await ToLocalAsync(collector.OpensUtc),
            Closes = await ToLocalAsync(collector.ClosesUtc),
            MaxResponses = collector.MaxResponses,
            Variables = string.Join(Environment.NewLine, (collector.Variables ?? []).Select(pair => $"{pair.Key}={pair.Value}")),
            Culture = collector.Culture,
            KioskResetSeconds = collector.KioskResetSeconds,
        };
    }

    /// <summary>
    /// Checks the values a collector would be saved with.
    /// </summary>
    /// <param name="changes">The values.</param>
    /// <returns>The problems; empty when the values can be saved.</returns>
    public async Task<IReadOnlyList<SurveyFieldError>> ValidateAsync(SurveyCollectorChanges changes)
    {
        ArgumentNullException.ThrowIfNull(changes);

        var (errors, _, _, _) = await ParseAsync(changes);

        return errors;
    }

    /// <summary>
    /// Saves a collector with the values given, when they are valid.
    /// </summary>
    /// <param name="collector">The collector, new or changed.</param>
    /// <param name="changes">The values.</param>
    /// <param name="isNew">Whether the collector is new.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The problems; empty when the collector was saved.</returns>
    public async Task<IReadOnlyList<SurveyFieldError>> SaveAsync(SurveyCollector collector, SurveyCollectorChanges changes, bool isNew, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collector);
        ArgumentNullException.ThrowIfNull(changes);

        var (errors, variables, opens, closes) = await ParseAsync(changes);

        if (errors.Count > 0)
        {
            return errors;
        }

        collector.Name = changes.Name?.Trim();
        collector.OpensUtc = opens;
        collector.ClosesUtc = closes;
        collector.MaxResponses = changes.MaxResponses is > 0 ? changes.MaxResponses : null;
        collector.Variables = variables;
        collector.Culture = string.IsNullOrWhiteSpace(changes.Culture) ? null : changes.Culture.Trim();
        collector.KioskResetSeconds = Math.Clamp(changes.KioskResetSeconds, 3, 300);

        if (changes.RemovePassword)
        {
            SurveyCollectorManager.SetPassword(collector, null);
        }
        else if (!string.IsNullOrWhiteSpace(changes.Password))
        {
            SurveyCollectorManager.SetPassword(collector, changes.Password);
        }

        await _manager.SaveAsync(collector, isNew, cancellationToken);

        return [];
    }

    /// <summary>
    /// Opens or closes one collector; the survey's own status doesn't change.
    /// </summary>
    /// <param name="collector">The collector.</param>
    /// <param name="status">The new status.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public Task SetStatusAsync(SurveyCollector collector, CollectorStatus status, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collector);

        collector.Status = status;

        return _manager.SaveAsync(collector, isNew: false, cancellationToken);
    }

    /// <summary>
    /// Turns a UTC time into the user's or the site's time zone.
    /// </summary>
    /// <param name="utc">The UTC time, or <see langword="null"/>.</param>
    /// <returns>The local time, or <see langword="null"/>.</returns>
    public async Task<DateTime?> ToLocalAsync(DateTime? utc)
        => utc is { } value ? (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(value, DateTimeKind.Utc))).DateTime : null;

    private async Task<(List<SurveyFieldError> Errors, Dictionary<string, string> Variables, DateTime? Opens, DateTime? Closes)> ParseAsync(SurveyCollectorChanges changes)
    {
        var errors = new List<SurveyFieldError>();
        var variables = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(changes.Name))
        {
            errors.Add(new SurveyFieldError(nameof(changes.Name), S["Give the collector a name."]));
        }

        foreach (var line in (changes.Variables ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = line.IndexOf('=');

            if (separator <= 0 || !SurveyNames.IsValidVariableCode(line.Substring(0, separator).Trim()))
            {
                errors.Add(new SurveyFieldError(nameof(changes.Variables), S["Write each variable as name=value on its own line."]));

                break;
            }

            variables[line.Substring(0, separator).Trim()] = line.Substring(separator + 1).Trim();
        }

        var opens = await ToUtcAsync(changes.Opens);
        var closes = await ToUtcAsync(changes.Closes);

        if (opens is not null && closes is not null && closes <= opens)
        {
            errors.Add(new SurveyFieldError(nameof(changes.Closes), S["The collector must close after it opens."]));
        }

        return (errors, variables, opens, closes);
    }

    private async Task<DateTime?> ToUtcAsync(DateTime? local)
        => local is { } value ? await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(value, DateTimeKind.Unspecified)) : null;
}
