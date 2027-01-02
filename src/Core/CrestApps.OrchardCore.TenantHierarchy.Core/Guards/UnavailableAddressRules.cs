using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Guards;

/// <summary>
/// Decides what an address of a hierarchy answers while its tenant doesn't run. A suspended tenant serves no pages, and
/// when the Default tenant has no host name it serves every request no running tenant claims, so without this rule the
/// address of a suspended or removed child tenant would show the platform site and its sign-in page.
/// </summary>
public static class UnavailableAddressRules
{
    /// <summary>
    /// Finds what the host says about an address: the host of a parent or child tenant that doesn't run, or any address
    /// under the host of a parent tenant, where its child tenants live.
    /// </summary>
    /// <param name="requestHost">The host of the request, with its port when it has one.</param>
    /// <param name="tenants">The settings of every tenant.</param>
    /// <param name="scheme">The scheme the addresses of the hierarchy use.</param>
    /// <returns>What to say, or <see langword="null"/> when the address belongs to no hierarchy or its tenant runs.</returns>
    public static UnavailableSite Find(string requestHost, IEnumerable<ShellSettings> tenants, string scheme)
    {
        ArgumentNullException.ThrowIfNull(tenants);

        if (string.IsNullOrWhiteSpace(requestHost))
        {
            return null;
        }

        var (requestName, requestPort) = Split(requestHost);
        var isUnderAParent = false;
        var hierarchy = tenants.Where(tenant => !tenant.IsDefaultShell() && tenant.IsInTenantHierarchy()).ToList();

        foreach (var tenant in hierarchy)
        {
            foreach (var host in tenant.RequestUrlHosts)
            {
                if (string.IsNullOrWhiteSpace(host))
                {
                    continue;
                }

                var (name, port) = Split(host);

                if (port is not null && !string.Equals(port, requestPort, StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.Equals(name, requestName, StringComparison.OrdinalIgnoreCase))
                {
                    return Describe(tenant, hierarchy, scheme);
                }

                isUnderAParent |= tenant.IsParentTenant() && requestName.EndsWith($".{name}", StringComparison.OrdinalIgnoreCase);
            }
        }

        return isUnderAParent ? new UnavailableSite(UnavailableSiteState.NotFound) : null;
    }

    private static UnavailableSite Describe(ShellSettings tenant, IEnumerable<ShellSettings> hierarchy, string scheme)
    {
        if (tenant.IsRunning())
        {
            return null;
        }

        if (tenant.IsUninitialized() || tenant.IsInitializing())
        {
            return new UnavailableSite(UnavailableSiteState.BeingCreated);
        }

        if (!tenant.IsDisabled())
        {
            return new UnavailableSite(UnavailableSiteState.NotFound);
        }

        return tenant.IsInMaintenance()
            ? new UnavailableSite(UnavailableSiteState.Maintenance)
            : new UnavailableSite(UnavailableSiteState.Suspended, GetOwnerUrl(tenant, hierarchy, scheme));
    }

    // The page is in the parent tenant, so there is none while the parent doesn't run either.
    private static string GetOwnerUrl(ShellSettings child, IEnumerable<ShellSettings> hierarchy, string scheme)
    {
        var entryId = child.GetHierarchyEntryId();
        var parent = string.IsNullOrEmpty(entryId) ? null : hierarchy.FirstOrDefault(child.IsChildOf);

        return parent?.IsRunning() == true && TenantHierarchyUrls.GetBaseAddress(parent, scheme) is { } address
            ? $"{address}/{TenantHierarchyConstants.Routes.SiteOwner.Replace("{entryId}", Uri.EscapeDataString(entryId), StringComparison.Ordinal)}"
            : null;
    }

    private static (string Name, string Port) Split(string host)
    {
        var value = host.Trim();
        var colon = value.LastIndexOf(':');

        // A bracketed IPv6 address carries colons of its own; only a colon after the closing bracket starts a port.
        if (colon > 0 && colon > value.LastIndexOf(']'))
        {
            return (value[..colon], value[(colon + 1)..]);
        }

        return (value, null);
    }
}
