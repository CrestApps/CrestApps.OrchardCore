using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// An observer with a mistake in it, which must not stop a site from being created or suspended.
/// </summary>
internal sealed class ThrowingChildTenantObserver : IChildTenantObserver
{
    public Task CreatedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException("The observer failed.");

    public Task SuspendedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => throw new InvalidOperationException("The observer failed.");
}
