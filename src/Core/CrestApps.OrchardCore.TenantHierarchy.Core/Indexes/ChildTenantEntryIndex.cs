using CrestApps.OrchardCore.TenantHierarchy.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Indexes;

/// <summary>
/// Indexes the <see cref="ChildTenantEntry"/> documents of a parent tenant.
/// </summary>
public sealed class ChildTenantEntryIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the registry entry identifier.
    /// </summary>
    public string EntryId { get; set; }

    /// <summary>
    /// Gets or sets the tenant identifier of the child tenant.
    /// </summary>
    public string TenantId { get; set; }

    /// <summary>
    /// Gets or sets the tenant name of the child tenant.
    /// </summary>
    public string TenantName { get; set; }

    /// <summary>
    /// Gets or sets the slug of the child tenant.
    /// </summary>
    public string Slug { get; set; }

    /// <summary>
    /// Gets or sets the display name of the child tenant.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record the child tenant belongs to in lowercase, or <see langword="null"/>.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the child tenant belongs to, or <see langword="null"/>.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the key of the automated request that created the child tenant, or <see langword="null"/>.
    /// </summary>
    public string CreationKey { get; set; }

    /// <summary>
    /// Gets or sets the life cycle status of the child tenant.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the setup account of the child tenant may still be able to sign in.
    /// </summary>
    public bool IsSetupAccountOpen { get; set; }

    /// <summary>
    /// Gets or sets when the entry was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when a child tenant pending removal is removed.
    /// </summary>
    public DateTime? RetainUntilUtc { get; set; }
}
