using System.Text.Json.Serialization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// A way to take a payment that a payer can authorize charges on, such as debits of a bank account.
/// </summary>
public sealed class PaymentAuthorizationRail
{
    /// <summary>
    /// Gets the key kept on every authorization.
    /// </summary>
    public string Key { get; init; }

    /// <summary>
    /// Gets the name shown to people.
    /// </summary>
    [JsonIgnore]
    public LocalizationSource DisplayName { get; init; }

    /// <summary>
    /// Gets the text payers sign until the site writes its own, in Liquid. It is a draft to review with an attorney.
    /// </summary>
    public string DefaultText { get; init; }

    /// <summary>
    /// Gets the version of the default text.
    /// </summary>
    public int DefaultTextVersion { get; init; } = 1;
}
