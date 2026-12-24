using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// The agreements a customer's portal user sees: those of the accounts the user is a member of, never a draft, with the
/// balances of their entitlements and nothing of their prices, costs or usage entries.
/// </summary>
public sealed class AgreementPortalService
{
    /// <summary>
    /// The most agreements the portal lists.
    /// </summary>
    public const int MaxListed = 200;

    private static readonly string _draft = nameof(AgreementStatus.Draft);

    private readonly ISession _session;
    private readonly IAgreementManager _agreements;
    private readonly IAgreementBalanceService _balances;
    private readonly IPartyMembershipService _membership;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementPortalService"/> class.
    /// </summary>
    public AgreementPortalService(ISession session, IAgreementManager agreements, IAgreementBalanceService balances, IPartyMembershipService membership)
    {
        _session = session;
        _agreements = agreements;
        _balances = balances;
        _membership = membership;
    }

    /// <summary>
    /// Lists the agreements of the user's accounts, newest first.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agreements.</returns>
    public async Task<IReadOnlyList<PortalAgreement>> ListAsync(string userId, CancellationToken cancellationToken = default)
    {
        var accounts = await GetAccountIdsAsync(userId, cancellationToken);

        if (accounts.Count == 0)
        {
            return [];
        }

        var agreements = await _session.Query<Agreement, AgreementIndex>(
            index => index.AccountId.IsIn(accounts) && index.Status != _draft,
            collection: AgreementsConstants.CollectionName)
            .OrderByDescending(index => index.Id)
            .Take(MaxListed)
            .ListAsync(cancellationToken);

        return [.. agreements.Select(agreement => ToPortal(agreement, []))];
    }

    /// <summary>
    /// Finds one agreement of the user's accounts with its balances today, or <see langword="null"/> when there is none the
    /// user may see.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The agreement, or <see langword="null"/>.</returns>
    public async Task<PortalAgreement> FindAsync(string userId, string agreementId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(agreementId) ||
            await _agreements.FindByIdAsync(agreementId, cancellationToken) is not { } agreement ||
            agreement.Status == AgreementStatus.Draft ||
            string.IsNullOrEmpty(agreement.AccountId) ||
            !(await GetAccountIdsAsync(userId, cancellationToken)).Contains(agreement.AccountId, StringComparer.Ordinal))
        {
            return null;
        }

        var balances = await _balances.GetEntitlementBalancesAsync(agreement, cancellationToken: cancellationToken);

        return ToPortal(agreement, balances);
    }

    private async Task<List<string>> GetAccountIdsAsync(string userId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(userId)
            ? []
            : [.. (await _membership.GetPartiesAsync(userId, cancellationToken) ?? [])
                .Where(party => !party.IsEmpty && string.Equals(party.Kind, PartyKinds.Account, StringComparison.Ordinal))
                .Select(party => party.Id)
                .Distinct(StringComparer.Ordinal)];

    // Only what the customer may read: no additions, prices, rates, notes or usage entries.
    private static PortalAgreement ToPortal(Agreement agreement, IReadOnlyList<EntitlementBalance> balances)
        => new()
        {
            Id = agreement.ItemId,
            Number = agreement.Number,
            Name = agreement.Name,
            Kind = agreement.Kind,
            Status = agreement.Status,
            StartDate = agreement.StartDate,
            EndDate = agreement.EndDate,
            Currency = agreement.Currency,
            Balances = [.. balances
                .Where(balance => balance.Entitlement is not null)
                .Select(balance => new PortalEntitlementBalance
                {
                    Name = balance.Entitlement.Name,
                    Kind = balance.Entitlement.Kind,
                    PeriodStart = balance.Current?.Start,
                    PeriodEnd = balance.Current?.End,
                    Allowance = balance.Current?.Allowance,
                    Used = balance.Current?.Used ?? 0m,
                    Left = balance.Current?.Left ?? 0m,
                })],
        };
}

/// <summary>
/// An agreement as its customer sees it in the portal.
/// </summary>
public sealed class PortalAgreement
{
    /// <summary>Gets or sets the agreement's id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets its number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets its name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets its kind.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets its status.</summary>
    public AgreementStatus Status { get; set; }

    /// <summary>Gets or sets the day it starts.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the day it ends, if it does.</summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>Gets or sets its currency, for money entitlements.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the balances of its entitlements in their current period.</summary>
    public IReadOnlyList<PortalEntitlementBalance> Balances { get; set; } = [];
}

/// <summary>
/// The balance of an entitlement in its current period, as its customer sees it.
/// </summary>
public sealed class PortalEntitlementBalance
{
    /// <summary>Gets or sets the entitlement's name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets its kind; hours are counted in minutes.</summary>
    public EntitlementKind Kind { get; set; }

    /// <summary>Gets or sets the first day of the current period.</summary>
    public DateOnly? PeriodStart { get; set; }

    /// <summary>Gets or sets the last day of the current period.</summary>
    public DateOnly? PeriodEnd { get; set; }

    /// <summary>Gets or sets what the period gives, or <see langword="null"/> when it is unlimited.</summary>
    public decimal? Allowance { get; set; }

    /// <summary>Gets or sets what was used.</summary>
    public decimal Used { get; set; }

    /// <summary>Gets or sets what is left.</summary>
    public decimal Left { get; set; }
}
