using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Starts when the bank file of a debit was sent to the bank.
/// </summary>
public sealed class BankDebitTransmittedEvent : BankDebitEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitTransmittedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitTransmittedEvent(IStringLocalizer<BankDebitTransmittedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(BankDebitTransmittedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Bank Debit Transmitted"];
}
