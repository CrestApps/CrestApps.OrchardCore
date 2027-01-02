using System.Data.Common;
using System.Diagnostics;
using System.Text.Json.Nodes;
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

        await EndTenantWorkAsync(tenantName);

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
    /// still running in the tenant ends first, so none of it runs afterwards.
    /// </summary>
    /// <param name="snapshot">The snapshot.</param>
    /// <returns>A task.</returns>
    /// <exception cref="TimeoutException">Something in the tenant did not end. Start a new host with the snapshot instead.</exception>
    public async Task RestoreTenantAsync(TenantSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ThrowIfSqlServer();

        await EndTenantWorkAsync(snapshot.TenantName);

        var folder = GetSiteFolder(snapshot.TenantName);
        await DeleteFolderAsync(folder);

        if (Directory.Exists(folder))
        {
            throw new InvalidOperationException($"The files of the tenant '{snapshot.TenantName}' could not be deleted.");
        }

        CopySite(snapshot.SitePath, folder);
        ResetSimulation(snapshot);

        await ShellHost.ReloadShellContextAsync(GetSettings(snapshot.TenantName));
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
    /// Releases a tenant and waits until nothing uses it. A job that was queued may start the tenant again to do its work, so
    /// this goes on until there is no running tenant left.
    /// </summary>
    private async Task EndTenantWorkAsync(string tenantName)
    {
        var started = Stopwatch.GetTimestamp();

        while (ShellHost.TryGetShellContext(tenantName, out var context) && context is not ShellContext.PlaceHolder)
        {
            await ShellHost.ReleaseShellContextAsync(context.Settings);

            // A context loses its services when the last scope that uses it has ended.
            while (context.ServiceProvider is not null)
            {
                if (Stopwatch.GetElapsedTime(started) > _releaseTimeout)
                {
                    throw new TimeoutException($"Something in the tenant '{tenantName}' is still running after {_releaseTimeout.TotalSeconds:0} seconds.");
                }

                await Task.Delay(20);
            }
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

            if (copyDatabase is not null && file.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
            {
                copyDatabase(file, target);
            }
            else if (copyDatabase is null || !IsDatabaseJournal(file))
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
