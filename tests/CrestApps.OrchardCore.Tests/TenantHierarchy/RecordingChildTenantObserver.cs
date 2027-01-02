using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// Writes down what it is told about child tenants.
/// </summary>
internal sealed class RecordingChildTenantObserver : IChildTenantObserver
{
    public List<string> Calls { get; } = [];

    public Task CreatedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Record("created", entry);

    public Task FailedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Record("failed", entry);

    public Task SuspendedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Record("suspended", entry);

    public Task ResumedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Record("resumed", entry);

    public Task RemovedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Record("removed", entry);

    private Task Record(string name, ChildTenantEntry entry)
    {
        Calls.Add($"{name}:{entry.Slug}");

        return Task.CompletedTask;
    }
}
