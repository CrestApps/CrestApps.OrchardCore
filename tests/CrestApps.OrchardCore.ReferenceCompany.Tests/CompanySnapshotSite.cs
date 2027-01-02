using System.Diagnostics;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// A site with the whole company, and a snapshot of it.
/// </summary>
public sealed class CompanySnapshotSite : IAsyncLifetime
{
    /// <summary>
    /// Gets the host.
    /// </summary>
    public OrchardTestHost Host { get; private set; }

    /// <summary>
    /// Gets the snapshot.
    /// </summary>
    public TenantSnapshot Snapshot { get; private set; }

    /// <summary>
    /// Gets how long it took to set the company up.
    /// </summary>
    public TimeSpan SetUpTime { get; private set; }

    /// <summary>
    /// Gets how long it took to take the snapshot.
    /// </summary>
    public TimeSpan SnapshotTime { get; private set; }

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        // The tests skip themselves there.
        if (TestDatabase.IsSqlServer)
        {
            return;
        }

        var started = Stopwatch.GetTimestamp();
        Host = await ReferenceCompanySite.StartAsync([]);
        SetUpTime = Stopwatch.GetElapsedTime(started);

        started = Stopwatch.GetTimestamp();
        Snapshot = await Host.SnapshotTenantAsync(ReferenceCompanySite.Tenant);
        SnapshotTime = Stopwatch.GetElapsedTime(started);
    }

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => Host?.DisposeAsync() ?? ValueTask.CompletedTask;
}
