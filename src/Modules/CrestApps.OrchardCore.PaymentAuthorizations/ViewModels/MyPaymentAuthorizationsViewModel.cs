namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The payer's authorizations.
/// </summary>
public class MyPaymentAuthorizationsViewModel
{
    /// <summary>
    /// Gets or sets the authorizations that wait for a signature.
    /// </summary>
    public IReadOnlyList<PaymentAuthorizationRow> Waiting { get; set; } = [];

    /// <summary>
    /// Gets or sets the authorizations in force.
    /// </summary>
    public IReadOnlyList<PaymentAuthorizationRow> Active { get; set; } = [];

    /// <summary>
    /// Gets or sets the authorizations that ended.
    /// </summary>
    public IReadOnlyList<PaymentAuthorizationRow> Ended { get; set; } = [];
}
