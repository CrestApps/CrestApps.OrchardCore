using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The estimates (quotes) a customer's portal user sees: those addressed to a party the user may act for in billing (an
/// account they administer, their customer record or themselves), never a draft or one waiting for internal approval. Each
/// opens on the estimate's own signed page, where it is accepted, signed or declined.
/// </summary>
public sealed class EstimatePortalService
{
    /// <summary>
    /// The most estimates the portal lists.
    /// </summary>
    public const int MaxListed = 100;

    private readonly IEstimateManager _estimates;
    private readonly IPartyMembershipService _membership;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimatePortalService"/> class.
    /// </summary>
    public EstimatePortalService(IEstimateManager estimates, IPartyMembershipService membership)
    {
        _estimates = estimates;
        _membership = membership;
    }

    /// <summary>
    /// Lists the user's estimates, newest first.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The estimates.</returns>
    public async Task<IReadOnlyList<Estimate>> ListAsync(string userId, CancellationToken cancellationToken = default)
    {
        var parties = await GetPartiesAsync(userId, cancellationToken);

        // No party, no estimate: an empty filter would mean every estimate.
        if (parties.Count == 0)
        {
            return [];
        }

        var page = await _estimates.PageAsync(1, MaxListed, new EstimateQuery { BillTo = parties }, cancellationToken);

        return [.. page.Entries.Where(IsSent)];
    }

    /// <summary>
    /// Finds one of the user's estimates, or <see langword="null"/> when there is none the user may see.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The estimate, or <see langword="null"/>.</returns>
    public async Task<Estimate> FindAsync(string userId, string estimateId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(estimateId) ||
            await _estimates.FindByIdAsync(estimateId, cancellationToken) is not { } estimate ||
            !IsSent(estimate) ||
            estimate.BillTo?.Party is not { IsEmpty: false } party)
        {
            return null;
        }

        return (await GetPartiesAsync(userId, cancellationToken)).Contains(party) ? estimate : null;
    }

    /// <summary>
    /// Tells whether the customer may see an estimate: it was sent. A draft that was canceled never was.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <returns>Whether it was sent.</returns>
    public static bool IsSent(Estimate estimate)
    {
        ArgumentNullException.ThrowIfNull(estimate);

        return estimate.Status is not EstimateStatus.Draft && estimate.SentUtc is not null;
    }

    private async Task<List<PartyRef>> GetPartiesAsync(string userId, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(userId)
            ? []
            : [.. (await _membership.GetPartiesAsync(userId, PartyAccess.Billing, cancellationToken) ?? [])
                .Where(party => !party.IsEmpty && !string.Equals(party.Kind, PartyKinds.Guest, StringComparison.Ordinal))
                .Distinct()];
}
