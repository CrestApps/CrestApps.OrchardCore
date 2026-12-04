using YesSql.Indexes;

namespace CrestApps.OrchardCore.Omnichannel.Core.Indexes;

/// <summary>
/// Represents the omnichannel contact index.
/// </summary>
public sealed class OmnichannelContactIndex : MapIndex, IOmnichannelContactMatch
{
    /// <summary>
    /// Gets or sets the id of the content item version the row was written for.
    /// </summary>
    /// <remarks>
    /// The data layer fills it when the row is read and never writes it, so a query can page the contacts by
    /// document id from this index alone.
    /// </remarks>
    public long DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the content item id.
    /// </summary>
    public string ContentItemId { get; set; }

    /// <summary>
    /// Gets or sets the content type of the indexed item, so a lookup can tell a lead from a contact without
    /// loading the item.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets whether the indexed item is a lead that was converted. A converted lead stays indexed, so its
    /// history can still be found and its opt-outs still protect the number, but it is never matched as a caller.
    /// </summary>
    public bool IsConverted { get; set; }

    /// <summary>
    /// Gets or sets whether the indexed content item version is published.
    /// </summary>
    public bool Published { get; set; }

    /// <summary>
    /// Gets or sets whether the indexed content item version is the latest version.
    /// </summary>
    public bool Latest { get; set; }

    /// <summary>
    /// Gets or sets the contact time zone identifier.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the primary cell phone number as national digits.
    /// </summary>
    public string PrimaryCellPhoneNumber { get; set; }

    /// <summary>
    /// Gets or sets the normalized primary cell phone number in E.164 format.
    /// </summary>
    public string NormalizedPrimaryCellPhoneNumber { get; set; }

    /// <summary>
    /// Gets or sets the primary home phone number as national digits.
    /// </summary>
    public string PrimaryHomePhoneNumber { get; set; }

    /// <summary>
    /// Gets or sets the normalized primary home phone number in E.164 format.
    /// </summary>
    public string NormalizedPrimaryHomePhoneNumber { get; set; }

    /// <summary>
    /// Gets or sets the primary email address.
    /// </summary>
    public string PrimaryEmailAddress { get; set; }

    /// <summary>
    /// Gets or sets the primary email address in its canonical lower-case form (see <see cref="CrestApps.OrchardCore.Emails.EmailAddresses"/>),
    /// which is what an inbound email's sender is matched on.
    /// </summary>
    public string NormalizedPrimaryEmailAddress { get; set; }
}
