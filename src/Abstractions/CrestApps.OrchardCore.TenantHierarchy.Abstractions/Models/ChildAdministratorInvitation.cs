namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What the broker did when it invited the first administrator of a child tenant. It is a class and not a record, because the
/// text of a record would repeat the link.
/// </summary>
public sealed class ChildAdministratorInvitation
{
    /// <summary>
    /// Gets whether the invitation was made, with the reason when it was not.
    /// </summary>
    public TenantHierarchyResult Result { get; init; }

    /// <summary>
    /// Gets the identifier of the account in the child tenant.
    /// </summary>
    public string UserId { get; init; }

    /// <summary>
    /// Gets the link that sets the password. It is a secret: it goes into the e-mail and nowhere else, not into a log, an audit
    /// entry or the output of a workflow.
    /// </summary>
    public string Url { get; init; }

    /// <summary>
    /// Gets until when the link works.
    /// </summary>
    public DateTime ExpiresUtc { get; init; }

    /// <summary>
    /// Gets a value indicating whether the person has set a password already, so there is no new link.
    /// </summary>
    public bool IsAccepted { get; init; }
}
