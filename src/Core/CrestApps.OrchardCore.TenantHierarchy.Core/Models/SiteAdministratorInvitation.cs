namespace CrestApps.OrchardCore.TenantHierarchy.Core.Models;

/// <summary>
/// The invitation of the first local administrator, kept on their user account in the child tenant. Only the hash of the link's
/// secret is stored.
/// </summary>
public sealed class SiteAdministratorInvitation
{
    /// <summary>
    /// Gets or sets the hash of the secret of the last link, or <see langword="null"/> once it was used.
    /// </summary>
    public string SecretHash { get; set; }

    /// <summary>
    /// Gets or sets until when the link works.
    /// </summary>
    public DateTime ExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets when the link was used.
    /// </summary>
    public DateTime? AcceptedUtc { get; set; }
}
