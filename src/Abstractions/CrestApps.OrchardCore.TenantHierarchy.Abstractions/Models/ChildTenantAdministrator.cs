namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// The first local administrator of a child tenant, as its parent knows them: a person who was invited to set a password.
/// </summary>
public sealed class ChildTenantAdministrator
{
    /// <summary>
    /// Gets or sets the identifier of their user account in the child tenant.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets their name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address the invitation goes to.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// Gets or sets when the last invitation was made.
    /// </summary>
    public DateTime InvitedUtc { get; set; }

    /// <summary>
    /// Gets or sets until when its link works.
    /// </summary>
    public DateTime ExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether its e-mail was sent.
    /// </summary>
    public bool IsSent { get; set; }

    /// <summary>
    /// Gets or sets when they set a password, or <see langword="null"/> while they haven't.
    /// </summary>
    public DateTime? AcceptedUtc { get; set; }
}
