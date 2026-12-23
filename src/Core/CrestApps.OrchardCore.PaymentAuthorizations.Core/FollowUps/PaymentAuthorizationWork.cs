using CrestApps.Core.Models;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.FollowUps;

/// <summary>
/// One observer left to tell of a change. It is saved together with the change and removed once the observer is done.
/// </summary>
public sealed class PaymentAuthorizationWork : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// The collection of the queue.
    /// </summary>
    public const string CollectionName = "PaymentAuthorizationWork";

    /// <summary>
    /// How often an observer that fails is told again, as often as Signatures tells its own: with the growing waits between
    /// attempts that is about a week.
    /// </summary>
    public const int MaxAttempts = SignatureFollowUps.MaxAttempts;

    /// <summary>
    /// Gets or sets the authorization.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets what happened to it.
    /// </summary>
    public PaymentAuthorizationEvent Event { get; set; }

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
