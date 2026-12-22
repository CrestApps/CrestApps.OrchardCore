using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Workflows;

/// <summary>
/// Starts when a payer signs a payment authorization.
/// </summary>
public sealed class PaymentAuthorizationGrantedEvent : PaymentAuthorizationEventBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationGrantedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer.</param>
    public PaymentAuthorizationGrantedEvent(IStringLocalizer<PaymentAuthorizationGrantedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(PaymentAuthorizationGrantedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Payment Authorization Granted"];
}
