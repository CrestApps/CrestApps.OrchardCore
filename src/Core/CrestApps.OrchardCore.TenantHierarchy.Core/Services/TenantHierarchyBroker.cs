using System.Security.Cryptography;
using CrestApps.OrchardCore.TenantHierarchy.Core.Guards;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Core.Telemetry;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Abstractions.Setup;
using OrchardCore.BackgroundTasks;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Environment.Shell.Removing;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Security.Services;
using OrchardCore.Settings;
using OrchardCore.Setup.Services;
using OrchardCore.Users;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TenantHierarchy.Core.Services;

/// <summary>
/// The default <see cref="ITenantHierarchyBroker"/>. It is the only type of the tenant hierarchy that opens another
/// tenant's scope or changes another tenant, and it marks each such call with <see cref="BrokerCallContext"/> so the
/// <see cref="GuardedShellHost"/> lets exactly that counterpart through.
/// </summary>
public sealed partial class TenantHierarchyBroker : ITenantHierarchyBroker
{
    private const int MaxRoleCatalogChildren = 10;

    // Setup needs an administrator. Its name tells it apart from the people of the child tenant.
    private const string BootstrapUserPrefix = "hierarchy-bootstrap-";

    private static readonly string[] _systemRoles =
    [
        "Anonymous",
        "Authenticated",
    ];

    private static readonly string[] _defaultRoles =
    [
        "Administrator",
        "Editor",
        "Moderator",
        "Author",
        "Contributor",
    ];

    private readonly ShellSettings _shellSettings;

    private readonly IShellHost _shellHost;

    private readonly IShellSettingsManager _shellSettingsManager;

    private readonly IShellRemovalManager _shellRemovalManager;

    private readonly IServiceProvider _serviceProvider;

    private readonly ChildDatabaseProvisioning _databaseProvisioning;

    private readonly TenantHierarchyOptions _options;

    private readonly IHttpContextAccessor _httpContextAccessor;

    private readonly IWebHostEnvironment _environment;

    private readonly IClock _clock;

    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    // How long a call waits for the other tenant.
    internal TimeSpan CallTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantHierarchyBroker"/> class.
    /// </summary>
    /// <param name="shellSettings">The settings of the tenant whose code is running.</param>
    /// <param name="shellHost">The shell host.</param>
    /// <param name="shellSettingsManager">The shell settings manager.</param>
    /// <param name="shellRemovalManager">The shell removal manager.</param>
    /// <param name="serviceProvider">The services of the current tenant scope.</param>
    /// <param name="databaseProvisioning">The database provisioning service.</param>
    /// <param name="options">The tenant hierarchy options.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="environment">The host environment.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TenantHierarchyBroker(
        ShellSettings shellSettings,
        IShellHost shellHost,
        IShellSettingsManager shellSettingsManager,
        IShellRemovalManager shellRemovalManager,
        IServiceProvider serviceProvider,
        ChildDatabaseProvisioning databaseProvisioning,
        IOptions<TenantHierarchyOptions> options,
        IHttpContextAccessor httpContextAccessor,
        IWebHostEnvironment environment,
        IClock clock,
        ILogger<TenantHierarchyBroker> logger,
        IStringLocalizer<TenantHierarchyBroker> stringLocalizer)
    {
        _shellSettings = shellSettings;
        _shellHost = shellHost;
        _shellSettingsManager = shellSettingsManager;
        _shellRemovalManager = shellRemovalManager;
        _serviceProvider = serviceProvider;
        _databaseProvisioning = databaseProvisioning;
        _options = options.Value;
        _httpContextAccessor = httpContextAccessor;
        _environment = environment;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ChildTenantInfo>> ListChildrenAsync()
    {
        EnsureParent();

        var entries = await GetEntryStore().ListAsync();

        return entries.Select(ToInfo).ToList();
    }

    /// <inheritdoc/>
    public async Task<ChildTenantInfo> GetChildAsync(string entryId)
    {
        EnsureParent();

        var entry = await GetEntryStore().FindByEntryIdAsync(entryId);

        return entry is null
            ? null
            : ToInfo(entry);
    }

    /// <inheritdoc/>
    public async Task<ChildTenantInfo> RefreshChildAsync(string entryId)
    {
        EnsureParent();

        var entry = await GetEntryStore().FindByEntryIdAsync(entryId);

        if (entry is null)
        {
            return null;
        }

        if (string.IsNullOrEmpty(entry.TenantName) || string.IsNullOrEmpty(entry.TenantId))
        {
            return CreateChangedInfo(entry);
        }

        using var stored = await LoadStoredSettingsAsync(entry.TenantName);

        if (stored is null || !stored.IsChildOf(_shellSettings) || !string.Equals(stored.TenantId, entry.TenantId, StringComparison.Ordinal))
        {
            return CreateChangedInfo(entry);
        }

        if (!await SynchronizeAsync(stored))
        {
            // The tenant changed on another server and is still answering requests here, so its state is not certain.
            return new ChildTenantInfo
            {
                Entry = entry,
                State = ChildTenantRuntimeState.Initializing,
                Address = GetChildAddress(stored),
            };
        }

        return ToInfo(entry);
    }

    /// <inheritdoc/>
    public async Task<ChildTenantLinkResult> LinkChildAsync(string entryId)
    {
        EnsureParent();

        var store = GetEntryStore();
        var entry = await store.FindByEntryIdAsync(entryId);

        if (string.IsNullOrEmpty(entry?.TenantName))
        {
            return ChildTenantLinkResult.Missing;
        }

        using var stored = await LoadStoredSettingsAsync(entry.TenantName);

        if (stored is null)
        {
            return ChildTenantLinkResult.Missing;
        }

        if (!IsTenantOf(stored, entry))
        {
            return ChildTenantLinkResult.Refused;
        }

        if (!string.IsNullOrEmpty(entry.TenantId))
        {
            return ChildTenantLinkResult.Linked;
        }

        await SynchronizeAsync(stored);
        entry.TenantId = stored.TenantId;
        await store.SaveAsync(entry);

        return ChildTenantLinkResult.Linked;
    }

    /// <inheritdoc/>
    public async Task RedactErrorsAsync()
    {
        // The tables of the registry can be updated in a tenant that is no parent any more.
        if (!_shellSettings.IsParentTenant())
        {
            return;
        }

        var store = GetEntryStore();

        foreach (var entry in await store.ListAsync())
        {
            var error = SecretRedactor.Redact(entry.Error, ResolveChildSettings(entry)?["ConnectionString"]);

            if (!string.Equals(error, entry.Error, StringComparison.Ordinal))
            {
                entry.Error = error;
                await store.SaveAsync(entry);
            }
        }
    }

    /// <inheritdoc/>
    public async Task<bool> IsHostInUseAsync(string host, string exceptEntryId = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);

        var except = string.IsNullOrEmpty(exceptEntryId) ? null : await GetEntryStore().FindByEntryIdAsync(exceptEntryId);

        if (_shellHost is GuardedShellHost guarded)
        {
            return guarded.Inner.GetAllSettings().Any(UsesHost);
        }

        foreach (var name in await _shellSettingsManager.LoadSettingsNamesAsync())
        {
            using var settings = (await _shellSettingsManager.LoadSettingsAsync(name)).AsDisposable();

            if (UsesHost(settings))
            {
                return true;
            }
        }

        return false;

        bool UsesHost(ShellSettings settings)
            => settings.RequestUrlHosts.Any(candidate => HostsMatch(candidate, host)) && (except is null || !IsTenantOf(settings, except));
    }

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> UpdateChildSettingsAsync(string entryId)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationUpdate, entryId, () => UpdateChildSettingsCoreAsync(entryId));

    private async Task<TenantHierarchyResult> UpdateChildSettingsCoreAsync(string entryId)
    {
        EnsureParent();

        var (entry, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return NotFound();
        }

        child.RequestUrlHost = entry.Host;
        child[TenantHierarchyConstants.SettingsKeys.Slug] = entry.Slug;
        child[TenantHierarchyConstants.SettingsKeys.Description] = entry.DisplayName;
        child[TenantHierarchyConstants.SettingsKeys.Category] = _shellSettings.GetHierarchyDisplayName();

        await UpdateSettingsAsync(GetEntryStore(), entry, child);

        return TenantHierarchyResult.Success;
    }

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> SuspendChildAsync(string entryId, bool isMaintenance = false)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationSuspend, entryId, () => SuspendChildCoreAsync(entryId, isMaintenance));

    private async Task<TenantHierarchyResult> SuspendChildCoreAsync(string entryId, bool isMaintenance)
    {
        EnsureParent();

        var (_, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return NotFound();
        }

        if (!child.IsRunning())
        {
            return TenantHierarchyResult.Failure(S["Only a running {0} can be suspended.", GetChildLabel()]);
        }

        child[TenantHierarchyConstants.SettingsKeys.Maintenance] = isMaintenance ? bool.TrueString : null;

        await RunForAsync(child.Name, () => _shellHost.UpdateShellSettingsAsync(child.AsDisabled()));

        return TenantHierarchyResult.Success;
    }

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> ResumeChildAsync(string entryId)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationResume, entryId, () => ResumeChildCoreAsync(entryId));

    private async Task<TenantHierarchyResult> ResumeChildCoreAsync(string entryId)
    {
        EnsureParent();

        var (entry, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return NotFound();
        }

        if (!child.IsDisabled())
        {
            return TenantHierarchyResult.Failure(S["Only a suspended {0} can be resumed.", GetChildLabel()]);
        }

        // One that was suspended before its setup was finished still has its setup account. The entry says so before the site
        // runs, so the maintenance finishes the setup when the application stops in between.
        var store = GetEntryStore();
        var tenantName = entry.TenantName;
        var isUnfinished = entry.Status != ChildTenantStatus.Ready || entry.IsSetupAccountOpen;
        var suspendedVersionId = child.VersionId;

        if (isUnfinished)
        {
            entry.IsSetupAccountOpen = true;
            await store.SaveAsync(entry);
            await store.SaveChangesAsync();
        }

        var maintenance = child[TenantHierarchyConstants.SettingsKeys.Maintenance];
        child[TenantHierarchyConstants.SettingsKeys.Maintenance] = null;

        await RunForAsync(child.Name, () => _shellHost.UpdateShellSettingsAsync(child.AsRunning()));

        if (!isUnfinished)
        {
            return TenantHierarchyResult.Success;
        }

        var finished = await FinishSetupAsync(store, entryId, tenantName);

        if (finished.Succeeded)
        {
            return finished;
        }

        // It does not run with a setup account that is on, so it is suspended again, for the same reason as before.
        (entry, child) = await ResolveChildAsync(entryId);

        if (child?.IsRunning() == true)
        {
            child[TenantHierarchyConstants.SettingsKeys.Maintenance] = maintenance;
            await RunForAsync(tenantName, () => _shellHost.UpdateShellSettingsAsync(child.AsDisabled()));

            if (entry.Suspension is { } suspension && string.Equals(suspension.SettingsVersionId, suspendedVersionId, StringComparison.Ordinal))
            {
                suspension.SettingsVersionId = child.VersionId;
                await store.SaveAsync(entry);
            }
        }

        string error = S["The {0} stays suspended, because its setup account could not be turned off. Try again later.", GetChildLabel()];

        return finished.IsBusy ? TenantHierarchyResult.Busy(error) : TenantHierarchyResult.Failure(error);
    }

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> ReloadChildAsync(string entryId)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationReload, entryId, () => ReloadChildCoreAsync(entryId));

    private async Task<TenantHierarchyResult> ReloadChildCoreAsync(string entryId)
    {
        EnsureParent();

        var (_, child) = await ResolveChildAsync(entryId);

        if (child is null)
        {
            return NotFound();
        }

        await RunForAsync(child.Name, () => _shellHost.ReloadShellContextAsync(child));

        return TenantHierarchyResult.Success;
    }

    /// <inheritdoc/>
    public Task<TenantHierarchyResult> RemoveChildAsync(string entryId)
        => TenantHierarchyTelemetry.MeasureChildOperationAsync(TenantHierarchyTelemetry.OperationRemove, entryId, () => RemoveChildCoreAsync(entryId));

    private async Task<TenantHierarchyResult> RemoveChildCoreAsync(string entryId)
    {
        EnsureParent();

        var entry = await GetEntryStore().FindByEntryIdAsync(entryId);

        if (string.IsNullOrEmpty(entry?.TenantName))
        {
            return NotFound();
        }

        // What is stored now decides, not the copy this server loaded earlier.
        using var stored = await LoadStoredSettingsAsync(entry.TenantName);

        if (stored is null || !IsTenantOf(stored, entry))
        {
            if (entry.Status != ChildTenantStatus.Removing)
            {
                return NotFound();
            }

            if (stored is null)
            {
                // The tenant is gone already, or was never written. Only what was made for it is left.
                await DeprovisionAsync(entry);
            }

            // A tenant the platform moved or made an ordinary one keeps its database: it is not this parent's any more.
            return TenantHierarchyResult.Success;
        }

        if (!await SynchronizeAsync(stored) || !_shellHost.TryGetSettings(entry.TenantName, out var child))
        {
            return TenantHierarchyResult.Busy(S["The {0} is being changed right now. Try again in a moment.", GetChildLabel()]);
        }

        if (!stored.IsDisabled() && !stored.IsUninitialized())
        {
            return TenantHierarchyResult.Failure(S["Suspend the {0} before you remove it.", GetChildLabel()]);
        }

        // Discarding a failed setup, or repeating it, never removes a site that exists.
        if (stored.IsDisabled() && (entry.IsDiscarded || entry.Status is ChildTenantStatus.Provisioning or ChildTenantStatus.Failed))
        {
            return TenantHierarchyResult.Failure(S["The site of the {0} exists, so it is not removed with its failed setup.", GetChildLabel()]);
        }

        var context = await RunForAsync(child.Name, () => _shellRemovalManager.RemoveAsync(child));

        if (!context.Success)
        {
            _logger.LogError(
                "Parent tenant '{ParentTenant}' could not remove child tenant '{ChildTenant}': {Error} {Exception}",
                _shellSettings.Name,
                child.Name,
                SecretRedactor.Redact(context.ErrorMessage, child["ConnectionString"]),
                SecretRedactor.Describe(context.Error, child["ConnectionString"]));

            return TenantHierarchyResult.Failure(S["The {0} could not be removed. Try again later.", GetChildLabel()]);
        }

        await DeprovisionAsync(entry);

        return TenantHierarchyResult.Success;
    }

    /// <summary>
    /// Returns the address of a child tenant of the current parent, from its shell settings.
    /// </summary>
    /// <param name="child">The shell settings of the child tenant.</param>
    internal string GetChildAddress(ShellSettings child)
        => TenantHierarchyUrls.GetBaseAddress(child, GetScheme());

    private ChildTenantInfo ToInfo(ChildTenantEntry entry)
    {
        var child = ResolveChildSettings(entry);

        if (child is null)
        {
            return CreateChangedInfo(entry);
        }

        return new ChildTenantInfo
        {
            Entry = entry,
            State = child.State switch
            {
                TenantState.Running => ChildTenantRuntimeState.Running,
                TenantState.Disabled => ChildTenantRuntimeState.Suspended,
                TenantState.Initializing => ChildTenantRuntimeState.Initializing,
                _ => ChildTenantRuntimeState.Uninitialized,
            },
            Address = GetChildAddress(child),
            SettingsVersionId = child.VersionId,
            RestorePointUtc = child.GetRestorePointUtc(),
        };
    }

    private static ChildTenantInfo CreateChangedInfo(ChildTenantEntry entry)
        => new()
        {
            Entry = entry,
            State = ChildTenantRuntimeState.ChangedByPlatform,
        };

    private async Task<bool> IsStoredAsync(string tenantName)
        => (await _shellSettingsManager.LoadSettingsNamesAsync()).Contains(tenantName, StringComparer.OrdinalIgnoreCase);

    // The settings as every server reads them, or null when no tenant has the name.
    private async Task<ShellSettings> LoadStoredSettingsAsync(string tenantName)
    {
        return await IsStoredAsync(tenantName)
            ? (await _shellSettingsManager.LoadSettingsAsync(tenantName)).AsDisposable()
            : null;
    }

    // Loads the stored settings when this server has older ones or none. It is the current server only: the others follow
    // the change on their own. Returns whether this server has the stored settings now.
    private async Task<bool> SynchronizeAsync(ShellSettings stored)
    {
        if (IsCurrent())
        {
            return true;
        }

        await RunForAsync(stored.Name, () => _shellHost.ReloadShellContextAsync(stored, eventSource: false));

        return IsCurrent();

        bool IsCurrent()
            => _shellHost.TryGetSettings(stored.Name, out var loaded) && string.Equals(loaded.VersionId, stored.VersionId, StringComparison.Ordinal);
    }

    // Whether a tenant is the one of a registry entry. The link must hold both ways, as in ResolveChildSettings. An entry
    // whose creation was interrupted does not name its tenant yet, but the tenant names the entry.
    private bool IsTenantOf(ShellSettings settings, ChildTenantEntry entry)
        => settings.IsChildOf(_shellSettings) &&
            (string.IsNullOrEmpty(entry.TenantId)
                ? string.Equals(settings.GetHierarchyEntryId(), entry.EntryId, StringComparison.Ordinal)
                : string.Equals(settings.TenantId, entry.TenantId, StringComparison.Ordinal));

    // Writes the settings of a child tenant without changing its state. A suspension counts only for the settings it was
    // made with, so a change this parent makes takes it along.
    private async Task UpdateSettingsAsync(ChildTenantEntryStore store, ChildTenantEntry entry, ShellSettings child)
    {
        var previousVersionId = child.VersionId;

        await RunForAsync(child.Name, () => _shellHost.UpdateShellSettingsAsync(child));

        if (entry.Suspension is { } suspension && string.Equals(suspension.SettingsVersionId, previousVersionId, StringComparison.Ordinal))
        {
            suspension.SettingsVersionId = child.VersionId;
            await store.SaveAsync(entry);
        }
    }

    private async Task<(ChildTenantEntry Entry, ShellSettings Child)> ResolveChildAsync(string entryId)
    {
        var entry = await GetEntryStore().FindByEntryIdAsync(entryId);

        return entry is null
            ? (null, null)
            : await ResolveChildAsync(entry);
    }

    private Task<(ChildTenantEntry Entry, ShellSettings Child)> ResolveChildAsync(ChildTenantEntry entry)
        => Task.FromResult((entry, ResolveChildSettings(entry)));

    private ShellSettings ResolveChildSettings(ChildTenantEntry entry)
    {
        // The link must hold both ways: the registry of this parent names the tenant, and the tenant's own
        // host-controlled settings name this parent.
        if (string.IsNullOrEmpty(entry?.TenantName) ||
            string.IsNullOrEmpty(entry.TenantId) ||
            !_shellHost.TryGetSettings(entry.TenantName, out var child) ||
            !child.IsChildOf(_shellSettings) ||
            !string.Equals(child.TenantId, entry.TenantId, StringComparison.Ordinal))
        {
            return null;
        }

        return child;
    }

    private ShellSettings ResolveParent()
    {
        var parentName = _shellSettings[TenantHierarchyConstants.SettingsKeys.ParentTenant];
        var parentTenantId = _shellSettings.GetParentTenantId();

        if (string.IsNullOrEmpty(parentName) || string.IsNullOrEmpty(parentTenantId))
        {
            return null;
        }

        // Reading the parent's settings is itself a cross-tenant call, so it runs as a broker call too.
        var parent = BrokerCallContext.Run(parentName, () => _shellHost.TryGetSettings(parentName, out var found) ? found : null);

        if (parent is null ||
            !parent.IsParentTenant() ||
            !string.Equals(parent.TenantId, parentTenantId, StringComparison.Ordinal))
        {
            return null;
        }

        return parent;
    }

    private async Task<T> InScopeAsync<T>(ShellSettings target, Func<IServiceProvider, Task<T>> operation, Action<Exception> onFailed = null, TimeSpan? timeout = null)
    {
        try
        {
            return await RunForAsync(target.Name, async () =>
            {
                // A database such as SQLite works on the calling thread. The call has to leave it, or it is never timed out.
                await Task.Yield();

                var scope = await _shellHost.GetScopeAsync(target);
                var result = default(T);

                await scope.UsingAsync(async shellScope =>
                {
                    result = await operation(shellScope.ServiceProvider);
                });

                return result;
            }).WaitAsync(timeout ?? CallTimeout);
        }
        catch (Exception ex) when (ex is not TenantHierarchyAccessDeniedException && !ex.IsFatal())
        {
            _logger.LogError(
                "A tenant hierarchy call from tenant '{CurrentTenant}' ({CurrentTenantId}) to tenant '{TargetTenant}' ({TargetTenantId}) failed: {Error}",
                _shellSettings.Name,
                _shellSettings.TenantId,
                target.Name,
                target.TenantId,
                SecretRedactor.Describe(ex, target["ConnectionString"]));
            onFailed?.Invoke(ex);

            return default;
        }
    }

    private static Task RunForAsync(string tenantName, Func<Task> operation)
        => BrokerCallContext.RunAsync(tenantName, operation);

    private static Task<T> RunForAsync<T>(string tenantName, Func<Task<T>> operation)
        => BrokerCallContext.RunAsync(tenantName, operation);

    private async Task DeprovisionAsync(ChildTenantEntry entry)
    {
        await DeletePlacesAsync(entry);
        await _databaseProvisioning.DeprovisionAsync(entry.TenantName, entry.DatabaseStrategy, entry.DatabasePool, entry.ProvisionedResource);
    }

    // A setup takes a while. What was saved on the entry meanwhile, such as its owner, is kept.
    private static async Task<ChildTenantEntry> ReloadEntryAsync(ChildTenantEntryStore store, string entryId)
    {
        await store.SaveChangesAsync();

        return await store.ReloadAsync(entryId);
    }

    private string GetScheme()
        => TenantHierarchyUrls.GetScheme(_options, _environment, _httpContextAccessor.HttpContext?.Request);

    private string GetChildLabel()
    {
        var label = _shellSettings.GetParentPolicy().Labels?.Child;

        return string.IsNullOrWhiteSpace(label)
            ? S["child tenant"]
            : label;
    }

    private TenantHierarchyResult NotFound()
        => TenantHierarchyResult.Failure(S["The {0} was not found.", GetChildLabel()]);

    private ChildTenantEntryStore GetEntryStore()
        => _serviceProvider.GetRequiredService<ChildTenantEntryStore>();

    private void EnsureParent()
    {
        if (!_shellSettings.IsParentTenant())
        {
            throw new TenantHierarchyAccessDeniedException("Only a parent tenant can manage child tenants.");
        }
    }

    private void EnsureChild()
    {
        if (!_shellSettings.IsChildTenant())
        {
            throw new TenantHierarchyAccessDeniedException("Only a child tenant can call its parent.");
        }
    }

    private static bool HostsMatch(string candidate, string host)
        => string.Equals(candidate?.Trim(), host?.Trim(), StringComparison.OrdinalIgnoreCase);
}
