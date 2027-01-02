using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Consent.Grants;

/// <summary>
/// A consent a person gave for an address: for a channel, for purposes, to one seller. It is a record of what
/// happened, so it is never edited; it only ends or is withdrawn.
/// </summary>
public sealed class ConsentGrant : CatalogItem
{
    /// <summary>
    /// Gets or sets the key that makes the same consent recorded twice one record.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the channel, one of <see cref="ConsentChannels"/>.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the address: a phone number in E.164 form, or an e-mail address.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record <see cref="ContactId"/> names, one of <see cref="ConsentContactKinds"/>.
    /// </summary>
    public string ContactKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the person is, when there is one.
    /// </summary>
    public string ContactId { get; set; }

    /// <summary>
    /// Gets or sets how the person agreed.
    /// </summary>
    public ConsentGrantKind Kind { get; set; }

    /// <summary>
    /// Gets or sets why an implied consent is implied, one of <see cref="ConsentBases"/>.
    /// </summary>
    public string Basis { get; set; }

    /// <summary>
    /// Gets or sets the purposes, of <see cref="ConsentPurposes"/>.
    /// </summary>
    public string[] Purposes { get; set; } = [];

    /// <summary>
    /// Gets or sets the technologies the wording names, of <see cref="ConsentTechnologies"/>.
    /// </summary>
    public string[] Technologies { get; set; } = [];

    /// <summary>
    /// Gets or sets the seller the consent was given to; empty for the site itself.
    /// </summary>
    public string Seller { get; set; }

    /// <summary>
    /// Gets or sets how it was given, one of <see cref="ConsentGrantMethods"/>.
    /// </summary>
    public string Method { get; set; }

    /// <summary>
    /// Gets or sets the wording and how it was recorded.
    /// </summary>
    public ConsentEvidence Evidence { get; set; } = new();

    /// <summary>
    /// Gets or sets the SHA-256 of the wording when it was recorded.
    /// </summary>
    public string WordingSha256 { get; set; }

    /// <summary>
    /// Gets or sets where the proof is kept when it isn't here, such as a file, a folder or a recording.
    /// </summary>
    public string EvidenceLocation { get; set; }

    /// <summary>
    /// Gets or sets when the consent was given (UTC).
    /// </summary>
    public DateTime GivenUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ends (UTC). An implied consent always has an end.
    /// </summary>
    public DateTime? EndsUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was withdrawn (UTC).
    /// </summary>
    public DateTime? RevokedUtc { get; set; }

    /// <summary>
    /// Gets or sets who withdrew it, when a user of the site did.
    /// </summary>
    public string RevokedByUserId { get; set; }

    /// <summary>
    /// Gets or sets why it was withdrawn.
    /// </summary>
    public string RevocationReason { get; set; }

    /// <summary>
    /// Gets or sets what recorded it, one of <see cref="ConsentGrantSources"/>.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets when it was recorded (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
