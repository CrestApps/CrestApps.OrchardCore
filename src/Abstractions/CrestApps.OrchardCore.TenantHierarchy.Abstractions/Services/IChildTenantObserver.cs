using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

/// <summary>
/// Hears what happens to the child tenants of the current parent tenant, whoever caused it: a person, a workflow or another
/// module. Register it with <c>AddScoped&lt;IChildTenantObserver, T&gt;()</c>.
/// </summary>
/// <remarks>
/// An observer runs while the child tenant is locked, in the unit of work that records the change, so its own changes are
/// saved with it. It must not change the child tenant; work that does, or that takes long, belongs in deferred work. An
/// exception is logged and does not undo what happened to the child tenant.
/// </remarks>
public interface IChildTenantObserver
{
    /// <summary>
    /// Called when the setup of a child tenant finished, so the site exists.
    /// </summary>
    /// <param name="entry">The registry entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task CreatedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when the setup of a child tenant failed. <see cref="ChildTenantEntry.Error"/> has the reason.
    /// </summary>
    /// <param name="entry">The registry entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task FailedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when a child tenant was suspended. <see cref="ChildTenantEntry.Suspension"/> says by whom and why.
    /// </summary>
    /// <param name="entry">The registry entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task SuspendedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when a suspended child tenant runs again.
    /// </summary>
    /// <param name="entry">The registry entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task ResumedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called when a child tenant and its data were removed, after the grace period when the policy has one.
    /// </summary>
    /// <param name="entry">The registry entry, which is deleted.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task RemovedAsync(ChildTenantEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
