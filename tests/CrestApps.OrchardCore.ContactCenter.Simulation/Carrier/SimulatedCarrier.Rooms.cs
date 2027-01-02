using System.Globalization;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What an adapter needs that talks to the carrier in the carrier's own words: rooms more than two can be in, and messages
/// about more than the state of a leg.
/// </summary>
public sealed partial class SimulatedCarrier
{
    private int _events;

    /// <summary>
    /// Brings a leg into a room, where it hears everybody else who is in it.
    /// </summary>
    /// <param name="legId">The leg.</param>
    /// <param name="others">Who is in the room.</param>
    public Task EnterAsync(string legId, IReadOnlyCollection<string> others)
        => CommandAsync("enter", () =>
        {
            ArgumentNullException.ThrowIfNull(others);

            var leg = GetLive(legId);

            if (leg.State != LegState.Answered)
            {
                throw new CarrierRefusedException("The call is not answered yet.", CarrierRefusal.NotAnswered);
            }

            Part(leg);

            foreach (var other in others.Select(Find).Where(other => other is { State: LegState.Answered } && other.Id != legId))
            {
                Join(leg, other);
            }
        });

    /// <summary>
    /// Sends the application a message about something other than the state of a leg, such as the end of an announcement.
    /// </summary>
    /// <param name="leg">The leg it is about.</param>
    /// <param name="name">What happened, in the words of the carrier.</param>
    /// <param name="details">What the message holds besides.</param>
    /// <param name="after">After how long it happens. The leg has to be live by then.</param>
    /// <param name="happens">What happens with it.</param>
    public void Tell(SimulatedLeg leg, string name, IReadOnlyDictionary<string, string> details = null, TimeSpan after = default, Action happens = null)
    {
        ArgumentNullException.ThrowIfNull(leg);

        if (after > TimeSpan.Zero)
        {
            Later(after, leg, name, () =>
            {
                happens?.Invoke();
                TellNow();

                return Task.CompletedTask;
            });

            return;
        }

        happens?.Invoke();
        TellNow();

        void TellNow()
            => Send(new CarrierNotice($"event-{(++_events).ToString(CultureInfo.InvariantCulture)}", leg, leg.State, UtcNow)
            {
                Event = name,
                Details = details,
            });
    }
}
