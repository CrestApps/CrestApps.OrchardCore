using CrestApps.Core.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// One observer left to tell of a change. It is saved together with the change and removed once the observer is done.
/// </summary>
public sealed class BankDebitWork : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// How often an observer that fails is told again: with the growing waits between attempts that is about a week.
    /// </summary>
    public const int MaxAttempts = 30;

    /// <summary>
    /// Gets or sets the debit.
    /// </summary>
    public string DebitId { get; set; }

    /// <summary>
    /// Gets or sets what happened to it.
    /// </summary>
    public BankDebitChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets who did it.
    /// </summary>
    public string Actor { get; set; }

    /// <summary>
    /// Gets or sets the full type name of the observer to tell.
    /// </summary>
    public string Observer { get; set; }

    /// <summary>
    /// Gets or sets when the work was added, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public LeasedWorkItemStatus Status { get; set; }

    /// <inheritdoc/>
    public string OwnerToken { get; set; }

    /// <inheritdoc/>
    public long FenceToken { get; set; }

    /// <inheritdoc/>
    public int AttemptCount { get; set; }

    /// <inheritdoc/>
    public DateTime NextAttemptUtc { get; set; }

    /// <inheritdoc/>
    public string LastError { get; set; }
}
