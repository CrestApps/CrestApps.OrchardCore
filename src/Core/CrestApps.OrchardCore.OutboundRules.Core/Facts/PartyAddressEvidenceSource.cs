using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.Parties.Services;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Says where a person is from the address the site has of them, which is stronger than what their number tells.
/// </summary>
public sealed class PartyAddressEvidenceSource : ILocationEvidenceSource
{
    private readonly IPartyBillingProfileService _profiles;

    /// <summary>
    /// Initializes a new instance of the <see cref="PartyAddressEvidenceSource"/> class.
    /// </summary>
    /// <param name="profiles">Reads the address of any kind of party.</param>
    public PartyAddressEvidenceSource(IPartyBillingProfileService profiles)
    {
        _profiles = profiles;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<PlaceEvidence>> GetPlacesAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Request.Party is not { IsEmpty: false } party)
        {
            return [];
        }

        var address = (await _profiles.GetAsync(party, cancellationToken))?.Contact?.Address;
        var country = address?.Country?.Trim().ToUpperInvariant();

        if (string.IsNullOrEmpty(country))
        {
            return [];
        }

        var subdivision = string.IsNullOrWhiteSpace(address.Region) ? null : $"{country}-{address.Region.Trim().ToUpperInvariant()}";

        // A region somebody typed as they liked says nothing; its country still does.
        var jurisdiction = subdivision is not null && context.RuleSet.GetJurisdiction(subdivision) is not null ? subdivision : country;

        return
        [
            new PlaceEvidence
            {
                Jurisdiction = jurisdiction,
                TimeZoneIds = PlaceTimeZones.Narrow(context.RuleSet, jurisdiction, []),
                Evidence = PlaceEvidenceKinds.ContactAddress,
                Strength = PlaceEvidenceStrength.Strong,
            },
        ];
    }
}
