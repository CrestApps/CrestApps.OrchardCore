using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.Consent.Core.Models;

/// <summary>
/// One observer that still has to be told of one change. It is saved with the change, so that neither is lost alone.
/// </summary>
public sealed class ConsentChangeWork : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// The collection the work is kept in.
    /// </summary>
    public const string CollectionName = "ConsentChangeWork";

    /// <summary>
    /// How often an observer that fails is told.
    /// </summary>
    public const int MaxAttempts = 20;

    /// <summary>
    /// Gets or sets the change.
    /// </summary>
    public ConsentChangeNotice Notice { get; set; }

    /// <summary>
    /// Gets or sets the full name of the observer's type.
    /// </summary>
    public string Observer { get; set; }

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
