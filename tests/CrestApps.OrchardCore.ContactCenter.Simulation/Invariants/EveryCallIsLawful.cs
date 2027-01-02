using CrestApps.OrchardCore.OutboundRules.Reference;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// I2: the second reading of the laws agrees that every call to a customer was lawful, there and then.
/// </summary>
public sealed class EveryCallIsLawful : ICallInvariant
{
    /// <inheritdoc/>
    public string Id => "I2";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        foreach (var leg in view.NewLegs.Where(leg => leg.Kind == LegKind.Customer))
        {
            var contact = Describe(view, leg);
            var answer = LawReader.Read(contact);

            if (!answer.IsLawful)
            {
                yield return $"{leg.Id} calls {leg.Party} at {leg.CreatedUtc:u}, which isn't lawful in {contact.Places[0].Code}: {string.Join(", ", answer.Problems)}.";
            }
        }
    }

    private static PlannedContact Describe(WorldView view, SimulatedLeg leg)
        => new()
        {
            AtUtc = leg.CreatedUtc,
            Reason = view.Sells ? ContactReason.Selling : ContactReason.Telling,

            // An agent chooses each call of a preview campaign. A dialer chooses the others.
            Way = view.IsPaced ? ContactWay.FromAList : ContactWay.ByHand,
            Places = [People.GetPlace(leg.Party)],
            Agreements = view.Agreements.TryGetValue(leg.Party, out var agreement) ? [agreement] : [],
            Earlier = view.Sells
                ? [.. view.Legs
                    .Where(earlier => earlier.Kind == LegKind.Customer && earlier.Party == leg.Party && earlier.CreatedUtc < leg.CreatedUtc)
                    .Select(earlier => new EarlierContact(earlier.CreatedUtc, null, IsText: false))]
                : [],
            SaidStopToCalls = view.Stops.TryGetValue(leg.Party, out var stoppedUtc) && stoppedUtc < leg.CreatedUtc,

            // The site subscribes to no registry.
            Registry = RegistryKnowledge.NeverAsked,
        };
}
