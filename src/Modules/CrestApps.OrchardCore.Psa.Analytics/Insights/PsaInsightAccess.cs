using System.Security.Claims;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.DataSources;

namespace CrestApps.OrchardCore.Psa.Analytics.Insights;

/// <summary>
/// What of the insight cards a person may see. The detection runs as the site's super user, so each card is checked
/// against the person's own scope when it is shown, through the same data sets as the PSA KPIs, read as the person:
/// <list type="bullet">
/// <item>every card needs <see cref="PsaAnalyticsPermissions.ViewPsaAnalytics"/>;</item>
/// <item>a reason counted from tickets shows only when the person sees every ticket it counted (the <c>Tickets</c> data
/// set, read once for all the cards);</item>
/// <item>a card about an agreement shows only when the person sees the agreement (the <c>AgreementRegister</c> data
/// set);</item>
/// <item>a reason with money shows only with <see cref="PsaAnalyticsPermissions.ViewPsaFinancials"/>.</item>
/// </list>
/// A card left with no reason the person may see is not shown. What is shown is a copy with the reasons the person may
/// see and the severity of those; its accepted AI explanation only when they see every reason it was written from.
/// Changing a card (dismiss, handle, open again, explain) needs <see cref="PsaAnalyticsPermissions.ManagePsaInsights"/> and
/// seeing every reason of it: the card is shared, so a person who sees part of it would decide for those who see the rest.
/// </summary>
public sealed class PsaInsightAccess
{
    private readonly IAuthorizationService _authorizationService;
    private readonly PsaKpiDataLoader _loader;

    public PsaInsightAccess(IAuthorizationService authorizationService, PsaKpiDataLoader loader)
    {
        _authorizationService = authorizationService;
        _loader = loader;
    }

    /// <summary>
    /// Whether a person may see insight cards at all.
    /// </summary>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user)
        => user?.Identity?.IsAuthenticated == true && await _authorizationService.AuthorizeAsync(user, PsaAnalyticsPermissions.ViewPsaAnalytics);

    /// <summary>
    /// Whether a person may change the cards they see with every reason.
    /// </summary>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user)
        => await CanViewAsync(user) && await _authorizationService.AuthorizeAsync(user, PsaAnalyticsPermissions.ManagePsaInsights);

    /// <summary>
    /// Keeps the cards a person may see, each with only the reasons they may see.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="insights">The cards.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Copies of the cards the person may see, in the same order.</returns>
    public async Task<IReadOnlyList<PsaInsight>> FilterAsync(ClaimsPrincipal user, IReadOnlyList<PsaInsight> insights, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insights);

        if (insights.Count == 0 || !await CanViewAsync(user))
        {
            return [];
        }

        var financials = await _authorizationService.AuthorizeAsync(user, PsaAnalyticsPermissions.ViewPsaFinancials);
        var manages = await _authorizationService.AuthorizeAsync(user, PsaAnalyticsPermissions.ManagePsaInsights);
        var tickets = await TicketsAsync(user, insights, cancellationToken);
        var agreements = await AgreementsAsync(user, insights, cancellationToken);
        var visible = new List<PsaInsight>();

        foreach (var insight in insights)
        {
            if (insight.SubjectKind == PsaInsightSubjects.Agreement && agreements?.Contains(insight.SubjectId ?? string.Empty) != true)
            {
                continue;
            }

            var reasons = insight.Reasons
                .Where(reason => financials || !reason.Financial)
                .Where(reason => reason.Tickets is null || Sees(tickets, reason.Tickets))
                .ToList();

            if (reasons.Count == 0)
            {
                continue;
            }

            visible.Add(Copy(insight, reasons, manages));
        }

        return visible;
    }

    /// <summary>
    /// Finds whether a person may see a card, and returns the copy they see.
    /// </summary>
    public async Task<PsaInsight> FilterAsync(ClaimsPrincipal user, PsaInsight insight, CancellationToken cancellationToken = default)
        => insight is null ? null : await FilterAsync(user, [insight], cancellationToken) is [var visible] ? visible : null;

    /// <summary>
    /// Finds whether a person may change a card: they hold <see cref="PsaAnalyticsPermissions.ManagePsaInsights"/> and see
    /// the card with every reason it has.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="insight">The card as it is stored, with all its reasons.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when the person may change it.</returns>
    public async Task<bool> CanManageAsync(ClaimsPrincipal user, PsaInsight insight, CancellationToken cancellationToken = default)
        => (await FilterAsync(user, insight, cancellationToken))?.CanManage == true;

    // Whether the person sees at least as many of the tickets in the range, of the account or desk, as were counted.
    private static bool Sees(IReadOnlyList<VisibleTicket> tickets, PsaInsightTicketEvidence evidence)
    {
        if (tickets is null)
        {
            return false;
        }

        var count = tickets.Count(ticket => ticket.CreatedUtc >= evidence.FromUtc
            && ticket.CreatedUtc < evidence.ToUtc
            && (evidence.AccountId is null || string.Equals(ticket.AccountId, evidence.AccountId, StringComparison.Ordinal))
            && (evidence.DeskId is null || string.Equals(ticket.DeskId, evidence.DeskId, StringComparison.Ordinal)));

        return count >= evidence.Count;
    }

    // The tickets the person sees in the ranges the reasons counted; null when none can be read.
    private async Task<IReadOnlyList<VisibleTicket>> TicketsAsync(ClaimsPrincipal user, IReadOnlyList<PsaInsight> insights, CancellationToken cancellationToken)
    {
        var ranges = insights.SelectMany(insight => insight.Reasons).Where(reason => reason.Tickets is not null).Select(reason => reason.Tickets).ToList();

        if (ranges.Count == 0)
        {
            return [];
        }

        var from = ranges.Min(range => range.FromUtc);
        var to = ranges.Max(range => range.ToUtc);
        var rows = await _loader.ReadFieldsAsync(
            "Tickets",
            "Tickets",
            user,
            [new DataCondition { Field = "CreatedUtc", Operator = DataFilterOperator.Between, Values = [from, to] }],
            ["TicketId", "AccountId", "DeskId", "CreatedUtc"],
            cancellationToken);

        return rows?
            .Where(row => row.Utc("CreatedUtc") is not null)
            .Select(row => new VisibleTicket(row.Text("AccountId"), row.Text("DeskId"), row.Utc("CreatedUtc").Value))
            .ToList();
    }

    // The agreements the person sees, when a card is about one; null when none can be read.
    private async Task<HashSet<string>> AgreementsAsync(ClaimsPrincipal user, IReadOnlyList<PsaInsight> insights, CancellationToken cancellationToken)
    {
        if (!insights.Any(insight => insight.SubjectKind == PsaInsightSubjects.Agreement))
        {
            return [];
        }

        var rows = await _loader.ReadFieldsAsync("Agreements", "AgreementRegister", user, [], ["AgreementId"], cancellationToken);

        return rows?
            .Select(row => row.Text("AgreementId"))
            .Where(id => !string.IsNullOrEmpty(id))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static PsaInsight Copy(PsaInsight insight, List<PsaInsightReason> reasons, bool manages)
    {
        var whole = reasons.Count == insight.Reasons.Count;

        return new()
        {
            ItemId = insight.ItemId,
            Kind = insight.Kind,
            SubjectKind = insight.SubjectKind,
            SubjectId = insight.SubjectId,
            SubjectName = insight.SubjectName,
            AccountId = insight.AccountId,
            Severity = reasons.Max(reason => reason.Severity),
            Status = insight.Status,
            Fingerprint = insight.Fingerprint,
            Reasons = reasons,
            AsOf = insight.AsOf,
            DetectedUtc = insight.DetectedUtc,
            LastSeenUtc = insight.LastSeenUtc,
            StatusChangedUtc = insight.StatusChangedUtc,
            StatusChangedByUserId = insight.StatusChangedByUserId,
            Explanation = whole ? insight.Explanation : null,
            NextStep = whole ? insight.NextStep : null,
            ExplanationSuggestionId = whole ? insight.ExplanationSuggestionId : null,
            ExplainedByUserId = whole ? insight.ExplainedByUserId : null,
            ExplainedUtc = whole ? insight.ExplainedUtc : null,
            CanManage = whole && manages,
        };
    }

    private sealed record VisibleTicket(string AccountId, string DeskId, DateTime CreatedUtc);
}
