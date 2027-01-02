using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Gives every place the person can be in, from every source of evidence. Places that contradict each other all stay:
/// the contact has to be lawful in each.
/// </summary>
public sealed class LocationFactSource : IOutboundFactSource
{
    private readonly IEnumerable<ILocationEvidenceSource> _sources;
    private readonly IPhoneNumberPlaceService _places;
    private readonly IPhoneNumberService _phoneNumbers;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocationFactSource"/> class.
    /// </summary>
    /// <param name="sources">The sources of evidence.</param>
    /// <param name="places">Says which places a number belongs to.</param>
    /// <param name="phoneNumbers">The phone number service.</param>
    public LocationFactSource(
        IEnumerable<ILocationEvidenceSource> sources,
        IPhoneNumberPlaceService places,
        IPhoneNumberService phoneNumbers)
    {
        _sources = sources;
        _places = places;
        _phoneNumbers = phoneNumbers;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.Location,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var evidence = new List<PlaceEvidence>();

        foreach (var source in _sources)
        {
            evidence.AddRange(await source.GetPlacesAsync(context, cancellationToken));
        }

        var number = context.Request.Destination;

        return
        [
            OutboundFact.Known(OutboundFactKeys.Location, new LocationFact
            {
                NumberCountry = _places.GetPlaces(number).CountryCode ?? (number.HasValue ? _phoneNumbers.GetRegionCode(number.Value) : null),
                Places = evidence.Where(place => !string.IsNullOrEmpty(place.Jurisdiction)).ToArray(),
            }),
        ];
    }
}
