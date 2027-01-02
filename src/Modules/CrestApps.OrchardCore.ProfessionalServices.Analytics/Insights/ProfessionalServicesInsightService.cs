using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Indexes;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Kpis;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Users.Core.Services;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;

/// <summary>
/// Keeps the insight cards: the nightly detection stores what <see cref="ProfessionalServicesInsightDetector"/> finds, computed as the
/// site's super user, and a person dismisses a card, marks it handled or accepts an AI explanation for it. A card a
/// person dismissed or handled stays so while its signal (<see cref="ProfessionalServicesInsight.Fingerprint"/>) is the same; a card
/// whose signal is no longer found is cleared, and one whose data set couldn't be read is left as it is.
/// </summary>
public sealed class ProfessionalServicesInsightService
{
    // How long a cleared card is kept.
    private static readonly TimeSpan _clearedKept = TimeSpan.FromDays(180);

    private readonly ISession _session;
    private readonly ProfessionalServicesKpiService _kpis;
    private readonly ProfessionalServicesKpiDataLoader _loader;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly UserPrincipals _principals;
    private readonly IExchangeRateService _exchangeRates;
    private readonly IContentManager _contentManager;

    public ProfessionalServicesInsightService(
        ISession session,
        ProfessionalServicesKpiService kpis,
        ProfessionalServicesKpiDataLoader loader,
        ISiteService siteService,
        IClock clock,
        UserPrincipals principals,
        IExchangeRateService exchangeRates = null,
        IContentManager contentManager = null)
    {
        _session = session;
        _kpis = kpis;
        _loader = loader;
        _siteService = siteService;
        _clock = clock;
        _principals = principals;
        _exchangeRates = exchangeRates;
        _contentManager = contentManager;
    }

    /// <summary>
    /// Gets the thresholds, each in its range.
    /// </summary>
    public async Task<ProfessionalServicesInsightSettings> GetSettingsAsync()
        => (await _siteService.GetSettingsAsync<ProfessionalServicesInsightSettings>()).Normalized();

    /// <summary>
    /// Finds the insights at the end of a local day, as the site's super user, and keeps them.
    /// </summary>
    /// <param name="asOf">The last day to look at, usually yesterday.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many insights are open, or <see langword="null"/> when the detection is off or the site has no
    /// super user.</returns>
    public async Task<int?> RunAsync(DateOnly asOf, CancellationToken cancellationToken = default)
    {
        var settings = await GetSettingsAsync();

        if (!settings.Enabled || await _principals.FindSuperUserAsync() is not { } user)
        {
            return null;
        }

        var timeZone = await _kpis.GetTimeZoneAsync();
        var currency = _exchangeRates is not null ? await _exchangeRates.GetBaseCurrencyAsync(cancellationToken) : null;
        var detector = new ProfessionalServicesInsightDetector(new ProfessionalServicesKpiData(), timeZone, settings);
        var first = new[]
        {
            detector.VolumeRange(asOf).Start,
            asOf.AddDays(1 - settings.SlaBreachDays),
        }.Min();
        var options = new KpiLoadOptions(ProfessionalServicesInsightDetector.MarginPeriod(settings, asOf));
        var data = await _loader.LoadAsync(user, new KpiPeriod(first, asOf), timeZone, currency, options, cancellationToken);
        var found = new ProfessionalServicesInsightDetector(data, timeZone, settings).Detect(asOf);

        await NameAccountsAsync(found);

        var open = await KeepAsync(found, data.Issues, cancellationToken);

        await _session.SaveChangesAsync(cancellationToken);

        return open;
    }

    /// <summary>
    /// Keeps what a detection found: a new signal is a new open card; a card whose signal changed opens again; a card
    /// whose signal is the same keeps its state, with the latest figures; a card no longer found is cleared. A card with
    /// a reason, kept or found, from a data set that couldn't be read stays as it is. The caller saves the session.
    /// </summary>
    /// <param name="found">The insights the detection found.</param>
    /// <param name="issues">What the detection's records leave out.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many insights are open.</returns>
    public async Task<int> KeepAsync(IReadOnlyList<ProfessionalServicesInsight> found, IReadOnlyList<KpiDataIssue> issues, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(found);
        ArgumentNullException.ThrowIfNull(issues);

        var now = _clock.UtcNow;
        var cleared = nameof(ProfessionalServicesInsightStatus.Cleared);
        var current = (await _session.Query<ProfessionalServicesInsight, InsightIndex>(index => index.Status != cleared, collection: ProfessionalServicesAnalyticsConstants.CollectionName)
            .ListAsync(cancellationToken))
            .GroupBy(Key)
            .ToDictionary(group => group.Key, group => group.First());

        // Without its data set nobody knows whether a card's signal is gone or changed: cleared or changed now, a card
        // someone dismissed would open again once the data set reads again.
        var seen = current.Values
            .Concat(found.Where(insight => current.ContainsKey(Key(insight))))
            .Where(insight => ProfessionalServicesInsightDataSets.AnyUnreadable(insight, issues))
            .Select(Key)
            .ToHashSet();

        foreach (var insight in found)
        {
            var key = Key(insight);

            if (!seen.Add(key))
            {
                continue;
            }

            if (!current.TryGetValue(key, out var kept))
            {
                insight.ItemId = IdGenerator.GenerateId();
                insight.Status = ProfessionalServicesInsightStatus.Open;
                insight.DetectedUtc = now;
                insight.LastSeenUtc = now;
                await _session.SaveAsync(insight, collection: ProfessionalServicesAnalyticsConstants.CollectionName, cancellationToken: cancellationToken);

                continue;
            }

            if (!string.Equals(kept.Fingerprint, insight.Fingerprint, StringComparison.Ordinal))
            {
                // A changed signal is a new card: it opens again and the explanation of the old one no longer holds.
                kept.Fingerprint = insight.Fingerprint;
                kept.Status = ProfessionalServicesInsightStatus.Open;
                kept.DetectedUtc = now;
                kept.StatusChangedUtc = null;
                kept.StatusChangedByUserId = null;
                ClearExplanation(kept);
            }

            kept.SubjectName = insight.SubjectName;
            kept.AccountId = insight.AccountId;
            kept.Severity = insight.Severity;
            kept.Reasons = insight.Reasons;
            kept.AsOf = insight.AsOf;
            kept.LastSeenUtc = now;
            await _session.SaveAsync(kept, collection: ProfessionalServicesAnalyticsConstants.CollectionName, cancellationToken: cancellationToken);
        }

        foreach (var (key, kept) in current)
        {
            if (seen.Contains(key))
            {
                continue;
            }

            kept.Status = ProfessionalServicesInsightStatus.Cleared;
            kept.StatusChangedUtc = now;
            kept.StatusChangedByUserId = null;
            await _session.SaveAsync(kept, collection: ProfessionalServicesAnalyticsConstants.CollectionName, cancellationToken: cancellationToken);
        }

        var cutoff = now - _clearedKept;

        foreach (var old in await _session.Query<ProfessionalServicesInsight, InsightIndex>(index => index.Status == cleared && index.LastSeenUtc < cutoff, collection: ProfessionalServicesAnalyticsConstants.CollectionName).ListAsync(cancellationToken))
        {
            _session.Delete(old, ProfessionalServicesAnalyticsConstants.CollectionName);
        }

        return seen.Count;
    }

    /// <summary>
    /// Lists the insights in a state, the most severe and the latest first.
    /// </summary>
    /// <param name="status">The state, or <see langword="null"/> for every state but cleared.</param>
    /// <param name="kind">The kind, or <see langword="null"/> for both.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>At most 1,000 insights.</returns>
    public async Task<IReadOnlyList<ProfessionalServicesInsight>> GetLatestAsync(ProfessionalServicesInsightStatus? status, ProfessionalServicesInsightKind? kind, CancellationToken cancellationToken = default)
    {
        // Values compared in a query are computed first: YesSql doesn't translate a method call such as ToString().
        var cleared = nameof(ProfessionalServicesInsightStatus.Cleared);
        var wanted = status?.ToString();
        var query = wanted is not null
            ? _session.Query<ProfessionalServicesInsight, InsightIndex>(index => index.Status == wanted, collection: ProfessionalServicesAnalyticsConstants.CollectionName)
            : _session.Query<ProfessionalServicesInsight, InsightIndex>(index => index.Status != cleared, collection: ProfessionalServicesAnalyticsConstants.CollectionName);

        if (kind is { } value)
        {
            var name = value.ToString();
            query = query.Where(index => index.Kind == name);
        }

        return [.. await query
            .OrderByDescending(index => index.Severity)
            .ThenByDescending(index => index.LastSeenUtc)
            .ThenBy(index => index.ItemId)
            .Take(1_000)
            .ListAsync(cancellationToken)];
    }

    /// <summary>
    /// Finds an insight.
    /// </summary>
    public async Task<ProfessionalServicesInsight> FindAsync(string id, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(id)
            ? null
            : await _session.Query<ProfessionalServicesInsight, InsightIndex>(index => index.ItemId == id, collection: ProfessionalServicesAnalyticsConstants.CollectionName).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Dismisses an insight, marks it handled, or opens it again.
    /// </summary>
    /// <param name="insight">The insight.</param>
    /// <param name="status"><see cref="ProfessionalServicesInsightStatus.Dismissed"/>, <see cref="ProfessionalServicesInsightStatus.Handled"/> or
    /// <see cref="ProfessionalServicesInsightStatus.Open"/>.</param>
    /// <param name="userId">Who did it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it changed; a cleared insight can't change.</returns>
    public async Task<bool> SetStatusAsync(ProfessionalServicesInsight insight, ProfessionalServicesInsightStatus status, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insight);

        if (status == ProfessionalServicesInsightStatus.Cleared || insight.Status == ProfessionalServicesInsightStatus.Cleared || insight.Status == status)
        {
            return false;
        }

        insight.Status = status;
        insight.StatusChangedUtc = _clock.UtcNow;
        insight.StatusChangedByUserId = status == ProfessionalServicesInsightStatus.Open ? null : userId;
        await _session.SaveAsync(insight, collection: ProfessionalServicesAnalyticsConstants.CollectionName, cancellationToken: cancellationToken);

        return true;
    }

    /// <summary>
    /// Keeps the explanation and next step a person accepted from an AI draft.
    /// </summary>
    public async Task SetExplanationAsync(ProfessionalServicesInsight insight, string explanation, string nextStep, string suggestionId, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insight);

        insight.Explanation = explanation;
        insight.NextStep = nextStep;
        insight.ExplanationSuggestionId = suggestionId;
        insight.ExplainedByUserId = userId;
        insight.ExplainedUtc = _clock.UtcNow;
        await _session.SaveAsync(insight, collection: ProfessionalServicesAnalyticsConstants.CollectionName, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Takes away the explanation that came from a suggestion, when it is still the one shown.
    /// </summary>
    /// <returns><see langword="true"/> when it was taken away.</returns>
    public async Task<bool> RemoveExplanationAsync(ProfessionalServicesInsight insight, string suggestionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insight);

        if (!string.Equals(insight.ExplanationSuggestionId, suggestionId, StringComparison.Ordinal))
        {
            return false;
        }

        ClearExplanation(insight);
        await _session.SaveAsync(insight, collection: ProfessionalServicesAnalyticsConstants.CollectionName, cancellationToken: cancellationToken);

        return true;
    }

    private static void ClearExplanation(ProfessionalServicesInsight insight)
    {
        insight.Explanation = null;
        insight.NextStep = null;
        insight.ExplanationSuggestionId = null;
        insight.ExplainedByUserId = null;
        insight.ExplainedUtc = null;
    }

    private static (ProfessionalServicesInsightKind, string, string) Key(ProfessionalServicesInsight insight)
        => (insight.Kind, insight.SubjectKind ?? string.Empty, insight.SubjectId ?? string.Empty);

    // An account card is named after the account (a content item), read once for all of them.
    private async Task NameAccountsAsync(IReadOnlyList<ProfessionalServicesInsight> insights)
    {
        var ids = insights
            .Where(insight => insight.SubjectKind == ProfessionalServicesInsightSubjects.Account && string.IsNullOrEmpty(insight.SubjectName))
            .Select(insight => insight.SubjectId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (ids.Length == 0 || _contentManager is null)
        {
            return;
        }

        var names = (await _contentManager.GetAsync(ids))
            .Where(item => item is not null)
            .ToDictionary(item => item.ContentItemId, item => item.DisplayText, StringComparer.Ordinal);

        foreach (var insight in insights.Where(insight => insight.SubjectKind == ProfessionalServicesInsightSubjects.Account))
        {
            insight.SubjectName ??= names.GetValueOrDefault(insight.SubjectId);
        }
    }
}
