using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Gives an implied consent for calls or texts the end the rules of the number's country and places give it. Several
/// rules can count it for different times: the consent ends with the longest, and each rule still counts its own.
/// </summary>
public sealed class OutboundConsentTermSource : IConsentTermSource
{
    private readonly IOutboundRuleSetProvider _ruleSets;
    private readonly IPhoneNumberPlaceService _places;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundConsentTermSource"/> class.
    /// </summary>
    /// <param name="ruleSets">The rules.</param>
    /// <param name="places">The places of phone numbers.</param>
    public OutboundConsentTermSource(
        IOutboundRuleSetProvider ruleSets,
        IPhoneNumberPlaceService places)
    {
        _ruleSets = ruleSets;
        _places = places;
    }

    /// <inheritdoc/>
    public Task<DateTime?> GetEndAsync(ConsentGrantRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.GivenUtc is not { } givenUtc || !PhoneNumber.TryFromE164(request.Address, out var number) || !number.HasValue)
        {
            return Task.FromResult<DateTime?>(null);
        }

        var ruleSet = _ruleSets.GetRuleSet();
        var places = _places.GetPlaces(number);
        var day = DateOnly.FromDateTime(givenUtc);
        int? months = null;

        foreach (var definition in places.Subdivisions.Append(places.CountryCode).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(ruleSet.GetDefinitions))
        {
            if (definition.AppliesTo.Channels.Length > 0 && !definition.AppliesTo.Channels.Contains(request.Channel, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            if (definition.GetVersion(day) is { } version && GetMonths(definition, version, request.Basis) is { } found)
            {
                months = Math.Max(months ?? 0, found);
            }
        }

        return Task.FromResult(months is null ? null : (DateTime?)givenUtc.AddMonths(months.Value));
    }

    private static int? GetMonths(OutboundRuleDefinition definition, OutboundRuleVersion version, string basis)
        => definition.Family switch
        {
            OutboundRuleFamilies.Consent => version.GetParameters<ConsentParameters>().ImpliedMonths
                .Where(pair => string.Equals(pair.Key, basis, StringComparison.OrdinalIgnoreCase))
                .Select(pair => (int?)pair.Value)
                .FirstOrDefault(),
            OutboundRuleFamilies.Registry => version.GetParameters<RegistryParameters>().WaivedBy
                .Where(waiver => waiver.Kind == ConsentGrantKind.Implied && string.Equals(waiver.Basis, basis, StringComparison.OrdinalIgnoreCase))
                .Select(waiver => waiver.WithinMonths)
                .FirstOrDefault(),
            _ => null,
        };
}
