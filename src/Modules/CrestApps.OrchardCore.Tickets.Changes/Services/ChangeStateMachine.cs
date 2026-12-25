using CrestApps.OrchardCore.StateMachines;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// The life of a change (plan M07 G): the moves between its states, and the ticket status category each state shows as,
/// so lists, service levels and reports keep reading tickets the way they always do.
/// </summary>
public static class ChangeStateMachine
{
    /// <summary>
    /// The moves a change may make.
    /// </summary>
    public static readonly TransitionTable<ChangeState> Transitions = new(new Dictionary<ChangeState, ChangeState[]>
    {
        [ChangeState.Draft] = [ChangeState.Assessment],
        [ChangeState.Assessment] = [ChangeState.AwaitingApproval, ChangeState.Scheduled, ChangeState.Implementing, ChangeState.Draft],
        [ChangeState.AwaitingApproval] = [ChangeState.Approved, ChangeState.Rejected],
        [ChangeState.Approved] = [ChangeState.Scheduled],
        [ChangeState.Scheduled] = [ChangeState.Implementing],
        [ChangeState.Implementing] = [ChangeState.Implemented, ChangeState.BackedOut],
        [ChangeState.Implemented] = [ChangeState.Review],
        [ChangeState.BackedOut] = [ChangeState.Review],
        [ChangeState.Review] = [ChangeState.Closed],
        [ChangeState.Rejected] = [ChangeState.Closed],
        [ChangeState.Closed] = [],
    });

    /// <summary>
    /// The states a person moves a change to by hand. The others follow from submitting it and from the approval.
    /// </summary>
    public static IReadOnlyList<ChangeState> ManualStates { get; } =
    [
        ChangeState.Draft, ChangeState.Assessment, ChangeState.Scheduled, ChangeState.Implementing, ChangeState.Implemented, ChangeState.BackedOut, ChangeState.Review, ChangeState.Closed,
    ];

    /// <summary>
    /// Returns whether a person (or a workflow) may move a change to a state. Only the manual states, along the
    /// transitions; and out of <see cref="ChangeState.Assessment"/> only where its type goes on its own: a standard change
    /// to scheduled, an emergency change whose approval was asked for to implementing. A normal change waits for its CAB.
    /// A change whose submission did not finish (no approval asked for) goes back to draft, to be submitted again.
    /// </summary>
    /// <param name="part">The change, as stored.</param>
    /// <param name="target">The state.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    public static bool CanMoveByHand(ChangePart part, ChangeState target)
    {
        ArgumentNullException.ThrowIfNull(part);

        if (!ManualStates.Contains(target) || !Transitions.CanMove(part.State, target))
        {
            return false;
        }

        if (part.State != ChangeState.Assessment)
        {
            return true;
        }

        return target switch
        {
            ChangeState.Draft => string.IsNullOrEmpty(part.ApprovalRequestId),
            ChangeState.Scheduled => part.Type == ChangeType.Standard,
            ChangeState.Implementing => part.Type == ChangeType.Emergency && !string.IsNullOrEmpty(part.ApprovalRequestId),
            _ => false,
        };
    }

    /// <summary>
    /// Gets the ticket status category a change in a state shows as.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns>The category.</returns>
    public static TicketStatusCategory CategoryOf(ChangeState state)
        => state switch
        {
            ChangeState.Draft => TicketStatusCategory.New,
            ChangeState.AwaitingApproval or ChangeState.Scheduled => TicketStatusCategory.OnHold,
            ChangeState.Rejected => TicketStatusCategory.Solved,
            ChangeState.Closed => TicketStatusCategory.Closed,
            _ => TicketStatusCategory.Open,
        };

    /// <summary>
    /// Gets where a submitted change goes after its assessment: a standard change is pre-approved and scheduled, an
    /// emergency change is implemented at once and approved after, and a normal change waits for its CAB.
    /// </summary>
    /// <param name="type">The change's type.</param>
    /// <returns>The state.</returns>
    public static ChangeState AfterAssessment(ChangeType type)
        => type switch
        {
            ChangeType.Standard => ChangeState.Scheduled,
            ChangeType.Emergency => ChangeState.Implementing,
            _ => ChangeState.AwaitingApproval,
        };

    /// <summary>
    /// Returns whether a change in a state is planned or under way, so it shows on the change calendar and counts for
    /// overlaps.
    /// </summary>
    /// <param name="state">The state.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public static bool IsActive(ChangeState state)
        => state is not (ChangeState.Draft or ChangeState.Rejected or ChangeState.Closed or ChangeState.BackedOut);
}
