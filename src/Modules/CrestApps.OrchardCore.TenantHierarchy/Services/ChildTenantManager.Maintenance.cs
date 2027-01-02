using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Core;
using CrestApps.OrchardCore.TenantHierarchy.Core.Provisioning;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.BackgroundJobs;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.TenantHierarchy.Services;

public sealed partial class ChildTenantManager
{
    /// <summary>
    /// Keeps the suspensions of child tenants valid whose settings the platform wrote again without changing who suspended
    /// them, such as for a new policy. A suspension counts only for the settings it was made with.
    /// </summary>
    /// <param name="versions">The versions of the settings before and after, by the tenant identifier of the child tenant.</param>
    /// <returns>The number of suspensions that were kept valid.</returns>
    public async Task<int> KeepSuspensionsAsync(IReadOnlyDictionary<string, (string Previous, string Current)> versions)
    {
        ArgumentNullException.ThrowIfNull(versions);

        var tenantIds = (await _entryStore.ListAsync())
            .Where(entry => !string.IsNullOrEmpty(entry.TenantId) && versions.ContainsKey(entry.TenantId))
            .ToDictionary(entry => entry.EntryId, entry => entry.TenantId, StringComparer.Ordinal);

        return await ForEachAsync(tenantIds.Keys, (manager, entryId) => manager.KeepSuspensionAsync(entryId, versions[tenantIds[entryId]]));
    }

    private async Task<bool> KeepSuspensionAsync(string entryId, (string Previous, string Current) versions)
    {
        var isKept = false;
        var result = await WithChildAsync(
            entryId,
            async info =>
            {
                if (info.Entry.Suspension is { } suspension && string.Equals(suspension.SettingsVersionId, versions.Previous, StringComparison.Ordinal))
                {
                    suspension.SettingsVersionId = versions.Current;
                    await _entryStore.SaveAsync(info.Entry);
                    isKept = true;
                }

                return TenantHierarchyResult.Success;
            },
            _automationLockWait,
            finishSetup: false);

        if (result.IsBusy)
        {
            _logger.LogWarning(
                "Child tenant '{ChildEntryId}' of parent tenant '{ParentTenant}' was busy while its policy changed. If a workflow suspended it, a person has to resume it.",
                entryId,
                _shellSettings.Name);
        }

        return isKept;
    }

    /// <summary>
    /// Ends the setups and removals that were interrupted, for example because the application stopped. A setup whose
    /// tenant runs already is finished, one that did not get that far is marked as failed, so a person or a workflow can
    /// retry it, and a removal is carried out.
    /// </summary>
    /// <returns>The number of child tenants that were changed.</returns>
    public async Task<int> ContinueInterruptedAsync()
        => await ForEachAsync(
            (await _entryStore.ListUnfinishedAsync(_clock.UtcNow - _interruptedAfter))
                .Concat(await _entryStore.ListWithOpenSetupAccountAsync())
                .Select(entry => entry.EntryId)
                .Distinct(StringComparer.Ordinal),
            static (manager, entryId) => manager.ContinueInterruptedAsync(entryId));

    private async Task<bool> ContinueInterruptedAsync(string entryId)
    {
        var isEnded = false;

        await WithChildAsync(
            entryId,
            async info =>
            {
                // The account of a site that runs is turned off first, also when the site is being removed.
                if (info.State == ChildTenantRuntimeState.Running && info.Entry.IsSetupAccountOpen)
                {
                    var finished = await SetupLockedAsync(entryId);
                    isEnded = finished.Succeeded;

                    // An interrupted removal ends below, also when the account could not be turned off, so a person can act.
                    if (info.Entry.Status != ChildTenantStatus.Removing)
                    {
                        return finished;
                    }

                    if (await _broker.RefreshChildAsync(entryId) is not { } current)
                    {
                        return NotFound();
                    }

                    info = current;
                }

                if (info.Entry.Status == ChildTenantStatus.Removing)
                {
                    var removal = await RemoveNowAsync(info.Entry, isDiscard: false);
                    isEnded = removal.Succeeded;

                    return removal;
                }

                if (info.Entry.Status != ChildTenantStatus.Provisioning || info.State == ChildTenantRuntimeState.Initializing)
                {
                    return ChildBusy();
                }

                if (info.State == ChildTenantRuntimeState.ChangedByPlatform)
                {
                    var link = await _broker.LinkChildAsync(entryId);

                    if (link == ChildTenantLinkResult.Refused)
                    {
                        // The tenant exists and is not this parent's any more. A person takes the entry off the list.
                        return ChangedByPlatform();
                    }

                    if (link == ChildTenantLinkResult.Linked)
                    {
                        await _entryStore.SaveChangesAsync();

                        if (await _broker.RefreshChildAsync(entryId) is not { } linked)
                        {
                            return NotFound();
                        }

                        info = linked;
                    }
                }

                if (info.HasSite)
                {
                    // The tenant started, so its site exists, whether it runs or is suspended now. The setup is finished, never
                    // given up.
                    var setup = await SetupLockedAsync(entryId);
                    isEnded = setup.Succeeded;

                    return setup;
                }

                if (info.State == ChildTenantRuntimeState.Initializing)
                {
                    return ChildBusy();
                }

                isEnded = true;

                return await FailInterruptedAsync(info.Entry);
            },
            _maintenanceLockWait,
            finishSetup: false);

        return isEnded;
    }

    // Runs one step for each entry, in a scope of its own, so one that fails leaves the others alone. Returns for how many the
    // step was carried out.
    private async Task<int> ForEachAsync(IEnumerable<string> ids, Func<ChildTenantManager, string, Task<bool>> run)
    {
        var count = 0;
        var entryIds = ids.ToList();

        // The list is read, so its transaction ends before the scopes below write.
        await _entryStore.SaveChangesAsync();

        foreach (var entryId in entryIds)
        {
            try
            {
                var isDone = false;

                if (ShellScope.Current is null)
                {
                    isDone = await run(this, entryId);
                }
                else
                {
                    await ShellScope.UsingChildScopeAsync(async scope => isDone = await run(scope.ServiceProvider.GetRequiredService<ChildTenantManager>(), entryId));
                }

                if (isDone)
                {
                    count++;
                }
            }
            catch (Exception ex) when (!ex.IsFatal())
            {
                _logger.LogError(
                    "The maintenance of child tenant '{ChildEntryId}' of parent tenant '{ParentTenant}' failed: {Error}",
                    entryId,
                    _shellSettings.Name,
                    SecretRedactor.Describe(ex, null));
            }
        }

        return count;
    }

    private async Task<TenantHierarchyResult> FailInterruptedAsync(ChildTenantEntry entry)
    {
        entry.IsSetupAccountOpen = false;
        entry.Status = ChildTenantStatus.Failed;
        entry.Error = S["The setup was interrupted before it finished. Retry it."];
        await _entryStore.SaveAsync(entry);
        await RecordAsync(HierarchyAuditEventNames.SetupFailed, entry, entry.Error);

        return TenantHierarchyResult.Failure(entry.Error);
    }
}
