namespace CrestApps.OrchardCore.Consent.StopRequests;

/// <summary>
/// Something a person wrote or said that may be a request to stop, kept for somebody to read.
/// </summary>
public sealed class StopRequest
{
    /// <summary>
    /// The most characters of the message that are kept.
    /// </summary>
    public const int MaximumTextLength = 1_000;

    /// <summary>
    /// Gets or sets the id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the channel the person said it on, one of <see cref="ConsentChannels"/>.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the person's address on the channel.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets what they wrote or said.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the person is, one of <see cref="ConsentContactKinds"/>.
    /// </summary>
    public string ContactKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the person is.
    /// </summary>
    public string ContactId { get; set; }

    /// <summary>
    /// Gets or sets when they said it.
    /// </summary>
    public DateTime ReceivedUtc { get; set; }

    /// <summary>
    /// Gets or sets what was decided.
    /// </summary>
    public StopRequestState State { get; set; }

    /// <summary>
    /// Gets or sets when it was decided.
    /// </summary>
    public DateTime? DecidedUtc { get; set; }

    /// <summary>
    /// Gets or sets who decided it.
    /// </summary>
    public string DecidedByUserId { get; set; }
}
