using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// An activity with the contact center work that places it in a queue. <see cref="ExplainActivityPolicy"/> reads it to
/// decide who may see the activity and hands it to the tool, which does not read it again.
/// </summary>
/// <param name="Activity">The activity.</param>
/// <param name="QueueItem">The activity's queue item, or <see langword="null"/> when it is in no queue.</param>
/// <param name="Reservations">The reservations that hold the activity now.</param>
/// <param name="Interaction">The activity's latest call, or <see langword="null"/> when it has none.</param>
internal sealed record ActivityWork(
    OmnichannelActivity Activity,
    QueueItem QueueItem,
    IReadOnlyList<ActivityReservation> Reservations,
    Interaction Interaction);
