using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// The step a kind's handler is asked to send.
/// </summary>
public sealed class FollowUpStepContext
{
    /// <summary>
    /// Gets or sets the follow-up.
    /// </summary>
    public FollowUp FollowUp { get; set; }

    /// <summary>
    /// Gets or sets the step that is due.
    /// </summary>
    public FollowUpStep Step { get; set; }

    /// <summary>
    /// Gets or sets the kind.
    /// </summary>
    public FollowUpKind Kind { get; set; }

    /// <summary>
    /// Gets whether the step is the follow-up's last one.
    /// </summary>
    public bool IsLastStep
        => FollowUp?.Steps is { } steps && Step is not null && steps.All(step => step.Number <= Step.Number);
}
