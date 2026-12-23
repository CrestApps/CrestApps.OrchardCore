using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Starts when a debit ended without the money. One the bank returned for missing funds starts it only when it is not presented again.
/// </summary>
public sealed class BankDebitReturnedEvent : BankDebitEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitReturnedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitReturnedEvent(IStringLocalizer<BankDebitReturnedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(BankDebitReturnedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Bank Debit Returned"];
}
