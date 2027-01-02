namespace CrestApps.OrchardCore.Approvals.Models;

/// <summary>
/// What a request would get without making it: the policy that would be chosen and who would be asked at each stage.
/// </summary>
public sealed class ApprovalSimulation
{
    /// <summary>
    /// Gets or sets the policy that would be used, or <see langword="null"/> when none would.
    /// </summary>
    public ApprovalPolicy Policy { get; set; }

    /// <summary>
    /// Gets or sets the stages, in order.
    /// </summary>
    public List<ApprovalSimulationStage> Stages { get; set; } = [];

    /// <summary>
    /// Gets or sets why no request could be made.
    /// </summary>
    public List<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets a value indicating whether a request could be made.
    /// </summary>
    public bool Succeeded
        => Policy is not null && Errors.Count == 0;
}
