using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PhoneNumbers;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;

/// <summary>
/// Adds the time zone somebody set on a CRM contact to where the contact can be, so a call keeps the lawful hours there
/// as well as where the number is from.
/// </summary>
public sealed class ContactTimeZoneEvidenceSource : ILocationEvidenceSource
{
    private readonly IContentManager _contentManager;
    private readonly IPhoneNumberService _phoneNumbers;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactTimeZoneEvidenceSource"/> class.
    /// </summary>
    /// <param name="contentManager">Reads the contact.</param>
    /// <param name="phoneNumbers">Knows the country of a number.</param>
    public ContactTimeZoneEvidenceSource(
        IContentManager contentManager,
        IPhoneNumberService phoneNumbers)
    {
        _contentManager = contentManager;
        _phoneNumbers = phoneNumbers;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<PlaceEvidence>> GetPlacesAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;

        if (request.Party is not { Kind: PartyKinds.Contact, IsEmpty: false } party || !request.Destination.HasValue)
        {
            return [];
        }

        var contact = await _contentManager.GetAsync(party.Id, VersionOptions.Published);

        if (contact is null ||
            !contact.TryGet<OmnichannelContactPart>(out var part) ||
            string.IsNullOrWhiteSpace(part.TimeZoneId) ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(part.TimeZoneId, out _))
        {
            return [];
        }

        return
        [
            new PlaceEvidence
            {
                Jurisdiction = _phoneNumbers.GetRegionCode(request.Destination.Value),
                TimeZoneIds = [part.TimeZoneId],
                Evidence = PlaceEvidenceKinds.ContactTimeZone,
                Strength = PlaceEvidenceStrength.Strong,
            },
        ];
    }
}
