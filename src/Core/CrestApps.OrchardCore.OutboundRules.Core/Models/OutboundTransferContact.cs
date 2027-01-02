namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// Describes somebody a call in progress is about to be connected to.
/// </summary>
public sealed record OutboundTransferContact
{
    /// <summary>
    /// Gets the key of the registered source that makes the transfer.
    /// </summary>
    public string SourceKey { get; init; }

    /// <summary>
    /// Gets whom the call goes to: a telephone number in E.164 form, or an address of the site's own phone system.
    /// </summary>
    public string Target { get; init; }

    /// <summary>
    /// Gets the number the person who answers will see, or <see langword="null"/> when the carrier chooses it.
    /// </summary>
    public string CallerId { get; init; }

    /// <summary>
    /// Gets the number of the person on the line, when the call passes it on as its caller id.
    /// </summary>
    public string OriginalCallerId { get; init; }

    /// <summary>
    /// Gets the id of the call in progress.
    /// </summary>
    public string ConversationId { get; init; }

    /// <summary>
    /// Gets the kind of record the call belongs to.
    /// </summary>
    public string SubjectKind { get; init; }

    /// <summary>
    /// Gets the id of the record the call belongs to.
    /// </summary>
    public string SubjectId { get; init; }

    /// <summary>
    /// Gets the id of the user who transfers, or <see langword="null"/> when a menu or an AI does.
    /// </summary>
    public string ActorUserId { get; init; }
}
