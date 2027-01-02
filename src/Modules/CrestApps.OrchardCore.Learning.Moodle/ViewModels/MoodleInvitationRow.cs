using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.ViewModels;

/// <summary>
/// One wave of invitations in the list of a move.
/// </summary>
public class MoodleInvitationRow
{
    /// <summary>
    /// Gets or sets the move.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets the wave.
    /// </summary>
    public OutreachRun Wave { get; set; }
}
