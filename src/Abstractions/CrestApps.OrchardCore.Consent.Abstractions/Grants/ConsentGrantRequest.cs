namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// A consent to record.
/// </summary>
public sealed class ConsentGrantRequest
{
    /// <summary>
    /// Gets or sets the channel, one of <see cref="ConsentChannels"/>.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the address: a phone number in E.164 form, or an e-mail address.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record the person is.
    /// </summary>
    public string ContactKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the person is.
    /// </summary>
    public string ContactId { get; set; }

    /// <summary>
    /// Gets or sets how the person agreed.
    /// </summary>
    public ConsentGrantKind Kind { get; set; }

    /// <summary>
    /// Gets or sets why an implied consent is implied.
    /// </summary>
    public string Basis { get; set; }

    /// <summary>
    /// Gets or sets the purposes.
    /// </summary>
    public string[] Purposes { get; set; } = [];

    /// <summary>
    /// Gets or sets the technologies the wording names.
    /// </summary>
    public string[] Technologies { get; set; } = [];

    /// <summary>
    /// Gets or sets the seller; empty for the site itself.
    /// </summary>
    public string Seller { get; set; }

    /// <summary>
    /// Gets or sets how it was given.
    /// </summary>
    public string Method { get; set; }

    /// <summary>
    /// Gets or sets the exact wording.
    /// </summary>
    public string Wording { get; set; }

    /// <summary>
    /// Gets or sets where the person agreed, such as the page.
    /// </summary>
    public string Form { get; set; }

    /// <summary>
    /// Gets or sets where the proof is kept.
    /// </summary>
    public string EvidenceLocation { get; set; }

    /// <summary>
    /// Gets or sets when it was given (UTC).
    /// </summary>
    public DateTime? GivenUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ends (UTC). An implied consent without one takes the end the law gives it.
    /// </summary>
    public DateTime? EndsUtc { get; set; }

    /// <summary>
    /// Gets or sets the network address the consent came from, as the request gave it. It is kept encrypted.
    /// </summary>
    public string NetworkAddress { get; set; }

    /// <summary>
    /// Gets or sets the user agent of the request.
    /// </summary>
    public string UserAgent { get; set; }

    /// <summary>
    /// Gets or sets the user who recorded it for the person.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets what records it, one of <see cref="ConsentGrantSources"/>.
    /// </summary>
    public string Source { get; set; }
}
