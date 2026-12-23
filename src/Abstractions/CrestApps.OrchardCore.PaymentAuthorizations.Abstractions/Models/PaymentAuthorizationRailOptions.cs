namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// The payment rails modules register.
/// </summary>
public sealed class PaymentAuthorizationRailOptions
{
    /// <summary>
    /// Gets the rails by key.
    /// </summary>
    public IDictionary<string, PaymentAuthorizationRail> Rails { get; } = new Dictionary<string, PaymentAuthorizationRail>(StringComparer.Ordinal);
}
