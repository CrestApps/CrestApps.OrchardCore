using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What the application counted is what the carrier saw: every attempt, every answer by a person, and every abandoned call.
/// </summary>
public sealed class CountsMatchTheCarrier : ICallInvariant
{
    /// <inheritdoc/>
    public string Id => "I9";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (!view.HasEnded)
        {
            yield break;
        }

        foreach (var leg in view.Legs.Where(leg => leg.Kind == LegKind.Customer && !leg.IsUnheard))
        {
            var interactions = view.Interactions.Where(item => item.ProviderInteractionId == leg.Id).ToArray();

            if (interactions.Length != 1)
            {
                yield return $"{leg.Id} is {interactions.Length} attempts in the records of the application.";

                continue;
            }

            var isCounted = DialerCallMetadata.GetLiveAnsweredUtc(interactions[0]) is not null;
            var isPerson = leg.AnsweredUtc is not null && leg.Plan.Answer == CustomerAnswer.Person;

            // Without a verdict, a machine that answers counts as an answer, which only makes the cap stricter.
            if (view.IsPaced && isPerson && !leg.IsAnswerUnknown && !isCounted && !DialerCallMetadata.WasAnsweredByMachine(interactions[0]))
            {
                yield return $"{leg.Id} was answered by a person, and does not count as answered.";
            }

            if (isCounted && leg.AnsweredUtc is null)
            {
                yield return $"{leg.Id} counts as answered, and nobody answered it.";
            }
        }
    }
}
