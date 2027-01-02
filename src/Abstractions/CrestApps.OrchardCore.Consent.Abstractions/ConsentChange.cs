namespace CrestApps.OrchardCore.Consent;

/// <summary>
/// A person opting out of, or back into, a channel at an address.
/// </summary>
public sealed class ConsentChange
{
    /// <summary>
    /// Gets a value indicating whether the person opted out; <see langword="false"/> when they opted back in.
    /// </summary>
    public bool OptedOut { get; init; }

    /// <summary>
    /// Gets where the change came from, such as <c>SmsKeyword</c> or <c>MarketingUnsubscribe</c>, kept with it.
    /// </summary>
    public string Source { get; init; }

    /// <summary>
    /// Gets the kind of the record <see cref="ContactId"/> names, one of <see cref="ConsentContactKinds"/>; a CRM
    /// contact when it's empty.
    /// </summary>
    public string ContactKind { get; init; }

    /// <summary>
    /// Gets the id of the record the person is, or <see langword="null"/> when no record holds the address.
    /// </summary>
    public string ContactId { get; init; }

    /// <summary>
    /// Gets the purpose the change is for (see <see cref="ConsentPurposes"/>). Empty means every purpose, which is what
    /// callers that predate purposes record.
    /// </summary>
    public string Purpose { get; init; }

    /// <summary>
    /// Gets when the person said it; the time it is recorded when empty. The law counts the days a stop may take from
    /// this time.
    /// </summary>
    public DateTime? ReceivedUtc { get; init; }

    /// <summary>
    /// Gets the channel the person said it on, one of <see cref="ConsentChannels"/>, which isn't always the channel it
    /// is about: a person may ask in a call to get no more texts. The channel it is about when empty.
    /// </summary>
    public string ReceivedOn { get; init; }
}
