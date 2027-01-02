namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// A milestone of a project, as its customer sees it.
/// </summary>
public sealed class PortalMilestone
{
    /// <summary>Gets or sets its title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets when it is due, in UTC.</summary>
    public DateTime? DueUtc { get; set; }

    /// <summary>Gets or sets a value indicating whether it was reached.</summary>
    public bool Done { get; set; }
}
