using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Banking.BankDebits.Workflows;

/// <summary>
/// Starts when the clearing time of a debit ended without a return, so it counts as paid.
/// </summary>
public sealed class BankDebitClearedEvent : BankDebitEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitClearedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitClearedEvent(IStringLocalizer<BankDebitClearedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(BankDebitClearedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Bank Debit Cleared"];
}
