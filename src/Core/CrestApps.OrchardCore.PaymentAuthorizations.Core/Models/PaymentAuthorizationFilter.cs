using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Models;

/// <summary>
/// Which authorizations a list shows.
/// </summary>
public sealed class PaymentAuthorizationFilter
{
    /// <summary>
    /// Gets or sets the text searched in the names of the payer and the signer, or the last four digits of the method.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the state, or <see langword="null"/> for every state.
    /// </summary>
    public PaymentAuthorizationStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the rail, or empty for every rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the payer, or empty for every payer.
    /// </summary>
    public PartyRef Payer { get; set; }
}
