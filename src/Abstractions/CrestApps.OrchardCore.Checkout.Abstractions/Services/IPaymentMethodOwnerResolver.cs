using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Finds whose saved payment methods pay what a party owes, so a charge made without anyone present, such as an
/// invoice's automatic payment, charges the right party's payment method: the payer itself first, then the party its
/// billing profile names as the owner of its payment methods (such as the user a customer record belongs to).
/// </summary>
public interface IPaymentMethodOwnerResolver
{
    /// <summary>
    /// Gets the parties whose saved payment methods pay what the payer owes, in the order they are tried, each once.
    /// </summary>
    /// <param name="payer">The party that owes the money.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The parties, starting with the payer; none for an empty payer.</returns>
    Task<IReadOnlyList<PartyRef>> GetOwnersAsync(PartyRef payer, CancellationToken cancellationToken = default);
}
