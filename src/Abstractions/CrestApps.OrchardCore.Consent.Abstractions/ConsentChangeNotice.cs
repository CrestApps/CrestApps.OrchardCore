namespace CrestApps.OrchardCore.Consent;

/// <summary>
/// A change of a person's wishes that was recorded, as an <see cref="IConsentChangeObserver"/> hears of it.
/// </summary>
public sealed class ConsentChangeNotice
{
    /// <summary>
    /// Gets or sets the channel it is about, one of <see cref="ConsentChannels"/>.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the address on the channel.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets whether the person opted out; otherwise they opted back in.
    /// </summary>
    public bool OptedOut { get; set; }

    /// <summary>
    /// Gets or sets the purpose it is for, one of <see cref="ConsentPurposes"/>; every purpose when empty.
    /// </summary>
    public string Purpose { get; set; }

    /// <summary>
    /// Gets or sets where it came from.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the kind of record the person is, one of <see cref="ConsentContactKinds"/>.
    /// </summary>
    public string ContactKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the person is.
    /// </summary>
    public string ContactId { get; set; }

    /// <summary>
    /// Gets or sets the channel the person said it on.
    /// </summary>
    public string ReceivedOn { get; set; }

    /// <summary>
    /// Gets or sets when the person said it.
    /// </summary>
    public DateTime ReceivedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the site recorded it, which is when it began to honor it.
    /// </summary>
    public DateTime HonoredUtc { get; set; }
}
