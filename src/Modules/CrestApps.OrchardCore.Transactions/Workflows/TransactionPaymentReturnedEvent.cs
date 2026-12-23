using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Transactions.Workflows;

/// <summary>
/// Starts when the payer's bank returns a payment after it had cleared, so what it paid is owed again.
/// </summary>
public sealed class TransactionPaymentReturnedEvent : TransactionEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TransactionPaymentReturnedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TransactionPaymentReturnedEvent(IStringLocalizer<TransactionPaymentReturnedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(TransactionPaymentReturnedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Transaction Payment Returned Event"];
}
