using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Starts when a debit of a bank account is asked for, before it goes to the bank.
/// </summary>
public sealed class BankDebitCreatedEvent : BankDebitEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitCreatedEvent(IStringLocalizer<BankDebitCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(BankDebitCreatedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Bank Debit Created"];
}
