namespace CrestApps.OrchardCore.Approvals.Workflows;

/// <summary>
/// The Liquid fields of <see cref="DelegateApprovalsTask"/>.
/// </summary>
public class DelegateApprovalsTaskViewModel
{
    /// <summary>
    /// Gets or sets whose approvals are handed over.
    /// </summary>
    public string Approver { get; set; }

    /// <summary>
    /// Gets or sets who decides in their place.
    /// </summary>
    public string Delegate { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public string StartsOn { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public string EndsOn { get; set; }

    /// <summary>
    /// Gets or sets the approval types.
    /// </summary>
    public string Types { get; set; }

    /// <summary>
    /// Gets or sets the note.
    /// </summary>
    public string Note { get; set; }
}
