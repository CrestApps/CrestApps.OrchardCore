using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.Signatures.Core.FollowUps;

/// <summary>
/// One thing left to do after a signature request changed: make the certificate of a signed document, or tell one
/// observer. It is saved together with the change and removed once it is done, so what is left of a request is what did
/// not happen yet. It holds no personal data and no signing link.
/// </summary>
public sealed class SignatureWork : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// The collection of the queue.
    /// </summary>
    public const string CollectionName = "SignatureWork";

    /// <summary>
    /// Gets or sets the id of the signature request.
    /// </summary>
    public string RequestId { get; set; }

    /// <summary>
    /// Gets or sets what happened to the request.
    /// </summary>
    public SignatureRequestEvent Event { get; set; }

    /// <summary>
    /// Gets or sets the full type name of the observer to tell, or <see langword="null"/> when the certificate is to be
    /// made.
    /// </summary>
    public string Observer { get; set; }

    /// <summary>
    /// Gets or sets the value the request's signing link held then, so an observer told late never gets a newer link.
    /// </summary>
    public string LinkNonce { get; set; }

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

    /// <summary>
    /// Gets whether the work is to make the certificate.
    /// </summary>
    public bool IsCertificate => string.IsNullOrEmpty(Observer);
}

/// <summary>
/// What happened to a signature request.
/// </summary>
public enum SignatureRequestEvent
{
    /// <summary>
    /// It was made, or its link was made again.
    /// </summary>
    Requested = 0,

    /// <summary>
    /// The person signed.
    /// </summary>
    Signed = 1,

    /// <summary>
    /// The person declined.
    /// </summary>
    Declined = 2,

    /// <summary>
    /// It was revoked.
    /// </summary>
    Revoked = 3,
}

/// <summary>
/// What a signature request keeps of the work that follows its changes: who has to be told, and the ids of the work added,
/// so its page finds what is left of it.
/// </summary>
internal sealed class SignatureWorkMetadata
{
    /// <summary>
    /// Gets or sets the ids, oldest first.
    /// </summary>
    public IList<string> Ids { get; set; } = [];

    /// <summary>
    /// Gets or sets the full type names of the observers this request needs, noted when it is made. Each is told of every
    /// later change, even one made while its feature is off.
    /// </summary>
    public IList<string> Observers { get; set; } = [];
}
