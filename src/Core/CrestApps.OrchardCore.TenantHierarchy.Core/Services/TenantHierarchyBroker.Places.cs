using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Hosting;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

// A second database and folder of a child tenant: made, filled by the caller, switched to, kept and removed.
public sealed partial class TenantHierarchyBroker
{
    internal const string PlacesFolder = "SitePlaces";

    private const string PlaceIdAlphabet = "abcdefghijklmnopqrstuvwxyz0123456789";
    private const int PlaceIdLength = 10;
    private const string PlacePurpose = "CrestApps.TenantHierarchy.Place";
    private const string HostSettingsFile = "appsettings.json";

    // Requests that began before the switch end first.
    private static readonly TimeSpan _drainTime = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan _drainStep = TimeSpan.FromMilliseconds(100);

    // Asking a gateway for everything that happened in a month takes longer than another call.
    private static readonly TimeSpan _catchUpTime = TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    public async Task<ChildTenantPlaceResult> CreateChildPlaceAsync(string entryId, CancellationToken cancellationToken = default)
    {
        EnsureParent();

        var (entry, child) = await ResolveChildAsync(entryId);

        if (child is null || child.IsUninitialized() || child.IsInitializing())
        {
            return new ChildTenantPlaceResult(NotFound(), null);
        }

        var isSqlite = string.Equals(child["DatabaseProvider"], DatabaseProviderNames.Sqlite, StringComparison.OrdinalIgnoreCase);

        // Tables that share a database by their prefix can't be there twice, so the copy gets a database of its own. A schema
        // keeps its name in a database of its own.
        var strategy = isSqlite ? ChildDatabaseStrategy.SqlitePerChild : ChildDatabaseStrategy.DatabasePerChild;

        if (!isSqlite && !_databaseProvisioning.CanProvision(strategy, entry.DatabasePool))
        {
            return new ChildTenantPlaceResult(TenantHierarchyResult.Failure(S["No second database can be made for this {0}.", GetChildLabel()]), null);
        }

        var placeId = CreatePlaceId();
        var replacement = new ChildTenantReplacement
        {
            Id = placeId,
            State = ChildTenantReplacementState.Prepared,
            CreatedUtc = _clock.UtcNow,
            DatabaseStrategy = strategy,
            DatabasePool = isSqlite ? null : entry.DatabasePool,

            // Written before it is made, so what is left of a server that stops now is found.
            ProvisionedResource = isSqlite ? null : ProvisioningNames.ForTenant(GetPlaceTenantName(entry, placeId)),
        };

        var store = GetEntryStore();
        entry.Replacements.Add(replacement);
        await store.SaveAsync(entry);
        await store.SaveChangesAsync();

        var folder = GetPlaceFolder(entry, replacement.Id);
        CreatePrivateFolder(folder);

        string connectionString;

        if (isSqlite)
        {
            var builder = new SqliteConnectionStringBuilder(GetSqliteConnectionString(child));
            builder.DataSource = Path.Combine(folder, Path.GetFileName(builder.DataSource));
            connectionString = builder.ConnectionString;
        }
        else
        {
            var database = await _databaseProvisioning.ProvisionAsync(GetPlaceTenantName(entry, replacement.Id), strategy, entry.DatabasePool, cancellationToken);

            if (!database.Succeeded)
            {
                await RemoveChildPlaceAsync(entryId, replacement.Id, CancellationToken.None);

                return new ChildTenantPlaceResult(TenantHierarchyResult.Failure(S["No second database can be made for this {0}.", GetChildLabel()]), null);
            }

            connectionString = database.ConnectionString;
            entry = await ReloadEntryAsync(store, entryId);
            entry.Replacements.Find(candidate => candidate.Id == replacement.Id).ProtectedConnectionString = ProtectPlace(connectionString);
            await store.SaveAsync(entry);
            await store.SaveChangesAsync();
        }

        return new ChildTenantPlaceResult(TenantHierarchyResult.Success, new ChildTenantPlace
        {
            Id = replacement.Id,
            Folder = folder,
            DatabaseProvider = child["DatabaseProvider"],
            ConnectionString = connectionString,
            Schema = string.IsNullOrEmpty(child["Schema"]) ? null : child["Schema"],
        });
    }

    /// <inheritdoc/>
    public async Task<ChildTenantSwitchResult> SwitchChildAsync(string entryId, string placeId, DateTime? restorePointUtc, CancellationToken cancellationToken = default)
    {
        EnsureParent();

        var store = GetEntryStore();
        var (entry, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return new ChildTenantSwitchResult(NotFound(), null);
        }

        if (entry.Replacements.Find(candidate => candidate.Id == placeId) is not { } place)
        {
            // The application stopped right after the switch.
            return entry.Replacements.Find(candidate => candidate.ReplacedById == placeId) is { } replaced
                ? await EndSwitchAsync(entryId, child, replaced.Id, replaced.WasRunning == true)
                : new ChildTenantSwitchResult(NotFound(), null);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (place.State != ChildTenantReplacementState.Switching)
        {
            // What it has now is written down before anything changes, so the switch can be finished or undone.
            var previous = new ChildTenantReplacement
            {
                Id = CreatePlaceId(),
                State = ChildTenantReplacementState.Switching,
                CreatedUtc = _clock.UtcNow,
                DatabaseStrategy = entry.DatabaseStrategy,
                DatabasePool = entry.DatabasePool,
                ProvisionedResource = entry.ProvisionedResource,
                RestorePointUtc = child.GetRestorePointUtc(),
                ProtectedConnectionString = ProtectPlace(child["ConnectionString"]),
            };
            place.State = ChildTenantReplacementState.Switching;
            place.WasRunning = child.IsRunning();

            // What it had before shows the moment it stopped using it.
            place.RestorePointUtc = restorePointUtc ?? place.RestorePointUtc ?? place.CreatedUtc;
            place.PreviousId = previous.Id;
            entry.Replacements.Add(previous);
            await store.SaveAsync(entry);
            await store.SaveChangesAsync();
        }

        var wasRunning = place.WasRunning == true;
        var previousId = place.PreviousId;

        if (child.IsRunning() && !await StopAsync(entryId, child))
        {
            await UndoSwitchAsync(store, entryId, placeId, previousId, wasRunning);

            return new ChildTenantSwitchResult(TenantHierarchyResult.Busy(S["The {0} was still busy, so it goes on as before. Try again at a quieter time.", GetChildLabel()]), null);
        }

        try
        {
            MoveFolders(entry, child, placeId, previousId);
            await WritePlaceAsync(store, entryId, placeId, previousId);
        }
        catch (Exception exception) when (!exception.IsFatal())
        {
            _logger.LogError(
                "Child tenant '{ChildTenant}' could not be moved to its place '{Place}', so it goes on as before: {Error}",
                child.Name,
                placeId,
                SecretRedactor.Describe(exception, child["ConnectionString"]));
            await UndoSwitchAsync(store, entryId, placeId, previousId, wasRunning);

            return new ChildTenantSwitchResult(TenantHierarchyResult.Failure(S["The {0} could not be moved to the restored copy. It goes on as before.", GetChildLabel()]), null);
        }

        return await EndSwitchAsync(entryId, child, previousId, wasRunning);
    }

    /// <inheritdoc/>
    public async Task<TenantHierarchyResult> RemoveChildPlaceAsync(string entryId, string placeId, CancellationToken cancellationToken = default)
    {
        EnsureParent();

        var store = GetEntryStore();

        if (await store.FindByEntryIdAsync(entryId) is not { } entry || entry.Replacements.Find(candidate => candidate.Id == placeId) is not { } place)
        {
            return TenantHierarchyResult.Success;
        }

        if (place.State == ChildTenantReplacementState.Switching)
        {
            return TenantHierarchyResult.Busy(S["The {0} is being changed right now. Try again in a moment.", GetChildLabel()]);
        }

        await DeletePlaceAsync(entry, place, cancellationToken);
        entry.Replacements.Remove(place);
        await store.SaveAsync(entry);

        // It is gone, whatever becomes of the rest of the caller's work.
        await store.SaveChangesAsync();

        return TenantHierarchyResult.Success;
    }

    /// <inheritdoc/>
    public async Task<TenantHierarchyResult> ReleaseChildWorkAsync(string entryId, bool skipCatchUp = false, CancellationToken cancellationToken = default)
    {
        EnsureParent();

        var (entry, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return NotFound();
        }

        if (child.GetRestorePointUtc() is not { } restorePointUtc)
        {
            return TenantHierarchyResult.Success;
        }

        if (!child.IsRunning())
        {
            return TenantHierarchyResult.Failure(S["Resume the {0} first.", GetChildLabel()]);
        }

        var hasCaughtUp = skipCatchUp || await InScopeAsync(child, async services =>
        {
            foreach (var handler in services.GetServices<IRestoredSiteHandler>())
            {
                await handler.CatchUpAsync(restorePointUtc, cancellationToken);
            }

            return true;
        }, timeout: _catchUpTime);

        if (!hasCaughtUp)
        {
            return TenantHierarchyResult.Failure(S["The {0} could not find out what happened since the moment it was restored to, such as payments at a payment provider. Its automatic work stays on hold. Try again later.", GetChildLabel()]);
        }

        child[TenantHierarchyConstants.SettingsKeys.RestorePoint] = null;
        await UpdateSettingsAsync(GetEntryStore(), entry, child);

        return TenantHierarchyResult.Success;
    }

    private async Task<ChildTenantSwitchResult> EndSwitchAsync(string entryId, ShellSettings child, string keptId, bool wasRunning)
        => new(
            wasRunning && !(_shellHost.TryGetSettings(child.Name, out var current) && current.IsRunning())
                ? await ResumeChildAsync(entryId)
                : TenantHierarchyResult.Success,
            keptId);

    // Suspends it with the maintenance page and waits for the requests it is still answering.
    private async Task<bool> StopAsync(string entryId, ShellSettings child)
    {
        _shellHost.TryGetShellContext(child.Name, out var context);

        if (await SuspendChildAsync(entryId, isMaintenance: true) is { Succeeded: false })
        {
            return false;
        }

        for (var started = Stopwatch.GetTimestamp(); context?.ActiveScopes > 0; await Task.Delay(_drainStep))
        {
            if (Stopwatch.GetElapsedTime(started) > _drainTime)
            {
                return false;
            }
        }

        return true;
    }

    // Each step is left out when it was done before the application stopped.
    private void MoveFolders(ChildTenantEntry entry, ShellSettings child, string placeId, string previousId)
    {
        var live = GetTenantFolder(child.Name);
        var next = GetPlaceFolder(entry, placeId);
        var previous = GetPlaceFolder(entry, previousId);

        // Pooled connections would go on with the files that are moved away.
        SqliteConnection.ClearAllPools();

        if (Directory.Exists(next))
        {
            if (!Directory.Exists(live) && !Directory.Exists(previous))
            {
                // It has no files yet, and needs a folder to come back to.
                CreatePrivateFolder(previous);
            }

            var settings = Path.Combine(live, HostSettingsFile);

            if (File.Exists(settings))
            {
                File.Copy(settings, Path.Combine(next, HostSettingsFile), overwrite: true);
            }

            if (Directory.Exists(live) && !Directory.Exists(previous))
            {
                Directory.Move(live, previous);
            }

            Directory.Move(next, live);
        }
    }

    private async Task WritePlaceAsync(ChildTenantEntryStore store, string entryId, string placeId, string previousId)
    {
        var (entry, child) = await ResolveChildAsync(entryId);
        var place = entry.Replacements.Find(candidate => candidate.Id == placeId);

        ApplyPlace(child, place);
        await UpdateSettingsAsync(store, entry, child);

        entry.DatabaseStrategy = place.DatabaseStrategy;
        entry.ProvisionedResource = place.ProvisionedResource;
        entry.Replacements.Remove(place);
        var previous = entry.Replacements.Find(candidate => candidate.Id == previousId);
        previous.State = ChildTenantReplacementState.Kept;
        previous.CreatedUtc = _clock.UtcNow;
        previous.WasRunning = place.WasRunning;
        previous.ReplacedById = place.Id;
        await store.SaveAsync(entry);
        await store.SaveChangesAsync();
    }

    private async Task UndoSwitchAsync(ChildTenantEntryStore store, string entryId, string placeId, string previousId, bool wasRunning)
    {
        var (entry, child) = await ResolveChildAsync(entryId);
        var place = entry.Replacements.Find(candidate => candidate.Id == placeId);
        var previous = entry.Replacements.Find(candidate => candidate.Id == previousId);
        var live = GetTenantFolder(child.Name);

        if (Directory.Exists(GetPlaceFolder(entry, previousId)))
        {
            SqliteConnection.ClearAllPools();

            if (!Directory.Exists(GetPlaceFolder(entry, placeId)))
            {
                Directory.Move(live, GetPlaceFolder(entry, placeId));
            }

            Directory.Move(GetPlaceFolder(entry, previousId), live);
        }

        ApplyPlace(child, previous);
        await UpdateSettingsAsync(store, entry, child);

        place.State = place.ReplacedById is null ? ChildTenantReplacementState.Prepared : ChildTenantReplacementState.Kept;
        place.PreviousId = null;
        place.WasRunning = null;
        entry.Replacements.Remove(previous);
        await store.SaveAsync(entry);
        await store.SaveChangesAsync();

        if (wasRunning && child.IsDisabled())
        {
            await ResumeChildAsync(entryId);
        }
    }

    private void ApplyPlace(ShellSettings child, ChildTenantReplacement place)
    {
        // A SQLite file is in the folder, which the settings don't name.
        if (!string.IsNullOrEmpty(place.ProtectedConnectionString))
        {
            child["ConnectionString"] = _serviceProvider.GetRequiredService<IDataProtectionProvider>().UnprotectSetting(PlacePurpose, place.ProtectedConnectionString);
        }

        child[TenantHierarchyConstants.SettingsKeys.RestorePoint] = place.RestorePointUtc?.ToString("O", CultureInfo.InvariantCulture);
        child[TenantHierarchyConstants.SettingsKeys.DatabaseStrategy] = place.DatabaseStrategy.ToString();
        child[TenantHierarchyConstants.SettingsKeys.ProvisionedResource] = place.ProvisionedResource;
    }

    private async Task DeletePlacesAsync(ChildTenantEntry entry)
    {
        foreach (var place in entry.Replacements)
        {
            await DeletePlaceAsync(entry, place, CancellationToken.None);
        }
    }

    private async Task DeletePlaceAsync(ChildTenantEntry entry, ChildTenantReplacement place, CancellationToken cancellationToken)
    {
        // A person removes it for good, or nobody ever used it, so it isn't retained like the database of a removed site.
        await _databaseProvisioning.DeprovisionAsync(entry.TenantName, place.DatabaseStrategy, place.DatabasePool, place.ProvisionedResource, retain: false, cancellationToken);

        var folder = GetPlaceFolder(entry, place.Id);

        if (Directory.Exists(folder))
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(folder, recursive: true);
        }
    }

    private string GetPlaceFolder(ChildTenantEntry entry, string placeId)
        => Path.Combine(GetShellOptions().ShellsApplicationDataPath, PlacesFolder, entry.TenantName, placeId);

    private string GetTenantFolder(string tenantName)
    {
        var options = GetShellOptions();

        return Path.Combine(options.ShellsApplicationDataPath, options.ShellsContainerName, tenantName);
    }

    private ShellOptions GetShellOptions()
        => _serviceProvider.GetRequiredService<IOptions<ShellOptions>>().Value;

    private string ProtectPlace(string connectionString)
        => _serviceProvider.GetRequiredService<IDataProtectionProvider>().ProtectSetting(PlacePurpose, connectionString);

    private static string GetPlaceTenantName(ChildTenantEntry entry, string placeId)
        => $"{entry.TenantName}_{placeId}";

    private static string CreatePlaceId()
        => RandomNumberGenerator.GetString(PlaceIdAlphabet, PlaceIdLength);

    private static void CreatePrivateFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
