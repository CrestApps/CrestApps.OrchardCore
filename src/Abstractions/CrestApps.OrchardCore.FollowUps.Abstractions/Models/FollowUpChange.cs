namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// A change to a follow-up, given to the <c>IFollowUpObserver</c>s.
/// </summary>
public sealed class FollowUpChange
{
    /// <summary>
    /// Gets or sets what happened.
    /// </summary>
    public FollowUpChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the follow-up, as it is after the change.
    /// </summary>
    public FollowUp FollowUp { get; set; }

    /// <summary>
    /// Gets or sets the step the change is about, for <see cref="FollowUpChangeKind.StepDue"/>,
    /// <see cref="FollowUpChangeKind.StepSkipped"/> and <see cref="FollowUpChangeKind.StepFailed"/>.
    /// </summary>
    public FollowUpStep Step { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who made the change, or <see langword="null"/> when code did.
    /// </summary>
    public string Actor { get; set; }
}
