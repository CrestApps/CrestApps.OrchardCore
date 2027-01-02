using System.Data.Common;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;

namespace CrestApps.OrchardCore.Testing;

/// <content>
/// Takes a snapshot of a tenant and puts the tenant back to it.
/// </content>
public sealed partial class OrchardTestHost
{
    private const string SqliteConnectionTypeName = "Microsoft.Data.Sqlite.SqliteConnection, Microsoft.Data.Sqlite";

    // A job that waits for its request to end gives up after a minute, and holds the tenant until then.
    private static readonly TimeSpan _releaseTimeout = TimeSpan.FromSeconds(90);

    /// <summary>
    /// Takes a snapshot of a tenant on SQLite. The tenant's running work ends first, and it starts again with its next request.
    /// </summary>
    /// <param name="tenantName">The tenant.</param>
    /// <param name="folderPath">The new folder to write it to, which the caller deletes, or <see langword="null"/> for one that is deleted with the host.</param>
    /// <returns>The snapshot.</returns>
    public async Task<TenantSnapshot> SnapshotTenantAsync(string tenantName, string folderPath = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(tenantName);
        ThrowIfSqlServer();

        folderPath ??= Path.Combine(ContentRootPath, "Snapshots", Guid.NewGuid().ToString("N"));

        if (Directory.Exists(folderPath) && Directory.EnumerateFileSystemEntries(folderPath).Any())
        {
            throw new ArgumentException($"The folder '{folderPath}' is not empty.", nameof(folderPath));
        }

        using var hold = await EndTenantWorkAsync(tenantName);

        Directory.CreateDirectory(folderPath);
        CopySite(GetSiteFolder(tenantName), TenantSnapshot.GetSitePath(folderPath), BackUpDatabase);

        var tenants = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(ContentRootPath, TenantSnapshot.TenantsFileName))).AsObject();
        var tenant = new JsonObject { [tenantName] = tenants[tenantName].DeepClone() };
        await File.WriteAllTextAsync(Path.Combine(folderPath, TenantSnapshot.TenantsFileName), tenant.ToJsonString());

        await ShellHost.ReloadShellContextAsync(GetSettings(tenantName));

        return await TenantSnapshot.WriteDescriptionAsync(folderPath, tenantName, Clock?.UtcNow, Clock?.Stands ?? false);
    }

    /// <summary>
    /// Puts a tenant back to a snapshot of it: its database, its files, its clock, and nothing recorded as sent. Work that is
    /// still running in the tenant ends first, so none of it runs afterwards, and a request that comes meanwhile waits.
    /// </summary>
    /// <remarks>
    /// The clock and the recorder belong to the host, so the other tenants of the host get the time of the snapshot as well,
    /// and what they sent is no longer recorded. Give a tenant a host of its own where that matters.
    /// </remarks>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">Something in the tenant did not end. Start a new host with the snapshot instead.</exception>
    public async Task RestoreTenantAsync(TenantSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ThrowIfSqlServer();

        using var hold = await EndTenantWorkAsync(snapshot.TenantName);

        var folder = GetSiteFolder(snapshot.TenantName);
        await DeleteFolderAsync(folder);

        if (Directory.Exists(folder))
        {
            throw new InvalidOperationException($"The files of the tenant '{snapshot.TenantName}' could not be deleted.");
        }

        CopySite(snapshot.SitePath, folder);
        await RestoreSettingsAsync(snapshot);
        ResetSimulation(snapshot);

        await ShellHost.ReloadShellContextAsync(GetSettings(snapshot.TenantName));
    }

    /// <summary>
    /// Waits until nothing runs in a tenant any more, such as the jobs that a request left behind.
    /// </summary>
    /// <param name="tenantName">The tenant.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">Something in the tenant did not end.</exception>
    public Task WaitForTenantWorkAsync(string tenantName)
    {
        ArgumentException.ThrowIfNullOrEmpty(tenantName);

        return WaitAsync(tenantName, Stopwatch.GetTimestamp(), () => !ShellHost.TryGetShellContext(tenantName, out var context) || context.ActiveScopes <= 0);
    }

    /// <summary>
    /// Writes a snapshot into the content root of a host that has not started yet.
    /// </summary>
    private static void WriteSnapshot(TenantSnapshot snapshot, string contentRootPath)
    {
        ThrowIfSqlServer();

        CopySite(snapshot.SitePath, Path.Combine(contentRootPath, "Sites", snapshot.TenantName));
        File.Copy(snapshot.TenantsFilePath, Path.Combine(contentRootPath, TenantSnapshot.TenantsFileName));
    }

    private async Task RestoreSettingsAsync(TenantSnapshot snapshot)
    {
        var path = Path.Combine(ContentRootPath, TenantSnapshot.TenantsFileName);
        var tenants = JsonNode.Parse(await File.ReadAllTextAsync(path)).AsObject();
        var settings = JsonNode.Parse(await File.ReadAllTextAsync(snapshot.TenantsFilePath))[snapshot.TenantName];

        if (!JsonNode.DeepEquals(tenants[snapshot.TenantName], settings))
        {
            tenants[snapshot.TenantName] = settings.DeepClone();
            await File.WriteAllTextAsync(path, tenants.ToJsonString());
        }
    }

    private void ResetSimulation(TenantSnapshot snapshot)
    {
        if (Clock is not null && snapshot.UtcNow is { } utcNow)
        {
            Clock.MoveTo(utcNow);

            if (snapshot.ClockStands)
            {
                Clock.Stop();
            }
            else
            {
                Clock.Run();
            }
        }

        Outbound?.Clear();
    }

    private static void ThrowIfSqlServer()
    {
        if (TestDatabase.IsSqlServer)
        {
            throw new NotSupportedException("A snapshot of a tenant needs SQLite.");
        }
    }

    private string GetSiteFolder(string tenantName)
        => Path.Combine(ContentRootPath, "Sites", tenantName);

    /// <summary>
    /// Waits until nothing uses a tenant and releases it. A job that was queued may start the tenant again to do its work, so
    /// this goes on until there is no running tenant left.
    /// </summary>
    /// <returns>What keeps the tenant from starting again until it is disposed.</returns>
    private async Task<IDisposable> EndTenantWorkAsync(string tenantName)
    {
        var started = Stopwatch.GetTimestamp();
        var starts = (TenantStarts)_application.Services.GetRequiredService<IShellContextFactory>();

        while (true)
        {
            if (!ShellHost.TryGetShellContext(tenantName, out var context) || context is ShellContext.PlaceHolder)
            {
                IDisposable hold = null;
                await WaitAsync(tenantName, started, () => (hold = starts.TryHold(tenantName)) is not null || IsRunning());

                if (hold is not null)
                {
                    return hold;
                }

                continue;
            }

            // A job that features queue as the tenant starts runs in the tenant's current context. Released under it, the
            // tenant would start again for the job, which queues the next one, and so on.
            await WaitAsync(tenantName, started, () => context.ActiveScopes <= 0);
            await ShellHost.ReleaseShellContextAsync(context.Settings);

            // A context loses its services when the last scope that uses it has ended.
            await WaitAsync(tenantName, started, () => context.ServiceProvider is null);
        }

        bool IsRunning()
            => ShellHost.TryGetShellContext(tenantName, out var context) && context is not ShellContext.PlaceHolder;
    }

    private static async Task WaitAsync(string tenantName, long started, Func<bool> isDone)
    {
        if (!await PollAsync(isDone, _releaseTimeout - Stopwatch.GetElapsedTime(started)))
        {
            throw new TimeoutException($"Something in the tenant '{tenantName}' is still running after {_releaseTimeout.TotalSeconds:0} seconds.");
        }
    }

    private static void CopySite(string from, string to, Action<string, string> copyDatabase = null)
    {
        foreach (var folder in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories).Prepend(from))
        {
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));
        }

        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));

            // A tenant's database is next to its settings. A file of that name further down is somebody's upload.
            var isInSiteFolder = Path.GetDirectoryName(file) == Path.TrimEndingDirectorySeparator(from);

            if (copyDatabase is not null && isInSiteFolder && file.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            {
                copyDatabase(file, target);
            }
            else if (copyDatabase is null || !isInSiteFolder || !IsDatabaseJournal(file))
            {
                File.Copy(file, target);
            }
        }
    }

    // What is in a journal is in the copy that SQLite makes of its database.
    private static bool IsDatabaseJournal(string file)
        => file.EndsWith(".db-wal", StringComparison.OrdinalIgnoreCase)
            || file.EndsWith(".db-shm", StringComparison.OrdinalIgnoreCase)
            || file.EndsWith(".db-journal", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Copies a database with SQLite itself, which reads a consistent state whoever has the file open. The package is only a
    /// dependency of the CMS targets, so it is reached by name.
    /// </summary>
    private static void BackUpDatabase(string from, string to)
    {
        var type = Type.GetType(SqliteConnectionTypeName, throwOnError: true);

        using var source = (DbConnection)Activator.CreateInstance(type, $"Data Source={from};Pooling=False;Mode=ReadOnly");
        using var target = (DbConnection)Activator.CreateInstance(type, $"Data Source={to};Pooling=False");

        source.Open();
        target.Open();
        type.GetMethod("BackupDatabase", [type]).Invoke(source, [target]);
    }
}
