namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Which time approvals a person may see: everyone's, or those of some people.
/// </summary>
public sealed class TimeApprovalScope
{
    /// <summary>
    /// A scope that covers everyone.
    /// </summary>
    public static readonly TimeApprovalScope Everyone = new() { All = true };

    /// <summary>
    /// Gets or sets whether everyone is covered.
    /// </summary>
    public bool All { get; set; }

    /// <summary>
    /// Gets or sets the people covered, by user id.
    /// </summary>
    public IReadOnlyCollection<string> UserIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the people covered, by staff record.
    /// </summary>
    public IReadOnlyCollection<string> StaffMemberIds { get; set; } = [];
}
