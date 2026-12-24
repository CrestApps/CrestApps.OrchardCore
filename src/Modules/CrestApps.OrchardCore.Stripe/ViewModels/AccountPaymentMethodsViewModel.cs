using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Stripe.Services;

namespace CrestApps.OrchardCore.Stripe.ViewModels;

/// <summary>
/// The signed-in buyer's saved cards.
/// </summary>
public class AccountPaymentMethodsViewModel
{
    /// <summary>
    /// Gets or sets the cards the buyer saved at checkout to pay with next time.
    /// </summary>
    public IReadOnlyList<StripeSavedCard> Cards { get; set; } = [];

    /// <summary>
    /// Gets or sets the cards the buyer kept for payments taken without them, such as installments and renewals, from
    /// any provider, the default first.
    /// </summary>
    public IReadOnlyList<CustomerPaymentMethod> KeptPaymentMethods { get; set; } = [];

    /// <summary>
    /// Gets or sets the identifiers of the kept cards of the provider's other mode, such as a test card on a live site,
    /// which can't be charged now.
    /// </summary>
    public IReadOnlySet<string> OtherModeIds { get; set; } = new HashSet<string>();

    /// <summary>
    /// Gets or sets the identifier of the kept card that is charged by default now, or <see langword="null"/> when there is
    /// none.
    /// </summary>
    public string DefaultId { get; set; }
}
