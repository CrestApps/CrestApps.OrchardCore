namespace CrestApps.OrchardCore.Approvals.Models;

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
