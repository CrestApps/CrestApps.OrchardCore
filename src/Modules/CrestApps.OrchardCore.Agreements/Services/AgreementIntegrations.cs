using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Agreements as a rate card scope (plan M05 F, M09 J): a rate card can apply to work charged to an agreement.
/// </summary>
internal sealed class AgreementRateScopeProvider : IRateScopeProvider
{
    private readonly ISession _session;

    public AgreementRateScopeProvider(ISession session)
    {
        _session = session;
    }

    public string ScopeKind => RatesConstants.ScopeKinds.Agreement;

    public async Task<IReadOnlyList<RateScopeChoice>> SearchAsync(string text, int count, CancellationToken cancellationToken = default)
    {
        var query = _session.QueryIndex<AgreementIndex>(collection: AgreementsConstants.CollectionName);

        if (!string.IsNullOrWhiteSpace(text))
        {
            var term = text.Trim();
            query = _session.QueryIndex<AgreementIndex>(index => index.Name.Contains(term) || index.Number.Contains(term), collection: AgreementsConstants.CollectionName);
        }

        return [.. (await query.OrderBy(index => index.Number).Take(Math.Clamp(count, 1, 50)).ListAsync(cancellationToken))
            .Select(index => new RateScopeChoice(new RecordRef(AgreementsConstants.RecordKind, index.ItemId), $"{index.Number} {index.Name}".Trim()))];
    }

    public async Task<string> GetDisplayTextAsync(RecordRef scope, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(scope.Kind, AgreementsConstants.RecordKind, StringComparison.Ordinal) || string.IsNullOrEmpty(scope.Id))
        {
            return null;
        }

        var id = scope.Id;
        var index = await _session.QueryIndex<AgreementIndex>(candidate => candidate.ItemId == id, collection: AgreementsConstants.CollectionName).FirstOrDefaultAsync(cancellationToken);

        return index is null ? null : $"{index.Number} {index.Name}".Trim();
    }
}

/// <summary>
/// Keeps a work role or a rate card that an agreement's coverage rule names from being deleted (plan M09 G).
/// </summary>
internal sealed class AgreementCoverageRateUsage : IRateUsage
{
    private readonly ISession _session;

    internal readonly IStringLocalizer S;

    public AgreementCoverageRateUsage(ISession session, IStringLocalizer<AgreementCoverageRateUsage> stringLocalizer)
    {
        _session = session;
        S = stringLocalizer;
    }

    public async Task<IReadOnlyList<string>> GetUsagesAsync(RecordRef record, CancellationToken cancellationToken = default)
    {
        var id = record.Id;

        if (string.IsNullOrEmpty(id))
        {
            return [];
        }

        var query = record.Kind switch
        {
            RatesConstants.RecordKinds.WorkRole => _session.QueryIndex<AgreementCoverageIndex>(index => index.WorkRoleId == id, collection: AgreementsConstants.CollectionName),
            RatesConstants.RecordKinds.RateCard => _session.QueryIndex<AgreementCoverageIndex>(index => index.RateCardId == id, collection: AgreementsConstants.CollectionName),
            _ => null,
        };

        if (query is null)
        {
            return [];
        }

        var agreements = (await query.ListAsync(cancellationToken)).Select(index => index.AgreementId).Distinct(StringComparer.Ordinal).Count();

        return agreements == 0 ? [] : [S["{0} agreement coverage rules", agreements].Value];
    }
}

/// <summary>
/// Tells coverage time windows whether work starts inside a Business Hours schedule's open hours.
/// </summary>
internal sealed class BusinessHoursTimeWindow : IAgreementTimeWindow
{
    private readonly IOpenHoursService _openHours;

    public BusinessHoursTimeWindow(IOpenHoursService openHours)
    {
        _openHours = openHours;
    }

    public Task<bool?> IsInsideAsync(string scheduleId, DateTime utc, CancellationToken cancellationToken = default)
        => _openHours.IsOpenAsync(scheduleId, utc, cancellationToken: cancellationToken);
}
