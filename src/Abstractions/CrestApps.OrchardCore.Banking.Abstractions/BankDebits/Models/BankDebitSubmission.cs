using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// The debits a provider collects together.
/// </summary>
public sealed class BankDebitSubmission
{
    /// <summary>
    /// Gets or sets the identifier of the submission, the same when it is repeated.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets who collects.
    /// </summary>
    public AchOriginatorProfile Originator { get; set; }

    /// <summary>
    /// Gets or sets the day the money moves.
    /// </summary>
    public DateOnly EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets the debits.
    /// </summary>
    public IReadOnlyList<BankDebit> Debits { get; set; } = [];
}
