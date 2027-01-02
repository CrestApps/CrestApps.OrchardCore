namespace CrestApps.OrchardCore.Projects.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of a project event.
/// </summary>
public sealed class ProjectAuditData
{
    /// <summary>Gets or sets the project's number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the project's name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the account the project is for.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the status before the change, for a status change.</summary>
    public string From { get; set; }

    /// <summary>Gets or sets the status after the change.</summary>
    public string To { get; set; }

    /// <summary>Gets or sets the budget, in the project's currency: the sum of its budget lines.</summary>
    public decimal Budget { get; set; }

    /// <summary>Gets or sets what else the event names: the baseline or the change order.</summary>
    public string Detail { get; set; }
}
