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

/// <summary>
/// One stage of a simulated request.
/// </summary>
public sealed class ApprovalSimulationStage
{
    /// <summary>
    /// Gets or sets what people see.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets how many approvals the stage needs.
    /// </summary>
    public int RequiredApprovals { get; set; }

    /// <summary>
    /// Gets or sets who would be asked.
    /// </summary>
    public List<ApprovalSimulationApprover> Approvers { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a rule names people only for a real request (the subject's manager), so the list may be
    /// short.
    /// </summary>
    public bool DependsOnRequest { get; set; }
}

/// <summary>
/// A person a simulated stage would ask.
/// </summary>
public sealed class ApprovalSimulationApprover
{
    /// <summary>
    /// Gets or sets their user id.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the user id of the approver they would decide for, through a delegation; <see langword="null"/>
    /// for an approver in their own right.
    /// </summary>
    public string OnBehalfOfUserId { get; set; }
}
