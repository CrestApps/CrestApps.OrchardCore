using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Keeps time charged to an agreement's hours off other invoices: the agreement pays for it, and what goes past its hours
/// is billed once its period closes, or shown as not billed while they have no rate. Only time the agreement counts is
/// kept: done on a day of its term, while it has hours, and logged, or let go by an invoice, while the agreement still looks for it. Time done on the
/// days of a renewal that isn't active yet is kept too: the renewal counts it once it is.
/// </summary>
internal sealed class AgreementTimeCoverage : IBillableCoverage
{
    private readonly IServiceProvider _services;

    // Resolved when needed: agreements and invoices are built from each other's services.
    public AgreementTimeCoverage(IServiceProvider services)
    {
        _services = services;
    }

    /// <inheritdoc/>
    public async Task<bool> IsCoveredAsync(BillableCandidate candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        if (candidate.Kind != DocumentLineKind.Time
            || !string.Equals(candidate.ChargedTo.Kind, AgreementsConstants.RecordKind, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrEmpty(candidate.ChargedTo.Id)
            || await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(candidate.ChargedTo.Id, cancellationToken) is not { } charged)
        {
            return false;
        }

        // Work done after an agreement's end counts in its renewal.
        var startUtc = candidate.StartUtc ?? AgreementPeriods.StartOfDayUtc(charged, candidate.Date);
        var agreement = await _services.GetRequiredService<IAgreementVersionService>().FindVersionAtAsync(charged.ItemId, startUtc, cancellationToken);

        if (agreement is null || agreement.Status is AgreementStatus.Draft or AgreementStatus.PendingSignature && string.IsNullOrEmpty(agreement.ParentAgreementId))
        {
            return false;
        }

        var day = AgreementPeriods.DayOf(agreement, startUtc);
        var counting = CountingOn(agreement, day);

        if (counting.Count == 0 || candidate.LoggedUtc is not { } loggedUtc)
        {
            return counting.Count > 0;
        }

        var later = await ListLaterAsync(agreement, cancellationToken);

        // What was counted stays the agreement's. The rest is while it is still looked for: time an invoice let go of too
        // late for that is offered again, or it would be in neither.
        if (IsCounted([agreement, .. later], candidate))
        {
            return true;
        }

        return counting.Exists(hours => IsLookedFor(hours, agreement, later, day, loggedUtc, candidate));
    }

    /// <summary>
    /// Gives the hours of an agreement that time done on a day counts in.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="day">The day.</param>
    /// <returns>The kind and id of each.</returns>
    internal static List<(EntitlementKind Kind, string Id)> CountingOn(Agreement agreement, DateOnly day)
    {
        if (day < agreement.StartDate || AgreementPeriods.LastDayOf(agreement) < day)
        {
            return [];
        }

        // A period closed while the agreement had hours it no longer has counts the time done in it. A suspension changes
        // nothing: time done during one uses the hours all the same.
        return [.. AgreementBalanceService.EntitlementsOf(agreement)
            .Where(entitlement => IsTime(entitlement.Kind) && !(entitlement.From > day))
            .Select(entitlement => (entitlement.Kind, entitlement.Id))
            .Concat((agreement.ClosedPeriods ?? []).Where(period => IsTime(period.Kind) && period.Start <= day && period.End >= day).Select(period => (period.Kind, period.EntitlementId)))
            .Distinct()];
    }

    // Whether time was logged early enough for its hours to count it: before its period closed, or while late work was still
    // looked for. The same rules as AgreementPeriodCloser and AgreementBalanceService have.
    private static bool IsLookedFor((EntitlementKind Kind, string Id) hours, Agreement agreement, List<Agreement> later, DateOnly day, DateTime loggedUtc, BillableCandidate candidate)
    {
        List<Agreement> versions = [agreement, .. later.Where(version => !(AgreementPeriods.LastDayOf(version) < version.StartDate)
            && AgreementBalanceService.EntitlementsOf(version).Any(entitlement => entitlement.Kind == hours.Kind && string.Equals(entitlement.Id, hours.Id, StringComparison.Ordinal)))];
        var closed = versions
            .SelectMany(version => version.ClosedPeriods ?? [])
            .Where(period => period.ClosedUtc <= loggedUtc && period.Kind == hours.Kind && string.Equals(period.EntitlementId, hours.Id, StringComparison.Ordinal))
            .ToList();

        if (closed.Find(period => period.Start <= day && period.End >= day) is { } own && own.End < closed.Max(period => period.End).AddDays(1 - AgreementsConstants.LateUsageDays))
        {
            return false;
        }

        var last = versions[^1];

        if (AgreementPeriods.LastDayOf(last)?.AddDays(AgreementsConstants.LateWorkDays) is not { } until)
        {
            return true;
        }

        var logged = AgreementPeriods.DayOf(last, loggedUtc);

        // On the last day it depends on whether the agreement was still looked at after it was logged.
        return logged < until
            || logged == until && (!last.PeriodsSettled || last.LateWorkUntil is not null);
    }

    // Whether a closed period or a late adjustment counts it. A negative amount took back what one before it counted.
    private static bool IsCounted(IEnumerable<Agreement> versions, BillableCandidate candidate)
        => versions
            .SelectMany(version => (version.ClosedPeriods ?? []).SelectMany(period => period.Counted ?? [])
                .Concat((version.LateAdjustments ?? []).SelectMany(adjustment => adjustment.Counted ?? [])))
            .Where(entry => string.Equals(entry.EntryId, candidate.OriginId ?? candidate.Id, StringComparison.Ordinal))
            .GroupBy(entry => entry.Source, StringComparer.Ordinal)
            .Any(source => source.Sum(entry => entry.Amount) > 0);

    private async Task<List<Agreement>> ListLaterAsync(Agreement agreement, CancellationToken cancellationToken)
    {
        var later = new List<Agreement>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { agreement.ItemId };

        // An imported chain can be a loop.
        for (var id = agreement.RenewedById; !string.IsNullOrEmpty(id) && seen.Add(id) && await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(id, cancellationToken) is { } version; id = version.RenewedById)
        {
            later.Add(version);
        }

        return later;
    }

    private static bool IsTime(EntitlementKind kind)
        => kind is EntitlementKind.Hours or EntitlementKind.Unlimited;
}
