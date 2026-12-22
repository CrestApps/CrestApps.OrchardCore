using CrestApps.OrchardCore.StateMachines;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// The moves a bank file's status may make.
/// </summary>
public static class AchFileStatuses
{
    private static readonly TransitionTable<AchFileStatus> _transitions = new(new Dictionary<AchFileStatus, AchFileStatus[]>
    {
        [AchFileStatus.Created] = [AchFileStatus.Transmitting, AchFileStatus.Transmitted, AchFileStatus.Rejected],
        [AchFileStatus.Transmitting] = [AchFileStatus.Created, AchFileStatus.Transmitted, AchFileStatus.Rejected],
        [AchFileStatus.Transmitted] = [AchFileStatus.Acknowledged, AchFileStatus.Rejected],
        [AchFileStatus.Acknowledged] = [AchFileStatus.Rejected],
        [AchFileStatus.Rejected] = [],
    });

    /// <summary>
    /// Gets the allowed moves. Rejected is final.
    /// </summary>
    public static TransitionTable<AchFileStatus> Transitions
        => _transitions;
}
