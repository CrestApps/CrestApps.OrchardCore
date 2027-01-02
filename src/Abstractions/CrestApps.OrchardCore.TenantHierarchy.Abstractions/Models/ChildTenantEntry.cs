using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Represents a child tenant in the registry of its parent. The registry lives in the parent database and is the only
/// way a request names a child tenant: requests carry <see cref="EntryId"/>, never a tenant name.
/// </summary>
public sealed class ChildTenantEntry
{
    /// <summary>
    /// Gets or sets the document identifier.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Gets or sets the random identifier of the entry.
    /// </summary>
    public string EntryId { get; set; }

    /// <summary>
    /// Gets or sets the stable tenant identifier of the child tenant.
    /// </summary>
    public string TenantId { get; set; }

    /// <summary>
    /// Gets or sets the opaque tenant name of the child tenant.
    /// </summary>
    public string TenantName { get; set; }

    /// <summary>
    /// Gets or sets the slug of the child tenant. It is the first label of its host.
    /// </summary>
    public string Slug { get; set; }

    /// <summary>
    /// Gets or sets the display name of the child tenant.
    /// </summary>
    public string DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the description of the child tenant.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the record of the parent tenant the child tenant belongs to, such as a customer, a contract or a
    /// building. It is empty when the child tenant belongs to no record, as every entry saved before owners existed.
    /// </summary>
    public RecordRef Owner { get; set; }

    /// <summary>
    /// Gets or sets the key of the automated request that created the child tenant, so repeating the request finds this
    /// entry instead of creating a second child tenant. It is <see langword="null"/> when a person created it.
    /// </summary>
    public string CreationKey { get; set; }

    /// <summary>
    /// Gets or sets what the child tenant may use, or <see langword="null"/>. Change it through the broker, which also writes it
    /// to the settings of the child tenant.
    /// </summary>
    public ChildTenantPlan Plan { get; set; }

    /// <summary>
    /// Gets or sets the first local administrator, or <see langword="null"/> when nobody was invited.
    /// </summary>
    public ChildTenantAdministrator Administrator { get; set; }

    /// <summary>
    /// Gets or sets the host of the child tenant.
    /// </summary>
    public string Host { get; set; }

    /// <summary>
    /// Gets or sets the setup recipe the child tenant was created with.
    /// </summary>
    public string RecipeName { get; set; }

    /// <summary>
    /// Gets or sets the life cycle status of the child tenant.
    /// </summary>
    public ChildTenantStatus Status { get; set; }

    /// <summary>
    /// Gets or sets who suspended the child tenant and why. It is <see langword="null"/> while the child tenant runs, and
    /// for one the platform suspended or that was suspended before this was recorded.
    /// </summary>
    public ChildTenantSuspension Suspension { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the removal that is under way discards a child tenant whose setup failed.
    /// Such a removal never takes a site that exists.
    /// </summary>
    public bool IsDiscarded { get; set; }

    /// <summary>
    /// Gets or sets the last error, when <see cref="Status"/> is <see cref="ChildTenantStatus.Failed"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the database strategy the child tenant was created with.
    /// </summary>
    public ChildDatabaseStrategy DatabaseStrategy { get; set; }

    /// <summary>
    /// Gets or sets the name of the database pool the child tenant was created in.
    /// </summary>
    public string DatabasePool { get; set; }

    /// <summary>
    /// Gets or sets the name of the database, schema or table prefix the provisioner created for the child tenant.
    /// </summary>
    public string ProvisionedResource { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the bootstrap administrator created by setup. It is disabled after setup.
    /// </summary>
    public string BootstrapUserId { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the bootstrap administrator may still be able to sign in. It is saved
    /// before the site first runs and cleared once the account is disabled. Entries saved before this was recorded have
    /// <see langword="false"/>, which says nothing about their account: a failure to disable it was only logged.
    /// </summary>
    public bool IsSetupAccountOpen { get; set; }

    /// <summary>
    /// Gets or sets when the entry was created.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the parent user who created the entry.
    /// </summary>
    public string CreatedById { get; set; }

    /// <summary>
    /// Gets or sets the name of the parent user who created the entry.
    /// </summary>
    public string CreatedByName { get; set; }

    /// <summary>
    /// Gets or sets when a child tenant pending removal is removed.
    /// </summary>
    public DateTime? RetainUntilUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the audit trail records that a due removal was not carried out because
    /// the site was turned on again, so it is recorded once.
    /// </summary>
    public bool IsRemovalBlocked { get; set; }

    /// <summary>
    /// Gets or sets the other databases and folders of the tenant: one it is being restored to, and the ones it had before.
    /// They go with it when it is removed.
    /// </summary>
    public List<ChildTenantReplacement> Replacements { get; set; } = [];
}
