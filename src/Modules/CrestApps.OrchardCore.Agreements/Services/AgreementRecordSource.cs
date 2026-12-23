using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Localization;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Makes agreements a record kind (<see cref="AgreementsConstants.RecordKind"/>), so any module can pick an agreement
/// with the shared record picker and show its number and name without referencing Agreements. A user finds only the
/// agreements of the accounts <see cref="IAgreementAccessService"/> lets them see, by number or name.
/// </summary>
internal sealed class AgreementRecordSource : IRecordSource
{
    private readonly ISession _session;
    private readonly AgreementStore _store;
    private readonly IAgreementAccessService _access;
    private readonly AdminOptions _adminOptions;

    public AgreementRecordSource(
        ISession session,
        AgreementStore store,
        IAgreementAccessService access,
        IOptions<AdminOptions> adminOptions)
    {
        _session = session;
        _store = store;
        _access = access;
        _adminOptions = adminOptions.Value;
    }

    public string Kind => AgreementsConstants.RecordKind;

    [JsonIgnore]
    public LocalizationSource DisplayName => LocalizationSource.Create<AgreementRecordSource>("Agreement");

    public async Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => await _access.GetScopeAsync(user, cancellationToken) is { } scope && (scope.All || scope.AccountIds.Count > 0);

    public async Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(search);

        if (search.Count <= 0 || await _access.GetScopeAsync(search.User, cancellationToken) is not { } scope || (!scope.All && scope.AccountIds.Count == 0))
        {
            return [];
        }

        var query = _session.QueryIndex<AgreementIndex>(collection: AgreementsConstants.CollectionName);

        if (!scope.All)
        {
            var accountIds = scope.AccountIds.ToArray();

            query = query.Where(index => index.AccountId.IsIn(accountIds));
        }

        if (!string.IsNullOrWhiteSpace(search.Text))
        {
            var text = search.Text.Trim();

            query = query.Where(index => index.Number.Contains(text) || index.Name.Contains(text));
        }

        var rows = await query
            .OrderByDescending(index => index.Number)
            .Take(Math.Clamp(search.Count, 1, 50))
            .ListAsync(cancellationToken);

        return [.. rows.Select(row => Summary(row.ItemId, row.Number, row.Name, row.Status))];
    }

    public async Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        if (wanted.Length == 0)
        {
            return new Dictionary<string, RecordSummary>(StringComparer.Ordinal);
        }

        return (await _store.GetAsync(wanted, cancellationToken))
            .ToDictionary(agreement => agreement.ItemId, agreement => Summary(agreement.ItemId, agreement.Number, agreement.Name, agreement.Status.ToString()), StringComparer.Ordinal);
    }

    public async Task<bool> CanViewAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
        => !string.IsNullOrEmpty(id)
            && await _access.GetScopeAsync(user, cancellationToken) is { } scope
            && await _store.FindByIdAsync(id, cancellationToken) is Agreement agreement
            && scope.Includes(agreement.AccountId);

    private RecordSummary Summary(string id, string number, string name, string status)
        => new()
        {
            Id = id,
            Title = $"{number} {name}".Trim(),
            Description = status,
            AdminUrl = $"~/{_adminOptions.AdminUrlPrefix}/agreements/edit/{id}",
        };
}
