using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// The default <see cref="IPaymentMethodOwnerResolver"/>: the payer, then the
/// <see cref="PartyBillingProfile.PaymentMethodOwner"/> its billing profile names, read through
/// <see cref="IPartyBillingProfileService"/> when a module keeps billing profiles.
/// </summary>
public sealed class DefaultPaymentMethodOwnerResolver : IPaymentMethodOwnerResolver
{
    private readonly IPartyBillingProfileService _billingProfiles;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultPaymentMethodOwnerResolver"/> class.
    /// </summary>
    /// <param name="billingProfiles">The billing profile service; <see langword="null"/> when no module keeps billing profiles.</param>
    public DefaultPaymentMethodOwnerResolver(IPartyBillingProfileService billingProfiles = null)
    {
        _billingProfiles = billingProfiles;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PartyRef>> GetOwnersAsync(PartyRef payer, CancellationToken cancellationToken = default)
    {
        if (payer.IsEmpty)
        {
            return [];
        }

        var owners = new List<PartyRef> { payer };

        if (_billingProfiles is not null &&
            await _billingProfiles.GetAsync(payer, cancellationToken) is { PaymentMethodOwner.IsEmpty: false } profile &&
            !owners.Contains(profile.PaymentMethodOwner))
        {
            owners.Add(profile.PaymentMethodOwner);
        }

        return owners;
    }
}
