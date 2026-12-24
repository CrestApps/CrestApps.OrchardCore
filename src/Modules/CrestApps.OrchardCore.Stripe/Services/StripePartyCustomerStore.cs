using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Stripe.Indexes;
using CrestApps.OrchardCore.Stripe.Models;
using YesSql;

namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// Remembers the Stripe customer of each party that isn't a user, one per Stripe mode.
/// </summary>
public interface IStripePartyCustomerStore
{
    /// <summary>
    /// Returns the identifier of a party's Stripe customer in one mode, or <see langword="null"/> when none is known.
    /// </summary>
    /// <param name="party">The party.</param>
    /// <param name="isLive">Whether the customer of Stripe's live mode is wanted.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<string> FindAsync(PartyRef party, bool isLive, CancellationToken cancellationToken = default);

    /// <summary>
    /// Remembers a party's Stripe customer in one mode, in place of the one known before.
    /// </summary>
    /// <param name="party">The party.</param>
    /// <param name="isLive">Whether the customer is in Stripe's live mode.</param>
    /// <param name="customerId">The identifier of the customer at Stripe.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task SaveAsync(PartyRef party, bool isLive, string customerId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The YesSql implementation of <see cref="IStripePartyCustomerStore"/>.
/// </summary>
internal sealed class StripePartyCustomerStore : IStripePartyCustomerStore
{
    private readonly ISession _session;

    public StripePartyCustomerStore(ISession session)
    {
        _session = session;
    }

    /// <inheritdoc/>
    public async Task<string> FindAsync(PartyRef party, bool isLive, CancellationToken cancellationToken = default)
        => (await FindRecordAsync(party, isLive, cancellationToken))?.CustomerId;

    /// <inheritdoc/>
    public async Task SaveAsync(PartyRef party, bool isLive, string customerId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(customerId);

        var record = await FindRecordAsync(party, isLive, cancellationToken) ??
            new StripePartyCustomer { OwnerKind = party.Kind, OwnerId = party.Id, IsLive = isLive };

        record.CustomerId = customerId;

        await _session.SaveAsync(record, cancellationToken: cancellationToken);
    }

    private async Task<StripePartyCustomer> FindRecordAsync(PartyRef party, bool isLive, CancellationToken cancellationToken)
    {
        if (party.IsEmpty)
        {
            return null;
        }

        var records = await _session
            .Query<StripePartyCustomer, StripePartyCustomerIndex>(index => index.OwnerId == party.Id && index.OwnerKind == party.Kind && index.IsLive == isLive)
            .ListAsync(cancellationToken);

        // Some databases compare text without regard to case; another party's customer must never be taken.
        return records.FirstOrDefault(record => new PartyRef(record.OwnerKind, record.OwnerId) == party);
    }
}
