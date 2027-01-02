namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Joins a registry entry with the live shell settings of its child tenant.
/// </summary>
public sealed class ChildTenantInfo
{
    /// <summary>
    /// Gets or sets the registry entry.
    /// </summary>
    public ChildTenantEntry Entry { get; set; }

    /// <summary>
    /// Gets or sets the live state of the child tenant.
    /// </summary>
    public ChildTenantRuntimeState State { get; set; }

    /// <summary>
    /// Gets or sets the base address of the child tenant, for example <c>https://business1.firma.platform.com</c>.
    /// It is <see langword="null"/> when the state is <see cref="ChildTenantRuntimeState.ChangedByPlatform"/>.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets the version of the settings the tenant has now. It changes every time somebody changes, suspends or
    /// resumes the tenant.
    /// </summary>
    public string SettingsVersionId { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment the child tenant was restored to while it does nothing by itself, or
    /// <see langword="null"/>.
    /// </summary>
    public DateTime? RestorePointUtc { get; set; }

    /// <summary>
    /// Gets a value indicating whether the site of the child tenant exists: its setup created it, whatever the registry
    /// entry says, so it can hold content.
    /// </summary>
    public bool HasSite => State is ChildTenantRuntimeState.Running or ChildTenantRuntimeState.Suspended;

    /// <summary>
    /// Gets a value indicating whether the site exists and something of its setup is left to do: the setup did not end, or
    /// the site runs while its setup account may still be able to sign in.
    /// </summary>
    public bool IsSetupUnfinished => HasSite &&
        (Entry?.Status == ChildTenantStatus.Provisioning || (State == ChildTenantRuntimeState.Running && Entry?.IsSetupAccountOpen == true));

    /// <summary>
    /// Gets who suspended the child tenant and why, or <see langword="null"/> when it is not suspended, or when somebody
    /// changed the tenant since, such as a platform administrator who turned it on and off again.
    /// </summary>
    public ChildTenantSuspension Suspension
        => State == ChildTenantRuntimeState.Suspended &&
            Entry?.Suspension is { SettingsVersionId.Length: > 0 } suspension &&
            string.Equals(suspension.SettingsVersionId, SettingsVersionId, StringComparison.Ordinal)
                ? suspension
                : null;

    /// <summary>
    /// Gets a value indicating whether the child tenant can be entered.
    /// </summary>
    public bool CanEnter => State == ChildTenantRuntimeState.Running && Entry?.Status == ChildTenantStatus.Ready;
}
