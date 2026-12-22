using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="IPaymentMethodOwnerResolver"/>: the payer, then the
/// <see cref="PartyBillingProfile.PaymentMethodOwner"/> its billing profile names, read through
/// <see cref="IPartyBillingProfileService"/> when a module keeps billing profiles. Payment methods are looked up under
/// the exact kind they are kept under, so a kind written in another case is returned as its party source registered it.
/// </summary>
public sealed class DefaultPaymentMethodOwnerResolver : IPaymentMethodOwnerResolver
{
    private readonly IPartyBillingProfileService _billingProfiles;
    private readonly IPartyDirectory _directory;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultPaymentMethodOwnerResolver"/> class.
    /// </summary>
    /// <param name="billingProfiles">The billing profile service; <see langword="null"/> when no module keeps billing profiles.</param>
    /// <param name="directory">The party directory, which knows how each kind is written; <see langword="null"/> when no module keeps parties.</param>
    public DefaultPaymentMethodOwnerResolver(
        IPartyBillingProfileService billingProfiles = null,
        IPartyDirectory directory = null)
    {
        _billingProfiles = billingProfiles;
        _directory = directory;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PartyRef>> GetOwnersAsync(PartyRef payer, CancellationToken cancellationToken = default)
    {
        if (payer.IsEmpty)
        {
            return [];
        }

        payer = WithRegisteredKind(payer);

        var owners = new List<PartyRef> { payer };

        if (_billingProfiles is not null &&
            await _billingProfiles.GetAsync(payer, cancellationToken) is { PaymentMethodOwner.IsEmpty: false } profile &&
            WithRegisteredKind(profile.PaymentMethodOwner) is var owner &&
            !owners.Contains(owner))
        {
            owners.Add(owner);
        }

        return owners;
    }

    private PartyRef WithRegisteredKind(PartyRef party)
        => _directory?.GetSource(party.Kind)?.Kind is { Length: > 0 } kind ? new PartyRef(kind, party.Id) : party;
}
