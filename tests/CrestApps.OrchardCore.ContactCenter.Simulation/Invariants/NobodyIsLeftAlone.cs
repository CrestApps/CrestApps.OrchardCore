using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Somebody who was answered hears a person, music, a message or a machine within two seconds, or the call counts as abandoned.
/// </summary>
public sealed class NobodyIsLeftAlone : ICallInvariant
{
    private static readonly TimeSpan _bound = TimeSpan.FromSeconds(2);

    // The carrier needs a moment to say who answered, and the application one to act on it.
    private static readonly TimeSpan _detection = TimeSpan.FromSeconds(4);

    /// <inheritdoc/>
    public string Id => "I6";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        // Whether a call counts as abandoned is known when the application has taken stock.
        if (!view.HasEnded || !view.IsPaced)
        {
            yield break;
        }

        foreach (var leg in view.Legs.Where(leg => leg is { Kind: LegKind.Customer, AnsweredUtc: not null, IsUnheard: false, IsAnswerUnknown: false } && leg.Plan.Answer == CustomerAnswer.Person))
        {
            if (!IsLeftAlone(leg, view.NowUtc) || leg.Heard.Any(item => item.StartsWith("last:", StringComparison.Ordinal)))
            {
                continue;
            }

            var interaction = view.Interactions.FirstOrDefault(item => item.ProviderInteractionId == leg.Id);

            if (interaction is null || (!DialerCallMetadata.IsAbandoned(interaction) && !DialerCallMetadata.WasAnsweredByMachine(interaction)))
            {
                yield return $"{leg.Id} was answered and heard nobody in time, and the call does not count as abandoned.";
            }
        }
    }

    /// <summary>
    /// Whether nobody was there in time for somebody who answered.
    /// </summary>
    /// <param name="leg">The leg of the person, who has answered.</param>
    /// <param name="utcNow">The moment it is.</param>
    /// <returns><see langword="true"/> when they heard nobody in time.</returns>
    internal static bool IsLeftAlone(SimulatedLeg leg, DateTime utcNow)
        => (leg.FirstJoinedUtc ?? leg.EndedUtc ?? utcNow) - leg.AnsweredUtc.Value > (leg.DetectsMachines ? _bound + _detection : _bound);
}
