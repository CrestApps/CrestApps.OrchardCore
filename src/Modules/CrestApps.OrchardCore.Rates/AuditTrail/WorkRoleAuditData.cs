namespace CrestApps.OrchardCore.Rates.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of a work role.
/// </summary>
public sealed class WorkRoleAuditData
{
    /// <summary>Gets or sets the code.</summary>
    public string Code { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets whether the role can be chosen.</summary>
    public bool Active { get; set; }
}
