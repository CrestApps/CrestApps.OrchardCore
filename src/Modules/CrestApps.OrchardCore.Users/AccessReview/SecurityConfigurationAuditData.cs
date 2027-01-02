namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// What the Audit Trail keeps of a security configuration change.
/// </summary>
public sealed class SecurityConfigurationAuditData
{
    /// <summary>Gets or sets the role, feature or settings group changed.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the permissions a changed role grants now.</summary>
    public IList<string> Permissions { get; set; }
}
