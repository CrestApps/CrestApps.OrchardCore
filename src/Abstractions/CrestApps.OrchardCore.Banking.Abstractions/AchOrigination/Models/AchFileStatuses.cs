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
    /// How long a sender that took a file has it to itself. Until then nobody can say that the file did not reach the bank:
    /// it may be on its way.
    /// </summary>
    public static readonly TimeSpan SendingTime = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Returns until when the sender that took a file has it to itself.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The time, or <see langword="null"/> when nothing is sending the file.</returns>
    public static DateTime? SendingUntilUtc(AchOriginatedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);

        return file.Status == AchFileStatus.Transmitting && !string.IsNullOrEmpty(file.ClaimToken) ? file.TransmissionStartedUtc?.Add(SendingTime) : null;
    }

    /// <summary>
    /// Gets the allowed moves. Rejected is final.
    /// </summary>
    public static TransitionTable<AchFileStatus> Transitions
        => _transitions;
}
