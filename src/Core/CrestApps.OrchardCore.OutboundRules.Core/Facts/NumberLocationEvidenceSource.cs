using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Says where a person can be by the area of their number. It is weak evidence: a mobile number moves with its owner,
/// and a number doesn't say whether it is one.
/// </summary>
public sealed class NumberLocationEvidenceSource : ILocationEvidenceSource
{
    private readonly IPhoneNumberPlaceService _places;

    /// <summary>
    /// Initializes a new instance of the <see cref="NumberLocationEvidenceSource"/> class.
    /// </summary>
    /// <param name="places">Says which places a number belongs to.</param>
    public NumberLocationEvidenceSource(IPhoneNumberPlaceService places)
    {
        _places = places;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyCollection<PlaceEvidence>> GetPlacesAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var places = _places.GetPlaces(context.Request.Destination);

        if (!places.IsGeographic || string.IsNullOrEmpty(places.CountryCode))
        {
            return Task.FromResult<IReadOnlyCollection<PlaceEvidence>>([]);
        }

        var jurisdictions = places.Subdivisions.Count > 0 ? places.Subdivisions : [places.CountryCode];

        return Task.FromResult<IReadOnlyCollection<PlaceEvidence>>(jurisdictions
            .Select(jurisdiction => new PlaceEvidence
            {
                Jurisdiction = jurisdiction,
                TimeZoneIds = PlaceTimeZones.Narrow(context.RuleSet, jurisdiction, places.TimeZoneIds),
                Evidence = PlaceEvidenceKinds.Number,
                Strength = PlaceEvidenceStrength.Weak,
            })
            .ToArray());
    }
}
