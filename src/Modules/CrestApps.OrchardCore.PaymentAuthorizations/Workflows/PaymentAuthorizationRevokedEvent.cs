using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Workflows;

/// <summary>
/// Starts when a granted payment authorization is revoked.
/// </summary>
public sealed class PaymentAuthorizationRevokedEvent : PaymentAuthorizationEventBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationRevokedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public PaymentAuthorizationRevokedEvent(IStringLocalizer<PaymentAuthorizationRevokedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(PaymentAuthorizationRevokedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Payment Authorization Revoked"];
}
